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
        Fields =
        {
            ["da"] = new()
            {
                ["query"] = "En dansk titel.", ["keywords"] = "Termer.", ["breakdowns"] = "Opdelinger.", ["frequency"] = "Frekvens.",
                ["years"] = "Årstal.",
            },
        },
        GeneralFields = new() { ["query"] = "A title in {language}.", ["keywords"] = "Terms.", ["years"] = "Years." },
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
        CollectionAssert.AreEquivalent(new[] { "query", "keywords", "breakdowns", "frequency", "years" },
            schema.Value.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToArray());
    }

    [TestMethod]
    public async Task Breakdowns_and_frequency_are_kept_to_their_codes()
    {
        var chat = new FakeChatClient("""{"query":"Befolkningen efter kommune","keywords":[],"breakdowns":["sex"," Municipality","by","",  "sex",7],"frequency":"Annual"}""");

        var intent = await new SearchIntentAgent(chat, Definition).GetIntentAsync("Kvinder i Aarhus i 2024?", "da", default);

        CollectionAssert.AreEqual(new[] { Breakdown.Municipality, Breakdown.Sex }, intent.Breakdowns);
        Assert.AreEqual(Frequency.Annual, intent.Frequency);
        Assert.AreEqual("single_year_of_age", SearchIntent.NameOf(Breakdown.SingleYearOfAge));
    }

    [TestMethod]
    public async Task Only_years_written_in_the_question_are_kept()
    {
        // 1960 is made up, 2025 is in the question twice, "1950" a string.
        var chat = new FakeChatClient("""{"query":"Folketal","keywords":[],"years":[2025,1960,2025,"1950",1900]}""");

        var intent = await new SearchIntentAgent(chat, Definition).GetIntentAsync(
            "Population on 1 January 1950, 1900 and 2025 (2025 too)", "en", default);

        CollectionAssert.AreEqual(new[] { 2025, 1900 }, intent.Years);
    }

    [TestMethod]
    public async Task An_answer_without_breakdowns_has_none()
    {
        var chat = new FakeChatClient("""{"query":"Forbrugerprisindeks","keywords":[],"frequency":"ugentlig"}""");

        var intent = await new SearchIntentAgent(chat, Definition).GetIntentAsync("Inflation?", "da", default);

        Assert.IsEmpty(intent.Breakdowns!);
        Assert.IsNull(intent.Frequency);
        Assert.IsEmpty(intent.Years!);
    }

    [TestMethod]
    [DataRow("""{"query":"","keywords":[]}""", DisplayName = "an empty query")]
    [DataRow("""{"keywords":["befolkning"]}""", DisplayName = "no query")]
    [DataRow("""Befolkningen efter køn""", DisplayName = "not JSON")]
    [DataRow("""["Befolkningen"]""", DisplayName = "not an object")]
    public async Task An_answer_without_a_query_is_refused(string answer)
    {
        var chat = new FakeChatClient(answer);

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
        // compose.yml leaves the switch out for OpenAI with SearchIntentAgent__EnableThinking="" (MODELS_CHAT_THINKING).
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
        var schema = ((ChatResponseFormatJson)chat.LastOptions!.ResponseFormat!).Schema!.Value;
        Assert.DoesNotContain("dansk", schema.ToString());
        Assert.AreEqual("A title in Vietnamese.", schema.GetProperty("properties").GetProperty("query").GetProperty("description").GetString());
        CollectionAssert.AreEquivalent(new[] { "query", "keywords", "years" },
            schema.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToArray());
    }

    [TestMethod]
    public void The_prompts_are_read_by_their_language()
    {
        var definition = SearchIntentAgentDefinition.FromConfiguration(
            new ConfigurationBuilder().Build(), AppContext.BaseDirectory);

        StringAssert.Contains(definition.InstructionsFor("da"), "Statistikbank");
        StringAssert.Contains(definition.InstructionsFor("da-DK"), "Statistikbank");
        StringAssert.Contains(definition.InstructionsFor("vi"), "Write `query` and `keywords` in Vietnamese");
        Assert.DoesNotContain("{language}", definition.InstructionsFor("en"));
        Assert.IsFalse(definition.Instructions.ContainsKey("general"));
        Assert.IsTrue(definition.FieldsFor("da-DK").ContainsKey("breakdowns"));
        Assert.IsFalse(definition.FieldsFor("vi").ContainsKey("breakdowns"));
        Assert.IsFalse(definition.Fields.ContainsKey("general"));

        var hash = definition.PromptHash;
        Assert.AreEqual(12, hash.Length);
        definition.Instructions["da"] += ".";
        Assert.AreNotEqual(hash, definition.PromptHash);
        hash = definition.PromptHash;
        definition.Fields["da"]["query"] += ".";
        Assert.AreNotEqual(hash, definition.PromptHash);
    }

    [TestMethod]
    [DataRow("""{"query":"q","keywords":"k","period":"p"}""", "no field \"period\"", DisplayName = "a field the intent doesn't have")]
    [DataRow("""{"query":"q"}""", "needs the field \"keywords\"", DisplayName = "without a field every language needs")]
    public void A_fields_file_is_checked_at_startup(string json, string error)
    {
        var file = Path.Combine(Directory.CreateTempSubdirectory().FullName, "search-intent.xx.fields.json");
        File.WriteAllText(file, json);

        var e = Assert.ThrowsExactly<InvalidOperationException>(() => SearchIntentAgentDefinition.ReadFields(file));
        StringAssert.Contains(e.Message, error);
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
