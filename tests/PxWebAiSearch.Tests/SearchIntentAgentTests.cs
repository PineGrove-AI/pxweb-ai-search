using System.ClientModel.Primitives;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using OpenAI.Chat;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;
using PxWebAiSearch.Api.Application.Search;
using PxWebAiSearch.Api.Config;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class SearchIntentAgentTests
{
    private static readonly SearchIntentAgentDefinition Definition = new()
    {
        Instructions = { ["da"] = "Find tabellen." },
        GeneralInstructions = "Find the table. Write in {language}.",
    };

    [TestMethod]
    public async Task The_model_answer_becomes_the_intent()
    {
        var chat = new FakeChatClient("""{"query":"Befolkningen efter byområde, køn og tid","keywords":["befolkning","Sengeløse",""]}""");

        var intent = await new SearchIntentAgent(chat, Definition).GetIntentAsync("Hvor mange kvinder bor i Sengeløse?", "da", default);

        Assert.AreEqual("Befolkningen efter byområde, køn og tid", intent.Query);
        CollectionAssert.AreEqual(new[] { "befolkning", "Sengeløse" }, intent.Keywords);
        Assert.AreEqual("Find tabellen.", chat.LastMessages![0].Text);
        var schema = (chat.LastOptions?.ResponseFormat as ChatResponseFormatJson)?.Schema;
        Assert.IsNotNull(schema);
        CollectionAssert.AreEquivalent(new[] { "query", "keywords", "breakdowns", "frequency" },
            schema.Value.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToArray());
    }

    [TestMethod]
    public async Task Breakdowns_pass_through_tidied_and_frequency_is_kept_to_the_three()
    {
        var chat = new FakeChatClient("""{"query":"Befolkningen efter kommune","keywords":[],"breakdowns":[" Kommune","by","køn","",  "køn"],"frequency":"Årlig"}""");

        var intent = await new SearchIntentAgent(chat, Definition).GetIntentAsync("Kvinder i Aarhus i 2024?", "da", default);

        CollectionAssert.AreEqual(new[] { "by", "kommune", "køn" }, intent.Breakdowns);
        Assert.AreEqual("årlig", intent.Frequency);
    }

    [TestMethod]
    public async Task An_answer_without_breakdowns_has_none()
    {
        var chat = new FakeChatClient("""{"query":"Forbrugerprisindeks","keywords":[],"frequency":"ugentlig"}""");

        var intent = await new SearchIntentAgent(chat, Definition).GetIntentAsync("Inflation?", "da", default);

        Assert.IsEmpty(intent.Breakdowns!);
        Assert.IsNull(intent.Frequency);
    }

    [TestMethod]
    public async Task An_answer_without_a_query_is_refused()
    {
        var chat = new FakeChatClient("""{"query":"","keywords":[]}""");

        await Assert.ThrowsExactlyAsync<SearchIntentException>(
            () => new SearchIntentAgent(chat, Definition).GetIntentAsync("?", "da", default));
    }

    [TestMethod]
    public async Task The_thinking_switch_is_only_sent_when_set()
    {
        var chat = new FakeChatClient("""{"query":"q","keywords":[]}""");

        await new SearchIntentAgent(chat, Definition).GetIntentAsync("?", "da", default);
        Assert.IsNull(chat.LastOptions!.RawRepresentationFactory);

        await new SearchIntentAgent(chat, new() { EnableThinking = false }).GetIntentAsync("?", "da", default);
        var raw = (ChatCompletionOptions)chat.LastOptions!.RawRepresentationFactory!(chat);
        StringAssert.Contains(ModelReaderWriter.Write(raw).ToString(), "\"enable_thinking\":false");
    }

    [TestMethod]
    public void An_empty_thinking_setting_in_the_environment_is_unset()
    {
        // The stack in deploy/ turns the switch off for OpenAI with SearchIntentAgent__EnableThinking="".
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["SearchIntentAgent:EnableThinking"] = "false" })
            .AddInMemoryCollection(new Dictionary<string, string?> { ["SearchIntentAgent:EnableThinking"] = "" })
            .Build();

        Assert.IsNull(configuration.GetSection("SearchIntentAgent").Get<SearchIntentAgentDefinition>()!.EnableThinking);
    }

    [TestMethod]
    public void Keyword_boost_is_only_sent_with_keywords()
    {
        var settings = new SearchSettings { Boosts = [new() { Field = "visninger", Weight = 0.2 }] };
        var kb = new KnowledgeBaseSettings();

        var without = SearchService.BuildRequest(new SearchIntent("q", []), kb, settings, Catalogue);
        var with = SearchService.BuildRequest(new SearchIntent("q", ["k"]), kb, settings, Catalogue);

        Assert.IsNull(without.Keywords);
        Assert.AreEqual(0, without.KeywordBoost);
        Assert.AreEqual(0.3, with.KeywordBoost);
        Assert.AreEqual("visninger", with.Boosts![0].Field);
        Assert.IsNull(with.FolderId);
        Assert.AreEqual(30, with.MaxResults);
        CollectionAssert.AreEqual(new[] { Catalogue }, with.FileIds);
    }

    [TestMethod]
    public async Task Other_languages_get_the_general_prompt_and_no_Danish_in_the_schema()
    {
        var chat = new FakeChatClient("""{"query":"Dân số theo tỉnh","keywords":["dân số"]}""");

        var intent = await new SearchIntentAgent(chat, Definition).GetIntentAsync("Hà Nội có bao nhiêu người?", "vi", default);

        Assert.AreEqual("Dân số theo tỉnh", intent.Query);
        Assert.AreEqual("Find the table. Write in Vietnamese.", chat.LastMessages![0].Text);
        var schema = ((ChatResponseFormatJson)chat.LastOptions!.ResponseFormat!).Schema!.Value.ToString();
        Assert.DoesNotContain("dansk", schema);
    }

    [TestMethod]
    public void The_prompts_are_read_by_their_language()
    {
        var definition = SearchIntentAgentDefinition.FromConfiguration(
            new ConfigurationBuilder().Build(), AppContext.BaseDirectory);

        StringAssert.Contains(definition.InstructionsFor("da"), "Statistikbank");
        StringAssert.Contains(definition.InstructionsFor("da-DK"), "Statistikbank");
        StringAssert.Contains(definition.InstructionsFor("vi"), "Write both in Vietnamese");
        Assert.DoesNotContain("{language}", definition.InstructionsFor("en"));
        Assert.IsFalse(definition.Instructions.ContainsKey("general"));

        var hash = definition.PromptHash;
        Assert.AreEqual(12, hash.Length);
        definition.Instructions["da"] += ".";
        Assert.AreNotEqual(hash, definition.PromptHash);
    }

    private static readonly Guid Catalogue = Guid.NewGuid();

    private sealed class FakeChatClient(string answer) : IChatClient
    {
        public List<ChatMessage>? LastMessages { get; private set; }
        public ChatOptions? LastOptions { get; private set; }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            LastMessages = messages.ToList();
            LastOptions = options;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, answer)));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }
}
