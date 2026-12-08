using System.ClientModel.Primitives;
using System.ComponentModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using OpenAI.Chat;
using ChatMessage = Microsoft.Extensions.AI.ChatMessage;

namespace PxWebAiSearch.Api.Application.Search;

/// <summary>
/// What to look for in the knowledge base: a short description of the table wanted, in the catalogue's
/// own words, and exact terms that should also match.
/// </summary>
/// <example>"Hvor mange kvinder bor i Sengeløse?" becomes query "Befolkningen efter byområde, køn og
/// tid" with keywords befolkning, byområde, Sengeløse, køn.</example>
/// <remarks>
/// The descriptions go into the answer schema the model gets, so they are in the prompt's language
/// (Prompts/search-intent.da.md), which refers to the fields by their JSON names.
/// <see cref="GeneralSearchIntent"/> is the one for every other language.
/// <para><see cref="Breakdowns"/> and <see cref="Frequency"/> are not used by the search: they are returned as the
/// agent's reading of the question. They stay because asking for them makes the query better: without them
/// (prompt and schema otherwise the same) the expected table came first in 59% of eval questions instead of 66%.
/// That was measured in Danish; the other languages' prompt doesn't ask for them.</para>
/// </remarks>
public sealed record SearchIntent(
    [property: Description("En kort dansk frase i titelstil, som tabellen hedder.")] string Query,
    [property: Description("3-6 korte filtertermer.")] List<string> Keywords,
    [property: Description("De opdelinger, brugeren beder om, kun fra listen: kommune, region, landsdel, lokalområde, " +
        "alder, enkelte aldersår, køn, branche, sektor, herkomst, uddannelse, socioøkonomisk status, lande, familietype, " +
        "civilstand, indkomst, virksomhedsstørrelse. Tom liste, hvis brugeren ikke beder om nogen.")]
    List<string>? Breakdowns = null,
    [property: Description("månedlig, kvartalsvis eller årlig, hvis spørgsmålet siger det; ellers null.")]
    string? Frequency = null);

internal sealed record GeneralSearchIntent(
    [property: Description("A short phrase in the style of a table title, in the language the instructions name.")] string Query,
    [property: Description("3-6 short filter terms, in the same language.")] List<string> Keywords);

/// <summary>
/// The search intent agent's configuration (the <c>SearchIntentAgent</c> section of appsettings.json):
/// which model it runs on, its system prompt, and how it samples.
/// </summary>
public sealed class SearchIntentAgentDefinition
{
    /// <summary>The LiteLLM model name (deploy/litellm/).</summary>
    public string Model { get; set; } = "search-intent";
    /// <summary>
    /// The system prompts' folder, relative to the app's content root: <c>search-intent.{language}.md</c>
    /// for languages with a prompt of their own, and <see cref="GeneralFile"/> for the others.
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

    /// <summary>The languages' own system prompts, read at startup.</summary>
    public Dictionary<string, string> Instructions { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The system prompt for all other languages, with <c>{language}</c> for the language's name.</summary>
    public string GeneralInstructions { get; set; } = string.Empty;

    /// <summary>Changes when any of the prompts does.</summary>
    public string PromptHash => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\0',
        Instructions.OrderBy(i => i.Key, StringComparer.Ordinal).SelectMany(i => new[] { i.Key, i.Value }).Append(GeneralInstructions)))))[..12];

    /// <summary>The system prompt for a language; a regional one (<c>da-DK</c>) has its language's.</summary>
    public string InstructionsFor(string language) =>
        Instructions.GetValueOrDefault(Primary(language))
        ?? GeneralInstructions.Replace("{language}", NameOf(language), StringComparison.Ordinal);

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
        foreach (var file in Directory.GetFiles(folder, "search-intent.*.md").Where(f => Path.GetFileName(f) != GeneralFile))
            definition.Instructions[Path.GetFileName(file).Split('.')[1]] = File.ReadAllText(file);
        return definition;
    }
}

/// <summary>
/// Turns a user's question into a <see cref="SearchIntent"/> with one model call, the answer
/// constrained to the intent's JSON schema (vLLM guided decoding).
/// </summary>
public sealed class SearchIntentAgent(IChatClient chat, SearchIntentAgentDefinition definition)
{
    private static readonly HashSet<string> Frequencies = new(StringComparer.Ordinal) { "månedlig", "kvartalsvis", "årlig" };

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
        };
        // The thinking switch travels in chat_template_kwargs, which the OpenAI SDK has no property for.
        if (definition.EnableThinking is { } enableThinking)
            options.RawRepresentationFactory = _ => ModelReaderWriter.Read<ChatCompletionOptions>(BinaryData.FromString(
                new JsonObject
                {
                    ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = enableThinking },
                }.ToJsonString()))!;

        // The schema's descriptions are instructions too: Danish ones would ask for a Danish answer.
        var intent = SearchIntentAgentDefinition.Primary(language).Equals("da", StringComparison.OrdinalIgnoreCase)
            ? await AskAsync<SearchIntent>(messages, options, ct)
            : await AskAsync<GeneralSearchIntent>(messages, options, ct) is { } general
                ? new SearchIntent(general.Query, general.Keywords)
                : null;
        if (string.IsNullOrWhiteSpace(intent?.Query))
            throw new SearchIntentException("The search intent agent did not return a valid intent.");

        return intent with
        {
            Keywords = intent.Keywords?.Where(k => !string.IsNullOrWhiteSpace(k)).ToList() ?? [],
            // Nothing searches with them, so no word list keeps them in check: only trimmed, lower-cased,
            // de-duplicated and sorted, and an empty one dropped.
            Breakdowns = [.. (intent.Breakdowns ?? []).Select(b => b.Trim().ToLowerInvariant()).Where(b => b.Length > 0)
                .Distinct().Order(StringComparer.Ordinal)],
            Frequency = intent.Frequency?.Trim().ToLowerInvariant() is { } f && Frequencies.Contains(f) ? f : null,
        };
    }

    private async Task<T?> AskAsync<T>(List<ChatMessage> messages, ChatOptions options, CancellationToken ct) where T : class
    {
        var response = await chat.GetResponseAsync<T>(messages, options, useJsonSchemaResponseFormat: true, cancellationToken: ct);
        return response.TryGetResult(out var answer)
            ? answer
            : throw new SearchIntentException($"The search intent agent did not return a valid intent: {response.Text}");
    }
}

public sealed class SearchIntentException(string message) : Exception(message);
