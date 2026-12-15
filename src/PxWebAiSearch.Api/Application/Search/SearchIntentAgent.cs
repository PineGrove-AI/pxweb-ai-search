using System.ClientModel.Primitives;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using OpenAI.Chat;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;
using ChatResponseFormat = Microsoft.Extensions.AI.ChatResponseFormat;

namespace PxWebAiSearch.Api.Application.Search;

/// <summary>
/// What to look for in the knowledge base: a short description of the table wanted, in the catalogue's
/// own words, and exact terms that should also match.
/// </summary>
/// <example>"Hvor mange kvinder bor i Sengeløse?" becomes query "Befolkningen efter byområde, køn og
/// tid" with keywords befolkning, byområde, Sengeløse, køn.</example>
/// <remarks>
/// The same in every language: what the model is told about each field, and which fields a language asks for,
/// are in its prompt's fields file (Prompts/search-intent.{language}.fields.json). Values that aren't words of
/// the catalogue's language are codes (<see cref="Breakdown"/>, <see cref="Frequency"/>), the same everywhere.
/// <para><see cref="Breakdowns"/> and <see cref="Frequency"/> are not used by the search: they are returned as the
/// agent's reading of the question. They stay because asking for them makes the query better: without them
/// (prompt and schema otherwise the same) the expected table came first in 59% of eval questions instead of 66%.
/// That was measured in Danish; the other languages' fields file doesn't ask for them.</para>
/// <para><see cref="Years"/> are the years the question asks for figures from, which the search uses to move
/// tables that can't cover them down (<see cref="TablePeriods.DemoteOutside"/>). Only those written in the question
/// are kept.</para>
/// </remarks>
public sealed record SearchIntent(
    string Query,
    List<string> Keywords,
    List<Breakdown>? Breakdowns = null,
    Frequency? Frequency = null,
    List<int>? Years = null)
{
    /// <summary>How intents are written and read as JSON, and so the names the model answers with.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
    };

    /// <summary>A code's name in the JSON: <c>single_year_of_age</c>, <c>quarterly</c>.</summary>
    public static string NameOf<T>(T code) where T : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(code.ToString());
}

/// <summary>A breakdown a question asks for.</summary>
public enum Breakdown
{
    Municipality, Region, Province, LocalArea, Age, SingleYearOfAge, Sex, Industry, Sector, Ancestry, Education,
    SocioeconomicStatus, Country, FamilyType, MaritalStatus, Income, EnterpriseSize,
}

/// <summary>How often the figures a question asks for come.</summary>
public enum Frequency { Monthly, Quarterly, Annual }

/// <summary>
/// The search intent agent's configuration (the <c>SearchIntentAgent</c> section of appsettings.json):
/// which model it runs on, its system prompt, and how it samples.
/// </summary>
public sealed class SearchIntentAgentDefinition
{
    /// <summary>The chat model, by the API's name for it (MODELS_CHAT in compose.yml).</summary>
    public string Model { get; set; } = "gpt-4.1-mini";
    /// <summary>
    /// The system prompts' folder, relative to the app's content root: <c>search-intent.{language}.md</c>
    /// for languages with a prompt of their own, and <see cref="GeneralFile"/> for the others. Next to each, a
    /// <c>.fields.json</c> with the intent fields the language asks for and what the model is told about each.
    /// </summary>
    public string InstructionsFolder { get; set; } = "Prompts";
    /// <summary>0: the same question gives (nearly) the same intent, so an eval run measures the change, not the
    /// sampling. At 0.2 two identical runs differed by 2-4 points of pass@3.</summary>
    public float Temperature { get; set; }
    public int MaxOutputTokens { get; set; } = 512;
    /// <summary>Qwen-style reasoning before the answer, sent as vLLM's <c>chat_template_kwargs</c>. Off: the
    /// task is short extraction. Unset (null, or empty in the environment): not sent at all, for models
    /// without a chat template switch, such as OpenAI's, which refuse the unknown field.</summary>
    public bool? EnableThinking { get; set; }

    private const string GeneralFile = "search-intent.general.md";
    private const string GeneralFieldsFile = "search-intent.general.fields.json";

    /// <summary>The languages' own system prompts, read at startup.</summary>
    public Dictionary<string, string> Instructions { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The system prompt for all other languages, with <c>{language}</c> for the language's name.</summary>
    public string GeneralInstructions { get; set; } = string.Empty;
    /// <summary>The languages' own fields files: the intent's fields each asks for, by their JSON names, with what
    /// the model is told about each. A language without one has <see cref="GeneralFields"/>.</summary>
    public Dictionary<string, Dictionary<string, string>> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The fields for all other languages, with <c>{language}</c> for the language's name.</summary>
    public Dictionary<string, string> GeneralFields { get; set; } = [];

    /// <summary>Changes when any of the prompts or fields files does.</summary>
    public string PromptHash => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0',
        Instructions.OrderBy(i => i.Key, StringComparer.Ordinal).SelectMany(i => new[] { i.Key, i.Value }).Append(GeneralInstructions)
            .Concat(Fields.OrderBy(f => f.Key, StringComparer.Ordinal).SelectMany(f => new[] { f.Key, Flat(f.Value) }))
            .Append(Flat(GeneralFields))))))[..12];

    private static string Flat(Dictionary<string, string> fields) =>
        string.Join('\0', fields.OrderBy(f => f.Key, StringComparer.Ordinal).SelectMany(f => new[] { f.Key, f.Value }));

    /// <summary>The system prompt for a language; a regional one (<c>da-DK</c>) has its language's.</summary>
    public string InstructionsFor(string language) =>
        Instructions.GetValueOrDefault(Primary(language))
        ?? GeneralInstructions.Replace("{language}", NameOf(language), StringComparison.Ordinal);

    /// <summary>The fields a language asks for, with their descriptions.</summary>
    public Dictionary<string, string> FieldsFor(string language) =>
        Fields.GetValueOrDefault(Primary(language))
        ?? GeneralFields.ToDictionary(f => f.Key, f => f.Value.Replace("{language}", NameOf(language), StringComparison.Ordinal));

    /// <summary>
    /// The answer schema for a language: the intent's own, with only the fields the language asks for, each
    /// described in its words. The descriptions are instructions too: Danish ones would ask for a Danish answer.
    /// </summary>
    public JsonElement SchemaFor(string language)
    {
        var fields = FieldsFor(language);
        var schema = IntentSchema.DeepClone().AsObject();
        var properties = schema["properties"]!.AsObject();
        foreach (var name in properties.Select(p => p.Key).ToList())
        {
            if (!fields.TryGetValue(name, out var description))
            {
                properties.Remove(name);
                continue;
            }
            // The description first, as an attribute's would be.
            var property = new JsonObject { ["description"] = description };
            foreach (var (key, value) in properties[name]!.AsObject())
                property[key] = value?.DeepClone();
            properties[name] = property;
        }
        return JsonSerializer.SerializeToElement(schema);
    }

    /// <summary>The schema of <see cref="SearchIntent"/>, without descriptions: those are each language's.</summary>
    private static readonly JsonObject IntentSchema =
        JsonSerializer.SerializeToNode(AIJsonUtilities.CreateJsonSchema(typeof(SearchIntent), serializerOptions: SearchIntent.Json,
            inferenceOptions: new() { IncludeSchemaKeyword = true }))!.AsObject();

    internal static string Primary(string language) => language.Split('-', '_')[0];

    // "Vietnamese" for vi: clearer to a model than the code.
    private static string NameOf(string language)
    {
        try
        {
            return CultureInfo.GetCultureInfo(language, predefinedOnly: true).EnglishName;
        }
        catch (CultureNotFoundException)
        {
            return $"the language with code \"{language}\"";
        }
    }

    public static SearchIntentAgentDefinition FromConfiguration(IConfiguration configuration, string contentRoot)
    {
        var definition = configuration.GetSection("SearchIntentAgent").Get<SearchIntentAgentDefinition>() ?? new();
        var folder = Path.Combine(contentRoot, definition.InstructionsFolder);
        definition.GeneralInstructions = File.ReadAllText(Path.Combine(folder, GeneralFile));
        definition.GeneralFields = ReadFields(Path.Combine(folder, GeneralFieldsFile));
        foreach (var file in Directory.GetFiles(folder, "search-intent.*.md").Where(f => Path.GetFileName(f) != GeneralFile))
            definition.Instructions[Path.GetFileName(file).Split('.')[1]] = File.ReadAllText(file);
        foreach (var file in Directory.GetFiles(folder, "search-intent.*.fields.json").Where(f => Path.GetFileName(f) != GeneralFieldsFile))
            definition.Fields[Path.GetFileName(file).Split('.')[1]] = ReadFields(file);
        return definition;
    }

    /// <summary>A fields file, checked at startup: only the intent's fields, and at least the ones it can't do without.</summary>
    internal static Dictionary<string, string> ReadFields(string file)
    {
        var fields = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))
            ?? throw new InvalidOperationException($"{file} is empty.");
        var known = IntentSchema["properties"]!.AsObject().Select(p => p.Key).ToList();
        if (fields.Keys.FirstOrDefault(f => !known.Contains(f)) is { } unknown)
            throw new InvalidOperationException($"{file}: the search intent has no field \"{unknown}\" (it has {string.Join(", ", known)}).");
        if (IntentSchema["required"]!.AsArray().Select(r => r!.GetValue<string>()).FirstOrDefault(r => !fields.ContainsKey(r)) is { } missing)
            throw new InvalidOperationException($"{file}: every language needs the field \"{missing}\".");
        return new(fields, StringComparer.Ordinal);
    }
}

/// <summary>
/// Turns a user's question into a <see cref="SearchIntent"/> with one model call, the answer
/// constrained to the language's schema (vLLM guided decoding).
/// </summary>
public sealed class SearchIntentAgent(IChatClient chat, SearchIntentAgentDefinition definition)
{
    public async Task<SearchIntent> GetIntentAsync(string question, string language, CancellationToken ct)
    {
        List<ChatMessage> messages =
        [
            new(ChatRole.System, definition.InstructionsFor(language)),
            new(ChatRole.User, question),
        ];
        var options = new ChatOptions
        {
            Temperature = definition.Temperature,
            MaxOutputTokens = definition.MaxOutputTokens,
            ResponseFormat = ChatResponseFormat.ForJsonSchema(definition.SchemaFor(language), nameof(SearchIntent)),
        };
        // The thinking switch travels in chat_template_kwargs, which the OpenAI SDK has no property for.
        if (definition.EnableThinking is { } enableThinking)
            options.RawRepresentationFactory = _ => ModelReaderWriter.Read<ChatCompletionOptions>(BinaryData.FromString(
                new JsonObject
                {
                    ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = enableThinking },
                }.ToJsonString()))!;

        var response = await chat.GetResponseAsync(messages, options, ct);
        var intent = Read(response.Text, question);
        if (string.IsNullOrWhiteSpace(intent.Query))
            throw new SearchIntentException("The search intent agent did not return a valid intent.");
        return intent;
    }

    /// <summary>
    /// The model's answer, read field by field: a code it made up (a breakdown not in the list) is dropped, not the
    /// whole answer, as not every model is held to the schema. Breakdowns and frequency aren't searched with, so they
    /// are only kept to their codes, the breakdowns each once and in a fixed order. A year is only kept if it is
    /// written in the question: one the model made up would move tables for a period nobody asked about.
    /// </summary>
    private static SearchIntent Read(string text, string question)
    {
        JsonObject? answer;
        try
        {
            answer = JsonNode.Parse(text) as JsonObject;
        }
        catch (JsonException)
        {
            answer = null;
        }
        if (answer is null)
            throw new SearchIntentException($"The search intent agent did not return a valid intent: {text}");
        return new SearchIntent(
            Text(answer["query"]) ?? string.Empty,
            [.. Texts(answer["keywords"]).Where(k => !string.IsNullOrWhiteSpace(k))],
            [.. Texts(answer["breakdowns"]).Select(Code<Breakdown>).OfType<Breakdown>().Distinct().Order()],
            Code<Frequency>(Text(answer["frequency"])),
            [.. (answer["years"] as JsonArray ?? []).Select(n => n is JsonValue v && v.TryGetValue(out int year) ? year : (int?)null)
                .OfType<int>().Where(y => TablePeriods.Appears(question, y)).Distinct()]);
    }

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? text) ? text : null;

    private static IEnumerable<string> Texts(JsonNode? node) => (node as JsonArray ?? []).Select(Text).OfType<string>();

    private static T? Code<T>(string? name) where T : struct, Enum =>
        Enum.GetValues<T>().Cast<T?>().FirstOrDefault(c => SearchIntent.NameOf(c!.Value) == name?.Trim().ToLowerInvariant());
}

public sealed class SearchIntentException(string message) : Exception(message);
