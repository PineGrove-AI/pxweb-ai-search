using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging.Abstractions;
using PxWebAiSearch.Api.Application.Catalogue;
using PxWebAiSearch.Api.Config;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;
using PxWebAiSearch.Api.Infrastructure.PxWebApi;
using Refit;

namespace PxWebAiSearch.Tests;

/// <summary>
/// PxWebApi with tables per language, behind the real client. A rebuild publishes <see cref="Next"/>, but
/// like the real one only the tables it can look up: its cache has the ones from before until it is emptied.
/// </summary>
internal sealed class FakePxWebApi : HttpMessageHandler
{
    public sealed record Table(string Id, string Label, string Updated = "2026-01-01T08:00:00Z", params string[] Values)
    {
        /// <summary>PxWebApi's own: a PX file's DESCRIPTION, or CNMM's MenuSelection.Description.</summary>
        public string Description { get; init; } = "";
    }

    private int _menuRuns, _indexRuns;

    public Dictionary<string, List<Table>> Languages { get; set; } = [];
    public Dictionary<string, List<Table>>? Next { get; set; }
    public HashSet<string> Broken { get; } = [];
    public List<string> MenuErrors { get; } = [];
    public bool IsDatabase { get; set; }
    /// <summary>The table ids in PxWebApi's cache, if someone has opened a table.</summary>
    public HashSet<string>? CachedIds { get; set; }
    public HttpStatusCode? Down { get; set; }
    public List<string> Calls { get; } = [];
    /// <summary>Called with each request's path, before it is answered.</summary>
    public Action<string>? OnCall { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        lock (Calls)
        {
            var path = request.RequestUri!.AbsolutePath["/api/v2/".Length..];
            var call = $"{request.Method} {path}";
            Calls.Add(call);
            OnCall?.Invoke(call);
            if (Down is { } status)
                return Answer(status, "{}");
            if (path.StartsWith("admin/", StringComparison.Ordinal) && request.Headers.GetValues("API_ADMIN_KEY").Single() != "admin")
                return Answer(HttpStatusCode.Unauthorized, "");
            var language = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query)["lang"] ?? "";
            switch (call)
            {
                case "GET config":
                    return Answer(HttpStatusCode.OK, new JsonObject
                    {
                        ["languages"] = new JsonArray([.. Languages.Keys.Select(l => new JsonObject { ["id"] = l, ["label"] = l })]),
                        ["defaultLanguage"] = Languages.Keys.FirstOrDefault(),
                    }.ToJsonString());
                case "GET tables":
                    return Answer(HttpStatusCode.OK, new JsonObject
                    {
                        ["tables"] = new JsonArray([.. Languages[language].Select(t => new JsonObject
                        {
                            ["id"] = t.Id, ["label"] = t.Label, ["description"] = t.Description, ["updated"] = t.Updated,
                            ["firstPeriod"] = "2020", ["lastPeriod"] = "2025", ["timeUnit"] = "Annual",
                            ["links"] = new JsonArray(request.RequestUri.Query),
                        })]),
                        ["page"] = new JsonObject { ["totalPages"] = 1 },
                    }.ToJsonString());
                case "PUT admin/database" when IsDatabase:
                    return Answer(HttpStatusCode.MethodNotAllowed, "");
                case "PUT admin/database":
                    _menuRuns++;
                    return Answer(HttpStatusCode.Accepted, "");
                case "POST admin/searchindex":
                    _indexRuns++;
                    Languages = (Next ?? Languages).ToDictionary(
                        l => l.Key, l => l.Value.Where(t => CachedIds?.Contains(t.Id) ?? true).ToList());
                    return Answer(HttpStatusCode.Accepted, "");
                case "GET admin/database":
                    return Answer(HttpStatusCode.OK, Job(_menuRuns, MenuErrors));
                case "GET admin/searchindex":
                    return Answer(HttpStatusCode.OK, Job(_indexRuns, []));
                case "DELETE admin/cache":
                    CachedIds = null;
                    return Answer(HttpStatusCode.OK, "");
            }
            var id = Uri.UnescapeDataString(path.Split('/')[1]);
            if (Broken.Contains(id) || Languages[language].Find(t => t.Id == id) is not { } table)
                return Answer(HttpStatusCode.InternalServerError, "{}");
            return Answer(HttpStatusCode.OK, new JsonObject
            {
                ["id"] = new JsonArray("V1", "Tid"),
                ["role"] = new JsonObject { ["time"] = new JsonArray("Tid") },
                ["dimension"] = new JsonObject
                {
                    ["V1"] = Dimension("group", table.Values),
                    ["Tid"] = Dimension("time", ["2020", "2025"]),
                },
            }.ToJsonString());
        }
    }

    private static JsonObject Dimension(string label, string[] values) => new()
    {
        ["label"] = label,
        ["category"] = new JsonObject
        {
            ["index"] = new JsonObject(values.Select((v, i) => KeyValuePair.Create<string, JsonNode?>(v, i))),
            ["label"] = new JsonObject(values.Select(v => KeyValuePair.Create<string, JsonNode?>(v, v))),
        },
    };

    private static string Job(int runs, List<string> errors) => JsonSerializer.Serialize(new
    {
        State = runs == 0 ? "notRun" : "finished",
        LastRunTime = runs == 0 ? null : $"run {runs}",
        EventsFromLastRun = errors.Select(e => new { Type = "Error", Message = e }),
    });

    private static Task<HttpResponseMessage> Answer(HttpStatusCode status, string body) =>
        Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
}

/// <summary>
/// The knowledge base's public API, behind the real client. Like the real one, it takes the same bytes
/// for the same file, replaces a file's passages even when embedding failed, and reads in the background.
/// </summary>
internal sealed class FakeKnowledgeBase : HttpMessageHandler
{
    public sealed class StoredFile
    {
        public Guid Id { get; } = Guid.NewGuid();
        public required string Name { get; init; }
        public byte[] Content { get; set; } = [];
        public string Status { get; set; } = "Completed";
        public int Reads { get; set; }
        public bool Owned { get; set; } = true;
    }

    public List<StoredFile> Files { get; } = [];
    public List<string> Calls { get; } = [];
    /// <summary>How many of the next writes end as Failed.</summary>
    public int FailWrites { get; set; }
    public int Unavailable { get; set; }
    public JsonObject? LastSearch { get; private set; }
    public IKnowledgeBaseApi Api { get; }

    public FakeKnowledgeBase() =>
        Api = RestService.For<IKnowledgeBaseApi>(new HttpClient(this) { BaseAddress = new Uri("http://kb-api:5259") });

    public StoredFile File(string name) => Files.Single(f => f.Name == name);
    public int Writes => Calls.Count(c => c.StartsWith("POST /public/files", StringComparison.Ordinal) || c.StartsWith("PUT", StringComparison.Ordinal));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath;
        Calls.Add($"{request.Method} {path}");
        if (Unavailable > 0)
        {
            Unavailable--;
            return Answer(request, HttpStatusCode.ServiceUnavailable, "{}");
        }
        if (path == "/public/search")
        {
            LastSearch = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!.AsObject();
            return Answer(request, HttpStatusCode.OK, """{"results":[]}""");
        }
        if (request.Method == HttpMethod.Get && path == "/public/files")
        {
            var name = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query)["name"];
            var found = Files.Where(f => f.Name == name).ToList();
            return Answer(request, HttpStatusCode.OK, $$"""{"files":[{{string.Join(",", found.Select(Json))}}],"total":{{found.Count}}}""");
        }
        if (request.Method == HttpMethod.Post)
        {
            var (name, content) = await PartAsync(request);
            var file = Files.Find(f => f.Content.SequenceEqual(content));
            if (file is null)
                Files.Add(file = new StoredFile { Name = name });
            return Answer(request, HttpStatusCode.OK, Write(file, content));
        }
        if (Files.Find(f => path.Contains(f.Id.ToString(), StringComparison.Ordinal)) is not { } existing)
            return Answer(request, HttpStatusCode.NotFound, "{}");
        if (request.Method == HttpMethod.Put)
            return Answer(request, HttpStatusCode.OK, Write(existing, (await PartAsync(request)).Content));
        // Read in the background: done at the second look.
        if (existing.Status == "Pending" && ++existing.Reads > 1)
            existing.Status = FailWrites-- > 0 ? "Failed" : "Completed";
        return Answer(request, HttpStatusCode.OK, Json(existing));
    }

    private static string Write(StoredFile file, byte[] content)
    {
        (file.Content, file.Status, file.Reads) = (content, "Pending", 0);
        return Json(file);
    }

    private static string Json(StoredFile f) => JsonSerializer.Serialize(
        new KbFileStatus(f.Id, f.Name, f.Status, false, f.Status == "Failed" ? "Embedding failed" : null, f.Owned), JsonSerializerOptions.Web);

    private static async Task<(string Name, byte[] Content)> PartAsync(HttpRequestMessage request)
    {
        var part = ((MultipartFormDataContent)request.Content!).Single(p => p.Headers.ContentDisposition!.FileName is not null);
        return (part.Headers.ContentDisposition!.FileName!.Trim('"'), await part.ReadAsByteArrayAsync());
    }

    private static HttpResponseMessage Answer(HttpRequestMessage request, HttpStatusCode status, string body) =>
        new(status) { RequestMessage = request, Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

/// <summary>The indexing services as Program.cs wires them, on the fakes and without waiting.</summary>
internal sealed class IndexingStack
{
    public FakePxWebApi PxWebApi { get; } = new();
    public FakeKnowledgeBase Kb { get; } = new();
    public KnowledgeBaseSettings KbSettings { get; } = new() { FolderId = Guid.NewGuid(), ApiKey = "key" };
    public IndexingSettings Settings { get; } = new()
    {
        StateDirectory = Directory.CreateTempSubdirectory().FullName,
        ExtrasFile = Path.Combine(Directory.CreateTempSubdirectory().FullName, "table-metadata.json"),
        PublishPollInterval = TimeSpan.Zero,
        PublishRetryDelay = TimeSpan.Zero,
        CheckEveryMinutes = 0,
        SettleSeconds = 0,
    };
    public LiveCatalogues Live { get; private set; } = null!;
    public CatalogueReader Reader { get; private set; } = null!;
    public IndexingService Service { get; private set; } = null!;

    public IndexingStack() => Restart();

    /// <summary>A new process: only what is on disk and in the knowledge base is left.</summary>
    public void Restart()
    {
        var time = TimeProvider.System;
        var client = new PxWebApiClient(new HttpClient(PxWebApi), new PxWebApiSettings
        {
            Url = "http://pxweb-api:8080/api/v2", AdminKey = "admin", PollInterval = TimeSpan.Zero, RateLimitDelay = TimeSpan.Zero,
        }, time);
        Live = new LiveCatalogues(Settings, NullLogger<LiveCatalogues>.Instance);
        Reader = new CatalogueReader(client, Settings, new TableExtras(Settings, NullLogger<TableExtras>.Instance));
        var publisher = new CataloguePublisher(Kb.Api, KbSettings, Settings, time, NullLogger<CataloguePublisher>.Instance);
        Service = new IndexingService(client, Reader, new CatalogueIndexer(Reader, publisher, Live, Settings, time),
            Live, KbSettings, Settings, time, NullLogger<IndexingService>.Instance);
    }

    public async Task<IndexingRun> ReindexAsync(bool fresh = false)
    {
        Service.Request(fresh);
        await Service.RunRequestedAsync(default);
        return Service.Status.Finished[0];
    }

    public string LiveFile(string language) => Kb.Files.Single(f => f.Id == Live.Get(language).Catalogue.FileId).Name;
}
