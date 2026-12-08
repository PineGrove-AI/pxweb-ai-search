using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using FastEndpoints;
using PxWebAiSearch.Api.Application.Catalogue;
using PxWebAiSearch.Api.Config;

namespace PxWebAiSearch.Api.Endpoints.Indexing;

public sealed class ReindexRequest
{
    /// <summary>Embed everything again even if nothing changed: after changing the embedding model.</summary>
    [QueryParam] public bool Fresh { get; set; }
}

public sealed class IndexStatusResponse
{
    /// <summary>The catalogue each language's searches read.</summary>
    [Required] public Dictionary<string, LiveIndexResponse> Live { get; init; } = [];
    public IndexingRun? Running { get; init; }
    public IndexingRun? Queued { get; init; }
    /// <summary>The last ones, newest first. They are forgotten when the service restarts.</summary>
    [Required] public List<IndexingRun> Finished { get; init; } = [];
}

public sealed class LiveIndexResponse
{
    [Required] public int Tables { get; init; }
    [Required] public DateTimeOffset BuiltAt { get; init; }
}

/// <summary>
/// POST /api/reindex: after new PX files, or after PxWebApi's database was swapped. The one call that
/// brings everything after that up to date: PxWebApi's menu and search index, then AI search.
/// </summary>
public class ReindexEndpoint(IndexingService indexing) : Endpoint<ReindexRequest, IndexingRun>
{
    public override void Configure()
    {
        Post("reindex");
        AllowAnonymous();
        PreProcessor<ReindexKeyCheck<ReindexRequest>>();
        Description(x => x.WithName("Reindex").WithTags("Indexing").Produces<IndexingRun>(202).Produces(401).Produces(503));
        Summary(s =>
        {
            s.Summary = "Bring keyword search and AI search up to date";
            s.Description =
                "Needs REINDEX_KEY in the X-Reindex-Key header. Answers 202 at once; GET /api/reindex follows " +
                "the run by its id. It rebuilds PxWebApi's menu (PX files only) and search index, reads every " +
                "table in each of PxWebApi's languages, and builds each language's AI search index next to the " +
                "one being searched, which is only replaced once the new one is ready: if anything fails, " +
                "search goes on with it. A call during a run queues one more, since the data may have changed " +
                "since that run read it; further calls join the queued one.";
        });
    }

    public override Task HandleAsync(ReindexRequest req, CancellationToken ct) =>
        Send.ResponseAsync(indexing.Request(req.Fresh), StatusCodes.Status202Accepted, ct);
}

/// <summary>GET /api/reindex: what is searched, and how far the runs are.</summary>
public class IndexStatusEndpoint(IndexingService indexing, LiveCatalogues live) : EndpointWithoutRequest<IndexStatusResponse>
{
    public override void Configure()
    {
        Get("reindex");
        AllowAnonymous();
        PreProcessor<ReindexKeyCheck<EmptyRequest>>();
        Description(x => x.WithName("IndexStatus").WithTags("Indexing").Produces(401).Produces(503));
        Summary(s =>
        {
            s.Summary = "What is indexed, and how far the runs are";
            s.Description = "Needs REINDEX_KEY in the X-Reindex-Key header.";
        });
    }

    public override Task HandleAsync(CancellationToken ct)
    {
        var (running, queued, finished) = indexing.Status;
        return Send.OkAsync(new IndexStatusResponse
        {
            Live = live.All.ToDictionary(l => l.Key, l => new LiveIndexResponse { Tables = l.Value.Tables, BuiltAt = l.Value.BuiltAt }),
            Running = running,
            Queued = queued,
            Finished = finished,
        }, ct);
    }
}

/// <summary>Lets only callers with REINDEX_KEY through: a run is work for PxWebApi's database and costs embeddings.</summary>
public sealed class ReindexKeyCheck<TRequest> : IPreProcessor<TRequest>
{
    public const string HeaderName = "X-Reindex-Key";

    public Task PreProcessAsync(IPreProcessorContext<TRequest> context, CancellationToken ct)
    {
        var expected = context.HttpContext.RequestServices.GetRequiredService<IndexingSettings>().ReindexKey;
        if (expected.Length == 0)
            return context.HttpContext.Response.SendStringAsync("REINDEX_KEY is not set.", StatusCodes.Status503ServiceUnavailable, cancellation: ct);
        var given = context.HttpContext.Request.Headers[HeaderName].ToString();
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(given), Encoding.UTF8.GetBytes(expected))
            ? Task.CompletedTask
            : context.HttpContext.Response.SendStringAsync($"Wrong or no {HeaderName}.", StatusCodes.Status401Unauthorized, cancellation: ct);
    }
}
