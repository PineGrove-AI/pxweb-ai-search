using Microsoft.Extensions.AI;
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

    [TestMethod]
    public async Task A_table_that_covers_the_year_is_found_even_beyond_MaxTables()
    {
        // Twelve hits; only the last reaches back to 1950.
        var codes = Enumerable.Range(1, 11).Select(i => $"NEW{i}").Append("OLD").ToList();

        var result = await SearchAsync(codes, new SearchSettings { MaxTables = 10 });

        Assert.AreEqual("OLD", result.Tables[0].Code);
        Assert.HasCount(10, result.Tables);
    }

    [TestMethod]
    public async Task Without_the_period_check_the_search_order_stands()
    {
        var codes = Enumerable.Range(1, 11).Select(i => $"NEW{i}").Append("OLD").ToList();

        var result = await SearchAsync(codes, new SearchSettings { MaxTables = 10, DemoteOutsidePeriod = false });

        Assert.AreEqual("NEW1", result.Tables[0].Code);
        Assert.IsFalse(result.Tables.Any(t => t.Code == "OLD"));
    }

    private static async Task<SearchResult> SearchAsync(List<string> codes, SearchSettings settings)
    {
        var catalogues = new LiveCatalogues(
            new IndexingSettings { StateDirectory = Directory.CreateTempSubdirectory().FullName }, NullLogger<LiveCatalogues>.Instance);
        catalogues.SetLanguages(["da"], "da");
        catalogues.Set("da", new LiveCatalogue("a", Guid.NewGuid(), "", codes.Count, DateTimeOffset.UnixEpoch));

        var definition = new SearchIntentAgentDefinition();
        definition.Instructions["da"] = "x";
        var agent = new SearchIntentAgent(new FixedChat("""{"query":"Befolkningen 1. januar efter køn","keywords":[],"years":[1950]}"""), definition);
        var kb = new FixedKnowledgeBase(codes.Select((c, i) => new KbPassage(Guid.Empty, "t.json",
            $"maintable: {c}\nstarttidspunkt: {(c == "OLD" ? "1901" : "2010")}\nsluttidspunkt: 2026", 1.0 - i / 100.0)).ToList());
        return await new SearchService(agent, kb, new KnowledgeBaseSettings(), settings, catalogues).SearchAsync(Question, null, default);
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

    private sealed class FixedKnowledgeBase(List<KbPassage> passages) : IKnowledgeBaseApi
    {
        public Task<KbSearchResponse> SearchAsync(KbSearchRequest request, CancellationToken ct = default) => Task.FromResult(new KbSearchResponse(passages));
        public Task<KbFileStatus> UploadFileAsync(ByteArrayPart file, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KbFileStatus> UploadFileAsync(ByteArrayPart file, string folderId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KbFileStatus> ReplaceFileContentAsync(Guid id, ByteArrayPart file, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KbFileStatus> GetFileAsync(Guid id, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<KbFileList> ListFilesAsync(Guid folderId, string? name = null, CancellationToken ct = default) => throw new NotSupportedException();
    }
}
