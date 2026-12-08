using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using PxWebAiSearch.Api.Config;

namespace PxWebAiSearch.Api.Infrastructure.PxWebApi;

/// <summary>PxWebApi could not be reached, or refused a call.</summary>
public sealed class PxWebApiException(string message, HttpStatusCode? status = null, Exception? inner = null)
    : Exception(message, inner)
{
    /// <summary>PxWebApi's answer; null when there was none.</summary>
    public HttpStatusCode? Status { get; } = status;
}

/// <summary>
/// PxWebApi's public API, which the catalogues are read from, and its admin API, which rebuilds its own
/// menu and search index. Whatever database PxWebApi reads, this is all the same.
/// </summary>
public sealed class PxWebApiClient(HttpClient http, PxWebApiSettings settings, TimeProvider time)
{
    private const int PageSize = 5000;
    private const int Attempts = 4;

    /// <summary>The languages PxWebApi serves, and its default one.</summary>
    public async Task<(List<string> Languages, string Default)> GetLanguagesAsync(CancellationToken ct)
    {
        var config = (await GetAsync($"config?{Fresh()}", ct)).AsObject();
        var languages = config["languages"]?.AsArray().Select(l => l!["id"]!.GetValue<string>()).ToList() ?? [];
        return (languages, config["defaultLanguage"]?.GetValue<string>() ?? languages.FirstOrDefault() ?? string.Empty);
    }

    /// <summary>
    /// Every table in the language. They come from PxWebApi's search index, so the list changes when
    /// that has been rebuilt, not when the database changes.
    /// </summary>
    public async Task<List<JsonObject>> GetTablesAsync(string language, CancellationToken ct)
    {
        var fresh = Fresh();
        var tables = new List<JsonObject>();
        for (var page = 1; ; page++)
        {
            var answer = await GetAsync(
                $"tables?lang={Uri.EscapeDataString(language)}&pageSize={PageSize}&pageNumber={page}&{fresh}", ct);
            tables.AddRange(answer["tables"]?.AsArray().Select(t => t!.AsObject()) ?? []);
            if (page >= (answer["page"]?["totalPages"]?.GetValue<int>() ?? 1))
                return tables;
        }
    }

    /// <summary>A table's variables and their values (JSON-stat), read from the database.</summary>
    public async Task<JsonObject> GetMetadataAsync(string tableId, string language, CancellationToken ct) =>
        (await GetAsync(
            $"tables/{Uri.EscapeDataString(tableId)}/metadata?lang={Uri.EscapeDataString(language)}&{Fresh()}", ct)).AsObject();

    /// <summary>
    /// Rebuilds PxWebApi's menu (PX files only; a database has its own) and search index, and waits for
    /// both. Returns what it reported as errors, such as PX files it could not read and left out.
    /// </summary>
    public async Task<List<string>> RebuildAsync(CancellationToken ct)
    {
        List<string> problems = [];
        await RunJobAsync(HttpMethod.Put, "database", problems, ct);
        var menuProblems = problems.Count;
        // It finds each table through a list in its cache, and leaves out the ones that aren't in it: with
        // the list from before, all the new ones. It only empties the cache itself afterwards.
        await ClearCacheAsync(ct);
        await RunJobAsync(HttpMethod.Post, "searchindex", problems, ct);
        if (problems.Count > menuProblems)
            throw new PxWebApiException(
                $"PxWebApi could not rebuild its search index: {problems[^1]}. With PX files, that is what happens when " +
                "there are none in one of its languages: restart PxWebApi, which then leaves the language out.");
        return problems;
    }

    /// <summary>Empties PxWebApi's cache, which also holds AI search's answers.</summary>
    public async Task ClearCacheAsync(CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Delete, "admin/cache", admin: true, ct);
        EnsureSuccess(response, "DELETE admin/cache");
    }

    public bool HasAdminKey => !string.IsNullOrEmpty(settings.AdminKey);

    // The endpoints only queue a job: it is done once a run newer than the last one has finished.
    private async Task RunJobAsync(HttpMethod method, string job, List<string> problems, CancellationToken ct)
    {
        var deadline = time.GetUtcNow() + settings.JobTimeout;
        // Another run, such as the one at PxWebApi's start, must not be taken for ours.
        var before = await WaitAsync(s => !s.Running);

        using (var response = await SendAsync(method, $"admin/{job}", admin: true, ct))
        {
            if (response.StatusCode == HttpStatusCode.MethodNotAllowed)
                return;
            EnsureSuccess(response, $"{method} admin/{job}");
        }

        var after = await WaitAsync(s => !s.Running && s.LastRun != before.LastRun);
        problems.AddRange(after.Errors);

        async Task<(bool Running, string? LastRun, List<string> Errors)> WaitAsync(
            Func<(bool Running, string? LastRun, List<string> Errors), bool> done)
        {
            while (true)
            {
                var state = await GetJobAsync(job, ct);
                if (done(state))
                    return state;
                if (time.GetUtcNow() > deadline)
                    throw new PxWebApiException($"PxWebApi's {job} job was not done within {settings.JobTimeout.TotalMinutes:0} minutes.");
                await Task.Delay(settings.PollInterval, time, ct);
            }
        }
    }

    private async Task<(bool Running, string? LastRun, List<string> Errors)> GetJobAsync(string job, CancellationToken ct)
    {
        using var response = await SendAsync(HttpMethod.Get, $"admin/{job}", admin: true, ct);
        EnsureSuccess(response, $"GET admin/{job}");
        var state = JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))!;
        var errors = (state["EventsFromLastRun"]?.AsArray() ?? [])
            .Where(e => e!["Type"]?.ToString() == "Error")
            .Select(e => e!["Message"]?.ToString() ?? "unknown error")
            .ToList();
        return (string.Equals(state["State"]?.ToString(), "running", StringComparison.OrdinalIgnoreCase),
            state["LastRunTime"]?.ToString(), errors);
    }

    // PxWebApi caches answers by URL, and every request for one keeps it longer.
    private static string Fresh() => $"_={Guid.NewGuid():N}";

    private async Task<JsonNode> GetAsync(string path, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            PxWebApiException failure;
            try
            {
                using var response = await SendAsync(HttpMethod.Get, path, admin: false, ct);
                if (response.IsSuccessStatusCode)
                    return JsonNode.Parse(await response.Content.ReadAsStringAsync(ct))
                        ?? throw new JsonException("The answer is empty.");
                failure = new PxWebApiException($"GET {Shown(path)} answered {(int)response.StatusCode}.", response.StatusCode);
                // A refusal stays one. Rate limits (429) and server errors can pass.
                if ((int)response.StatusCode < 500 && response.StatusCode != HttpStatusCode.TooManyRequests)
                    throw failure;
            }
            catch (PxWebApiException e) when (e.Status is null)
            {
                failure = e;
            }
            catch (JsonException e)
            {
                failure = new PxWebApiException($"GET {Shown(path)} did not answer with JSON: {e.Message}", HttpStatusCode.OK, e);
            }
            if (attempt == Attempts)
                throw failure;
            // The rate limit's window is 10 seconds.
            await Task.Delay(failure.Status == HttpStatusCode.TooManyRequests ? settings.RateLimitDelay : settings.PollInterval * attempt, time, ct);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, bool admin, CancellationToken ct)
    {
        if (admin && !HasAdminKey)
            throw new PxWebApiException("PXWEBAPI_ADMIN_KEY is not set.");
        using var request = new HttpRequestMessage(method, $"{settings.Url.TrimEnd('/')}/{path}");
        if (admin)
            request.Headers.Add("API_ADMIN_KEY", settings.AdminKey);
        try
        {
            return await http.SendAsync(request, ct);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new PxWebApiException($"PxWebApi did not answer {method} {Shown(path)}: {e.Message}", inner: e);
        }
    }

    private static void EnsureSuccess(HttpResponseMessage response, string call)
    {
        if (response.StatusCode == HttpStatusCode.Unauthorized)
            throw new PxWebApiException(
                $"PxWebApi refused {call}: check PXWEBAPI_ADMIN_KEY, and that its AdminProtection:IpWhitelist has this service's address.",
                response.StatusCode);
        if (!response.IsSuccessStatusCode)
            throw new PxWebApiException($"{call} answered {(int)response.StatusCode}.", response.StatusCode);
    }

    private static string Shown(string path) => path.Split('?')[0];
}
