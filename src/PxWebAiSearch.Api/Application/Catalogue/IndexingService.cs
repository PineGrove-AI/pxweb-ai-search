using PxWebAiSearch.Api.Config;
using PxWebAiSearch.Api.Infrastructure.PxWebApi;

namespace PxWebAiSearch.Api.Application.Catalogue;

/// <param name="Trigger"><c>reindex</c> (POST /api/reindex) or <c>automatic</c>.</param>
/// <param name="State"><c>queued</c>, <c>running</c>, <c>completed</c> or <c>failed</c>.</param>
/// <param name="Step">What a running one is doing.</param>
/// <param name="Problems">What went wrong, such as PX files PxWebApi could not read.</param>
public sealed record IndexingRun(
    int Id, string Trigger, string State, string? Step, bool Fresh, DateTimeOffset RequestedAt,
    DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt,
    IReadOnlyDictionary<string, LanguageResult> Languages, IReadOnlyList<string> Problems);

/// <summary>
/// Keeps the catalogues up to date, one run at a time: when asked to (<see cref="Request"/>), which
/// rebuilds PxWebApi's own search index first, and when PxWebApi's table list has changed.
/// </summary>
public sealed class IndexingService(
    PxWebApiClient pxWebApi, CatalogueReader reader, CatalogueIndexer indexer, LiveCatalogues live,
    KnowledgeBaseSettings kb, IndexingSettings settings, TimeProvider time, ILogger<IndexingService> logger)
    : BackgroundService
{
    private const int RunsKept = 10;
    private static readonly TimeSpan LongestWait = TimeSpan.FromHours(1);
    private static readonly TimeSpan NoAnswerWait = TimeSpan.FromSeconds(30);

    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _requested = new(0, 1);
    private readonly List<IndexingRun> _finished = [];
    private readonly Dictionary<string, string> _indexed = new(StringComparer.OrdinalIgnoreCase);
    // The tables each language's index left out, because PxWebApi couldn't give their metadata.
    private readonly Dictionary<string, List<string>> _skipped = new(StringComparer.OrdinalIgnoreCase);
    private IndexingRun? _running;
    private IndexingRun? _queued;
    private int _lastId;
    private DateTimeOffset _lastFullRead = DateTimeOffset.MinValue;
    private int _failures;

    public (IndexingRun? Running, IndexingRun? Queued, List<IndexingRun> Finished) Status
    {
        get
        {
            lock (_lock)
                return (_running, _queued, [.. _finished]);
        }
    }

    /// <summary>
    /// Queues a run. One that is running may have read the old data already, so it doesn't count; one
    /// that is still queued does, and is returned.
    /// </summary>
    public IndexingRun Request(bool fresh)
    {
        lock (_lock)
        {
            if (_queued is not null)
                return _queued = _queued with { Fresh = _queued.Fresh || fresh };
            _queued = NewRun("reindex", "queued", fresh);
            if (_requested.CurrentCount == 0)
                _requested.Release();
            return _queued;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var wait = TimeSpan.Zero;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (await WaitForRequestAsync(wait, ct))
                    await RunRequestedAsync(ct);
                else
                    await CheckAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)
            {
                // Nothing may end the loop. Looking costs nothing, and PxWebApi may just be starting.
                logger.LogWarning("Checking PxWebApi for changes failed: {Error}", e.Message);
                wait = NoAnswerWait;
                continue;
            }
            wait = NextWait();
        }
    }

    // After failed runs ever less often: each try can cost a whole catalogue's embeddings.
    private TimeSpan NextWait()
    {
        if (settings.CheckEveryMinutes <= 0)
            return Timeout.InfiniteTimeSpan;
        var wait = TimeSpan.FromMinutes(settings.CheckEveryMinutes * Math.Pow(2, Math.Min(_failures, 10)));
        return wait < LongestWait || _failures == 0 ? wait : LongestWait;
    }

    private async Task<bool> WaitForRequestAsync(TimeSpan wait, CancellationToken ct)
    {
        if (settings.CheckEveryMinutes <= 0)
            wait = Timeout.InfiniteTimeSpan;
        if (wait == Timeout.InfiniteTimeSpan)
        {
            await _requested.WaitAsync(ct);
            return true;
        }
        using var timeout = new CancellationTokenSource(wait, time);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            await _requested.WaitAsync(either.Token);
            return true;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    internal async Task RunRequestedAsync(CancellationToken ct)
    {
        IndexingRun? run;
        lock (_lock)
        {
            run = _queued;
            _queued = null;
            if (run is null)
                return;
            _running = run with { State = "running", StartedAt = time.GetUtcNow() };
        }
        await RunAsync(only: null, async () =>
        {
            Step("waiting for PxWebApi's old connections to close");
            await Task.Delay(TimeSpan.FromSeconds(settings.SettleSeconds), time, ct);
            Step("rebuilding PxWebApi's menu and search index");
            foreach (var problem in await pxWebApi.RebuildAsync(ct))
                Problem(problem);
        }, ct);
    }

    /// <summary>Indexes the languages whose table list changed, and now and then all of them.</summary>
    internal async Task CheckAsync(CancellationToken ct)
    {
        // Before the knowledge base is set up, there is nowhere to put a catalogue.
        if (kb.FolderId is null || string.IsNullOrEmpty(kb.ApiKey))
            return;

        var (languages, _) = await pxWebApi.GetLanguagesAsync(ct);
        var all = time.GetUtcNow() - _lastFullRead >= TimeSpan.FromHours(settings.FullReadEveryHours);
        var changed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var language in languages)
            if (all || _indexed.GetValueOrDefault(language) != await reader.GetFingerprintAsync(language, ct)
                || await AnyReadableAgainAsync(language, ct))
                changed.Add(language);
        if (changed.Count == 0 && live.All.Keys.All(l => languages.Contains(l, StringComparer.OrdinalIgnoreCase)))
        {
            _failures = 0;
            return;
        }

        lock (_lock)
            _running = NewRun("automatic", "running", fresh: false) with { StartedAt = time.GetUtcNow() };
        await RunAsync(changed, prepare: null, ct);
    }

    private async Task RunAsync(IReadOnlySet<string>? only, Func<Task>? prepare, CancellationToken ct)
    {
        var run = _running!;
        logger.LogInformation("Indexing run {Id} ({Trigger}) started", run.Id, run.Trigger);
        var failed = false;
        try
        {
            if (prepare is not null)
                await prepare();

            var (languages, defaultLanguage) = await pxWebApi.GetLanguagesAsync(ct);
            if (languages.Count == 0)
                throw new IndexingException("PxWebApi lists no languages.");
            live.SetLanguages(languages, defaultLanguage);

            var changed = false;
            foreach (var language in languages.Where(l => only is null || only.Contains(l)))
            {
                Step($"indexing {language}");
                var result = await IndexAsync(language, run, ct);
                changed |= result.Changed;
                failed |= result.Outcome == "failed";
                Update(r => r with { Languages = new Dictionary<string, LanguageResult>(r.Languages) { [language] = result } });
                if (result.Fingerprint is { } fingerprint)
                    _indexed[language] = fingerprint;
                else
                    _indexed.Remove(language);
                if (result.Skipped.Count > 0)
                    _skipped[language] = result.Skipped;
                else
                    _skipped.Remove(language);
            }
            if (!failed && (only is null || languages.All(only.Contains)))
                _lastFullRead = time.GetUtcNow();
            if (changed)
                await ClearCacheAsync(ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            failed = true;
            Problem(e.Message);
            if (e is not (IndexingException or PxWebApiException))
                logger.LogError(e, "Indexing run {Id} failed", run.Id);
        }
        _failures = failed ? _failures + 1 : 0;

        lock (_lock)
        {
            var done = _running! with { State = failed ? "failed" : "completed", Step = null, FinishedAt = time.GetUtcNow() };
            _finished.Insert(0, done);
            if (_finished.Count > RunsKept)
                _finished.RemoveAt(RunsKept);
            _running = null;
            logger.Log(failed ? LogLevel.Warning : LogLevel.Information, "Indexing run {Id} {State}: {Languages}. {Problems}",
                done.Id, done.State,
                string.Join(", ", done.Languages.Select(l => $"{l.Key} {l.Value.Outcome} ({l.Value.Tables} tables) {l.Value.Error}".Trim())),
                string.Join(" ", done.Problems));
        }
    }

    /// <summary>
    /// Whether PxWebApi can now give the metadata of a table the language's index left out. The table list
    /// stays the same, so nothing else would notice. One request per table, at most MaxSkipped of them, so
    /// a table that stays broken costs little at each check.
    /// </summary>
    private async Task<bool> AnyReadableAgainAsync(string language, CancellationToken ct)
    {
        foreach (var id in _skipped.GetValueOrDefault(language) ?? [])
        {
            try
            {
                await pxWebApi.GetMetadataAsync(id, language, ct);
                return true;
            }
            catch (PxWebApiException e) when (e.Status is not null)
            {
            }
        }
        return false;
    }

    // One language's failure doesn't keep the others from being updated.
    private async Task<LanguageResult> IndexAsync(string language, IndexingRun run, CancellationToken ct)
    {
        try
        {
            return await indexer.IndexAsync(language, automatic: run.Trigger == "automatic", run.Fresh, ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            if (e is not (IndexingException or PxWebApiException))
                logger.LogError(e, "Indexing {Language} failed", language);
            return new LanguageResult("failed", live.Find(language)?.Tables ?? 0, [], e.Message);
        }
    }

    // PxWebApi caches AI search's answers too, "no index" included. Without it they just live out their time.
    private async Task ClearCacheAsync(CancellationToken ct)
    {
        if (!pxWebApi.HasAdminKey)
            return;
        try
        {
            await pxWebApi.ClearCacheAsync(ct);
        }
        catch (PxWebApiException e)
        {
            Problem($"PxWebApi's cache was not emptied, so it may give old answers for some minutes: {e.Message}");
        }
    }

    private IndexingRun NewRun(string trigger, string state, bool fresh) => new(
        ++_lastId, trigger, state, null, fresh, time.GetUtcNow(), null, null, new Dictionary<string, LanguageResult>(), []);

    private void Step(string step) => Update(r => r with { Step = step });

    private void Problem(string problem) => Update(r => r with { Problems = [.. r.Problems, problem] });

    private void Update(Func<IndexingRun, IndexingRun> change)
    {
        lock (_lock)
            _running = change(_running!);
    }
}
