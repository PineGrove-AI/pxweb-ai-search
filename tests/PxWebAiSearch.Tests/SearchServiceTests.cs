using Microsoft.Extensions.AI;
using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using PxWebAiSearch.Api.Application.Catalogue;
using PxWebAiSearch.Api.Application.Search;
using PxWebAiSearch.Api.Config;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;
using Refit;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class SearchServiceTests
{
    private const string Question = "Hvor mange mænd er der i befolkningen pr. 1. januar 1950?";

    // Twelve tables; only the last reaches back to 1950, beyond what the search alone returns.
    private static readonly List<string> Codes = [.. Enumerable.Range(1, 11).Select(i => $"NEW{i}"), "OLD"];

    [TestMethod]
    public async Task A_table_that_covers_the_year_goes_first_even_when_the_search_alone_misses_it()
    {
        var kb = new FixedKnowledgeBase(Codes, returned: 10);

        var result = await SearchAsync(kb, new SearchSettings { MaxTables = 10 });

        CollectionAssert.AreEqual(new[] { "OLD", "NEW1", "NEW2" }, result.Tables.Take(3).Select(t => t.Code).ToArray());
        Assert.HasCount(10, result.Tables);
        var filters = kb.Requests.Single(r => r.Filters is not null).Filters!;
        Assert.AreEqual(new KbSearchFilter("period_start", Max: "1950-12-31"), filters[0]);
        Assert.AreEqual(new KbSearchFilter("period_end", Min: "1950-01-01"), filters[1]);
    }

    [TestMethod]
    public async Task When_the_filtered_search_fails_the_search_order_stands()
    {
        // A catalogue indexed before its records had periods: the knowledge base refuses the unknown field.
        var kb = new FixedKnowledgeBase(Codes, returned: 10) { RefuseFilters = true };

        var result = await SearchAsync(kb, new SearchSettings { MaxTables = 10 });

        Assert.AreEqual("NEW1", result.Tables[0].Code);
        Assert.HasCount(10, result.Tables);
    }

    [TestMethod]
    public async Task Without_the_period_check_there_is_one_search_and_its_order_stands()
    {
        var kb = new FixedKnowledgeBase(Codes, returned: 10);

        var result = await SearchAsync(kb, new SearchSettings { MaxTables = 10, DemoteOutsidePeriod = false });

        Assert.AreEqual("NEW1", result.Tables[0].Code);
        Assert.IsFalse(result.Tables.Any(t => t.Code == "OLD"));
        Assert.HasCount(1, kb.Requests);
    }

    private static async Task<SearchResult> SearchAsync(FixedKnowledgeBase kb, SearchSettings settings)
    {
        var catalogues = new LiveCatalogues(
            new IndexingSettings { StateDirectory = Directory.CreateTempSubdirectory().FullName }, NullLogger<LiveCatalogues>.Instance);
        catalogues.SetLanguages(["da"], "da");
        catalogues.Set("da", new LiveCatalogue("a", Guid.NewGuid(), "", Codes.Count, DateTimeOffset.UnixEpoch));

        var definition = new SearchIntentAgentDefinition();
        definition.Instructions["da"] = "x";
        var agent = new SearchIntentAgent(new FixedChat("""{"query":"Befolkningen 1. januar efter køn","keywords":[],"years":[1950]}"""), definition);
        return await new SearchService(agent, kb, new KnowledgeBaseSettings(), settings, catalogues, NullLogger<SearchService>.Instance)
            .SearchAsync(Question, null, default);
    }

    private sealed class FixedChat(string answer) : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
            Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)));
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken ct = default) =>
            throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    /// <summary>The tables in order, of which a search returns the first <paramref name="returned"/>. A filtered
    /// search has only OLD, the one table back to 1950, like the real one with the catalogue's period fields.</summary>
    private sealed class FixedKnowledgeBase(List<string> codes, int returned) : IKnowledgeBaseApi
    {
        public List<KbSearchRequest> Requests { get; } = [];
        public bool RefuseFilters { get; init; }

        public async Task<KbSearchResponse> SearchAsync(KbSearchRequest request, CancellationToken ct = default)
        {
            lock (Requests)
                Requests.Add(request);
            if (request.Filters is not null && RefuseFilters)
                throw await ApiException.Create(new HttpRequestMessage(HttpMethod.Post, "http://kb/public/search"), HttpMethod.Post,
                    new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("unknown field") }, new RefitSettings());
            var found = request.Filters is null ? codes.Take(returned) : codes.Where(c => c == "OLD");
            return new KbSearchResponse([.. found.Select((c, i) => new KbPassage(Guid.Empty, "t.json", $"maintable: {c}", 1.0 - i / 100.0))]);
        }
        public Task<KbFileStatus> UploadFileAsync(ByteArrayPart file, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KbFileStatus> UploadFileAsync(ByteArrayPart file, string folderId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KbFileStatus> ReplaceFileContentAsync(Guid id, ByteArrayPart file, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KbFileStatus> GetFileAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KbFileList> ListFilesAsync(Guid folderId, string? name = null, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
