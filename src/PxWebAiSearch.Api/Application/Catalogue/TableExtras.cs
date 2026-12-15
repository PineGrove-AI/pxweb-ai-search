using System.Text.Json;
using System.Text.Json.Nodes;
using PxWebAiSearch.Api.Config;

namespace PxWebAiSearch.Api.Application.Catalogue;

/// <summary>What one table has besides PxWebApi's metadata, in one language.</summary>
/// <param name="Views">How often the table is viewed, which search favours.</param>
/// <param name="SemanticDescription">Written for search to find the table by: what it measures and the
/// words people use for it.</param>
public sealed record TableExtra(long Views, string? SemanticDescription);

/// <summary>
/// What PxWebApi doesn't have about the tables: an optional JSON file by table id, read again for every
/// build. A table may have any of the fields; fields it doesn't know are left alone.
/// <code>
/// { "FOLK1A": { "views": 45728, "semantic_description": { "da": "...", "en": "..." } } }
/// </code>
/// </summary>
public sealed class TableExtras(IndexingSettings settings, ILogger<TableExtras> logger)
{
    /// <summary>Characters of a <c>semantic_description</c>; longer ones are cut at a word. Not measured
    /// yet: every character competes with the title for the table's vector, as the values digest does.</summary>
    public const int SemanticDescriptionBudget = 1000;

    /// <summary>By table id, in <paramref name="language"/> or else its language (<c>en</c> for <c>en-GB</c>).</summary>
    /// <exception cref="IndexingException">The file isn't valid. Without it every table would lose what it
    /// gives them, so the catalogue being searched stays.</exception>
    public IReadOnlyDictionary<string, TableExtra> Read(string language)
    {
        var extras = new Dictionary<string, TableExtra>(StringComparer.Ordinal);
        if (!File.Exists(settings.ExtrasFile))
        {
            var old = Path.Combine(Path.GetDirectoryName(settings.ExtrasFile) ?? string.Empty, "table-views.csv");
            if (File.Exists(old))
                logger.LogWarning("{Old} is no longer read: view counts go in {File} now", old, settings.ExtrasFile);
            return extras;
        }

        JsonObject tables;
        try
        {
            tables = JsonNode.Parse(File.ReadAllText(settings.ExtrasFile)) as JsonObject
                ?? throw new IndexingException($"{settings.ExtrasFile} is not an object of tables.");
        }
        catch (JsonException e)
        {
            throw new IndexingException($"{settings.ExtrasFile} is not valid JSON: {e.Message}");
        }

        var cut = 0;
        foreach (var (id, node) in tables)
        {
            if (node is not JsonObject table)
                throw new IndexingException($"{id} in {settings.ExtrasFile} is not an object.");
            var views = table["views"] is JsonValue v && v.TryGetValue<long>(out var count) ? count : 0;
            var description = InLanguage(table["semantic_description"] as JsonObject, language)?.Trim();
            if (description?.Length > SemanticDescriptionBudget)
            {
                description = Cut(description, SemanticDescriptionBudget);
                cut++;
            }
            extras[id] = new TableExtra(views, string.IsNullOrEmpty(description) ? null : description);
        }
        logger.LogInformation("Extras for {Count} tables from {File}, {Descriptions} with a semantic description in {Language}",
            extras.Count, settings.ExtrasFile, extras.Values.Count(e => e.SemanticDescription is not null), language);
        if (cut > 0)
            logger.LogWarning("{Count} semantic descriptions in {Language} were cut to {Budget} characters",
                cut, language, SemanticDescriptionBudget);
        return extras;
    }

    private static string? InLanguage(JsonObject? texts, string language)
    {
        if (texts is null)
            return null;
        foreach (var code in new[] { language, language.Split('-', '_')[0] })
            foreach (var (key, value) in texts)
                if (string.Equals(key, code, StringComparison.OrdinalIgnoreCase)
                    && value is JsonValue text && text.TryGetValue<string>(out var s))
                    return s;
        return null;
    }

    private static string Cut(string text, int budget)
    {
        var end = text.LastIndexOf(' ', budget);
        return text[..(end > 0 ? end : budget)].TrimEnd();
    }
}
