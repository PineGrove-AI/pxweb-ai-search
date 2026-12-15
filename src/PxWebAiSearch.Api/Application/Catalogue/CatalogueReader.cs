using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PxWebAiSearch.Api.Application.Search;
using PxWebAiSearch.Api.Config;
using PxWebAiSearch.Api.Infrastructure.PxWebApi;

namespace PxWebAiSearch.Api.Application.Catalogue;

/// <param name="Fingerprint">Of the table list: another one means PxWebApi's search index was rebuilt with changes.</param>
/// <param name="Skipped">Tables PxWebApi lists but could not give the metadata of.</param>
public sealed record CatalogueData(JsonArray Tables, List<TableValue> Values, string Fingerprint, List<string> Skipped);

/// <summary>A catalogue could not be read or published. The one being searched stays.</summary>
public sealed class IndexingException(string message) : Exception(message);

/// <summary>Reads a language's tables and their values from PxWebApi, as <see cref="CatalogueBuilder"/> takes them.</summary>
public sealed partial class CatalogueReader(PxWebApiClient pxWebApi, IndexingSettings settings, TableExtras extras)
{
    private const int Attempts = 3;

    /// <summary>2025, 2026K3, 2024M05, 2000:2004, 1983M05D10 ...</summary>
    [GeneratedRegex(@"^(1[5-9]|20|21)\d\d(?!\d)")]
    private static partial Regex Period();

    public async Task<string> GetFingerprintAsync(string language, CancellationToken ct) =>
        Fingerprint(await pxWebApi.GetTablesAsync(language, ct));

    public async Task<CatalogueData> ReadAsync(string language, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            var listed = await pxWebApi.GetTablesAsync(language, ct);
            var fingerprint = Fingerprint(listed);
            var (data, read) = await ReadTablesAsync(listed, fingerprint, language, ct);
            // PxWebApi's data may have been swapped meanwhile, and a swap can change values without changing
            // the list. Never mix two versions: when every table says the same once more and the list is the
            // same, all of it was there at one moment, between the two readings.
            if (await SaysTheSameAsync(read, language, ct) && await GetFingerprintAsync(language, ct) == fingerprint)
                return data;
        }
        throw new IndexingException($"PxWebApi's tables kept changing while they were read ({Attempts} times).");
    }

    /// <returns>The data, and a hash of each table's metadata as it was read.</returns>
    private async Task<(CatalogueData Data, ConcurrentDictionary<string, string> Read)> ReadTablesAsync(
        List<JsonObject> listed, string fingerprint, string language, CancellationToken ct)
    {
        var words = CatalogueWords.For(language);
        var tableExtras = extras.Read(language);
        var read = new (JsonObject Table, List<TableValue> Values)?[listed.Count];
        var hashes = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
        var skipped = new ConcurrentBag<string>();

        await Parallel.ForEachAsync(Enumerable.Range(0, listed.Count),
            new ParallelOptions { MaxDegreeOfParallelism = settings.Parallel, CancellationToken = ct },
            async (i, token) =>
            {
                var id = Text(listed[i], "id")!;
                try
                {
                    var metadata = await pxWebApi.GetMetadataAsync(id, language, token);
                    read[i] = Map(listed[i], metadata, words, tableExtras);
                    hashes[id] = Hash(metadata);
                }
                // One broken table must not keep the others out; no answer at all is PxWebApi's problem.
                catch (PxWebApiException e) when (e.Status is not null)
                {
                    skipped.Add(id);
                }
            });

        var allowed = Math.Max(settings.MaxSkipped, (int)(listed.Count * settings.MaxSkippedShare));
        if (skipped.Count > allowed || (listed.Count > 0 && skipped.Count == listed.Count))
            throw new IndexingException(
                $"PxWebApi could not give the metadata of {skipped.Count} of {listed.Count} tables, such as {skipped.Order().First()}.");

        var tables = new JsonArray();
        var values = new List<TableValue>();
        foreach (var table in read)
        {
            if (table is not { } t)
                continue;
            tables.Add(t.Table);
            values.AddRange(t.Values);
        }
        return (new CatalogueData(tables, values, fingerprint, [.. skipped.Order(StringComparer.Ordinal)]), hashes);
    }

    /// <summary>Whether each table's metadata is still what was read. Not from PxWebApi's cache: the client
    /// asks past it.</summary>
    private async Task<bool> SaysTheSameAsync(ConcurrentDictionary<string, string> read, string language, CancellationToken ct)
    {
        var same = true;
        await Parallel.ForEachAsync(read,
            new ParallelOptions { MaxDegreeOfParallelism = settings.Parallel, CancellationToken = ct },
            async (table, token) =>
            {
                if (!Volatile.Read(ref same))
                    return;
                try
                {
                    if (Hash(await pxWebApi.GetMetadataAsync(table.Key, language, token)) != table.Value)
                        Volatile.Write(ref same, false);
                }
                catch (PxWebApiException e) when (e.Status is not null)
                {
                    Volatile.Write(ref same, false);
                }
            });
        return same;
    }

    private static string Hash(JsonObject metadata) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(metadata.ToJsonString())));

    internal static (JsonObject Table, List<TableValue> Values) Map(
        JsonObject listed, JsonObject metadata, CatalogueWords words, IReadOnlyDictionary<string, TableExtra> extras)
    {
        var id = Text(listed, "id")!;
        var dimensions = metadata["dimension"]?.AsObject() ?? [];
        var codes = metadata["id"]?.AsArray().Select(n => n!.GetValue<string>())
            .Where(code => dimensions[code]?["category"] is JsonObject).ToList() ?? [];
        var metric = Role(metadata, "metric");
        var time = Role(metadata, "time");
        var first = Text(listed, "firstPeriod");
        var last = Text(listed, "lastPeriod");
        // PX files only say which variable is the time with TIMEVAL, which many don't have.
        if (time.Count == 0 && codes.LastOrDefault(c => !metric.Contains(c) && IsTime(dimensions[c]!)) is { } found)
        {
            time.Add(found);
            var periods = Labels(dimensions[found]!["category"]!.AsObject()).Order(StringComparer.Ordinal).ToList();
            (first, last) = (periods[0], periods[^1]);
        }
        var levels = (listed["paths"] as JsonArray)?.FirstOrDefault()?.AsArray()
            .Select(level => Text(level!.AsObject(), "label") ?? string.Empty)
            .Where(label => label.Length > 0).ToList() ?? [];

        var table = new JsonObject { ["maintable"] = id };
        for (var i = 0; i < Math.Min(levels.Count, 3); i++)
            // Deeper levels than the third belong with it: it is the table's subject family.
            table[$"level{i + 1}"] = i == 2 ? string.Join(" - ", levels.Skip(2)) : levels[i];
        var listedLabel = Text(listed, "label") ?? id;
        var title = Title(id, listedLabel, first, last);
        table["label"] = title;
        // PX files' DESCRIPTION is their title as well, which PxWebApi gives as the label then.
        if (Text(listed, "description")?.Trim() is { Length: > 0 } description
            && !description.Equals(listedLabel.Trim(), StringComparison.OrdinalIgnoreCase)
            && !description.Equals(title, StringComparison.OrdinalIgnoreCase))
            table["description"] = description;
        var extra = extras.GetValueOrDefault(id);
        if (extra?.SemanticDescription is { } semantic)
            table["semantic_description"] = semantic;
        table["updated"] = Text(listed, "updated")?.TrimEnd('Z');
        table["visninger"] = extra?.Views ?? 0;
        table["starttidspunkt"] = first;
        table["sluttidspunkt"] = last;
        // The same span as dates, which the knowledge base can filter on (TablePeriods.Covering).
        var (start, end) = TablePeriods.SpanOf(first, last);
        if (start is not null)
            table[TablePeriods.StartField] = start;
        if (end is not null)
            table[TablePeriods.EndField] = end;
        if (words.TimeScales.GetValueOrDefault(Text(listed, "timeUnit") ?? string.Empty) is { } timeScale)
            table["timescale"] = timeScale;

        var units = new List<string>();
        var values = new List<TableValue>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var code in codes)
        {
            var dimension = dimensions[code]!.AsObject();
            var category = dimension["category"]!.AsObject();
            if (metric.Contains(code) && category["unit"] is JsonObject unitOf)
                units.AddRange(unitOf.Select(u => Text(u.Value as JsonObject, "base")).OfType<string>().Where(u => u.Length > 0));
            var labels = Labels(category);
            // The periods are in the record already, and a single contents is the title again.
            if (time.Contains(code) || (metric.Contains(code) && labels.Count < 2))
                continue;
            // By name, not code: codes are only unique within a table ("V1" in every PX file).
            var name = Text(dimension, "label") is { Length: > 0 } label ? label : code;
            if (!names.Add(name))
                name = $"{name} ({code})";
            values.AddRange(labels.Select(value => new TableValue(id, name, name, value)));
        }
        if (units.Distinct().ToList() is { Count: > 0 and <= 3 } distinct)
            table["unit"] = string.Join(", ", distinct);
        return (table, values);
    }

    /// <summary>
    /// The title as people know it. From a CNMM database PxWebApi ends it with the periods
    /// (<c>2006M01-2026M10</c>), and some sites start it with the table's id; both are fields of their own,
    /// and periods would make it another title every month.
    /// </summary>
    internal static string Title(string id, string label, string? first, string? last)
    {
        var title = label.Trim();
        if (title.StartsWith(id + ":", StringComparison.OrdinalIgnoreCase))
            title = title[(id.Length + 1)..].Trim();
        if (!string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(last))
            foreach (var dash in new[] { "-", " - ", "–", " – " })
                if (title.EndsWith($" {first}{dash}{last}", StringComparison.Ordinal))
                {
                    title = title[..^$" {first}{dash}{last}".Length].Trim();
                    break;
                }
        return title.Length > 0 ? title : label;
    }

    private static bool IsTime(JsonNode dimension) =>
        Labels(dimension["category"]!.AsObject()) is { Count: > 0 } labels && labels.All(label => Period().IsMatch(label));

    private static List<string> Labels(JsonObject category)
    {
        var labels = category["label"] as JsonObject;
        // "index" gives the order: an object of positions, or an array of codes.
        var codes = category["index"] switch
        {
            JsonObject index => index.OrderBy(i => i.Value!.GetValue<int>()).Select(i => i.Key),
            JsonArray index => index.Select(i => i!.GetValue<string>()),
            _ => labels?.Select(l => l.Key) ?? [],
        };
        return codes.Select(code => Text(labels, code) ?? code).ToList();
    }

    private static HashSet<string> Role(JsonObject metadata, string role) =>
        (metadata["role"]?[role] as JsonArray)?.Select(n => n!.GetValue<string>()).ToHashSet(StringComparer.Ordinal) ?? [];

    private static string Fingerprint(List<JsonObject> tables)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var table in tables.OrderBy(t => Text(t, "id"), StringComparer.Ordinal))
            foreach (var (name, value) in table)
                // Links have the request's URL in them.
                if (name != "links")
                    hash.AppendData(Encoding.UTF8.GetBytes($"{name}={value?.ToJsonString()}\n"));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string? Text(JsonObject? o, string key) =>
        o?[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
