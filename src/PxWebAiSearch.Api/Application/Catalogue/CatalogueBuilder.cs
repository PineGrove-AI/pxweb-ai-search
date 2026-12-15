using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace PxWebAiSearch.Api.Application.Catalogue;

/// <summary>One value of one dimension of one table.</summary>
/// <param name="Label">The dimension's readable name (<c>OMRÅDE</c> is <c>område</c>).</param>
public sealed record TableValue(
    [property: JsonPropertyName("maintable")] string Table,
    [property: JsonPropertyName("variable")] string Variable,
    [property: JsonPropertyName("varpres")] string Label,
    [property: JsonPropertyName("values")] string Value);

/// <summary>What the build did, for the caller to keep an eye on.</summary>
/// <param name="ByTableCode">Titles only the table code tells apart: opaque, so keep it low.</param>
public sealed record CatalogueStats(
    int Tables,
    int Unique,
    int FrequencyAdded,
    int Disambiguated,
    int ByDimensions,
    int ByValues,
    int ByPeriod,
    int ByTableCode,
    int Vintages,
    int ParallelSlices,
    int TrueDuplicates,
    int WithValues,
    int WithKeywords);

public sealed record CatalogueBuild(JsonArray Tables, CatalogueStats Stats);

/// <summary>
/// PxWebApi's table metadata made ready for the knowledge base's hybrid search: one record per table,
/// from the tables' metadata (<see cref="CatalogueReader"/>) and their values.
/// </summary>
/// <remarks>
/// <para>The raw title is not enough to search on. Titles are not unique: AUF02, AUL01 and AULK01 are
/// all "Fuldtidsledige efter område, ydelsestype, a-kasse, alder, køn og tid", monthly, yearly and
/// quarterly. And titles name dimensions, not values: a title says "efter drivmiddel", the user types
/// "elbiler".</para>
/// <para>So each record gets the publication frequency in its title, a <c>disambiguated</c> suffix
/// where titles still collide, a small <c>values</c> digest that is embedded (so kept to a budget and
/// spent on values that tell this table apart), and the complete value list in <c>_keywords</c>, which
/// the knowledge base indexes for keywords but never embeds or reranks.</para>
/// <para>The two value fields exist for opposite reasons. Every token in <c>values</c> competes with the
/// title for the document's vector, so a value earns its place only if it helps identify this table:
/// "Aalborg" is in 402 of 2307 tables, and spending budget on it makes 402 tables look more alike.
/// Nothing in <c>_keywords</c> reaches the vector, so there it costs only index size, and it is what a
/// user types. Both belong on the same record: hybrid search finds a table by meaning through its title
/// and by keyword through its values, and a match on both is what lifts it above its siblings.</para>
/// <para>Collisions are resolved by the first rule that separates the group: the dimensions only some
/// members have, then the values of the dimension that best separates them, then the period, and last
/// the table code (opaque, so <see cref="CatalogueStats.ByTableCode"/> is worth watching).</para>
/// </remarks>
public static partial class CatalogueBuilder
{
    // Tuning. Settled by a retrieval eval over 79 real questions: change them only alongside a re-run.

    /// <summary>Characters of <c>values</c> per table. 1200 measured ~8 points of top-3 worse than 800:
    /// more value text dilutes the title's share of the embedding.</summary>
    public const int ValueBudget = 800;
    /// <summary>Values taken from the leading (most significant) dimension.</summary>
    public const int LeadDimensionMax = 30;
    /// <summary>Values guaranteed to every dimension before the leading one takes the rest.</summary>
    public const int ValueFloor = 3;
    /// <summary>A value more tables than this carry is ubiquitous, used only to fill a dimension's floor.
    /// 150 demotes the municipalities (~400), regions (~412) and køn (~600), keeps nationalities (70-90)
    /// and a-kasser (~8).</summary>
    public const int ValueDfMax = 150;
    /// <summary>A value more than this share of its own subject family (<c>level3</c>) carries is
    /// ubiquitous too, however rare in the whole bank: five barometer tables (KBI01, KBI02, ...) share
    /// every branch name, and those would otherwise take the budget from the one dimension that tells
    /// them apart.</summary>
    public const double FamilyDfMaxShare = 0.5;
    /// <summary>Smaller families are left alone: with two members, "more than half" is anything either has.</summary>
    public const int FamilyMinSize = 3;
    /// <summary>The field the knowledge base indexes for keywords only.</summary>
    public const string KeywordsField = "_keywords";
    /// <summary>Characters of <see cref="KeywordsField"/>. A cap is not optional: PostgreSQL refuses a
    /// tsvector over 1 MB, and KN8Y alone has 2 MB of commodity codes. 20000 leaves 98% of tables complete.</summary>
    public const int FullValuesBudget = 20_000;

    // Fields the build adds, left out when looking for true duplicates.
    private static readonly HashSet<string> AddedFields = new(StringComparer.Ordinal)
    {
        "maintable", "disambiguated", "canonical", "canonical_table", "family_type",
    };

    // The fields an indexer that writes a record as text should meet first: "disambiguated" is the rest
    // of the title, so it belongs beside the description, not after the digest. The written descriptions
    // come next: they say what the title doesn't.
    private static readonly string[] HeadFields =
        ["maintable", "level1", "level2", "level3", "description", "disambiguated", "pxweb_description", "semantic_description"];

    /// <summary>Leading classification codes: "01 FØDEVARER", "H302050 Fødevareuddannelser", "657-00657
    /// Herning Kommune". Nobody types them.</summary>
    [GeneratedRegex(@"^[A-ZÆØÅ]?\d[\w.\-]*\s+(?=\D)")]
    private static partial Regex CodePrefix();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    /// <summary>
    /// The catalogue, in the language <paramref name="words"/> are in. The table records are changed in place and come back in
    /// <see cref="CatalogueBuild.Tables"/>; fields the build doesn't know are kept as they are.
    /// </summary>
    /// <exception cref="InvalidOperationException">Two titles are still the same.</exception>
    public static CatalogueBuild Build(JsonArray tableArray, IEnumerable<TableValue> rawValues, CatalogueWords words)
    {
        var tables = tableArray.Select(n => n!.AsObject()).ToList();

        // --- Lookups ---
        // Dimensions in the order the export first lists them for the table: ties in significance keep it.
        var tableVars = new Dictionary<string, OrderedDictionary<string, HashSet<string>>>(StringComparer.Ordinal);
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var v in rawValues)
        {
            if (!tableVars.TryGetValue(v.Table, out var dims))
                tableVars[v.Table] = dims = new(StringComparer.Ordinal);
            if (!dims.TryGetValue(v.Variable, out var vals))
                dims[v.Variable] = vals = new(StringComparer.Ordinal);
            vals.Add(v.Value);
            labels[v.Variable] = v.Label;
        }
        string Label(string variable) => labels.GetValueOrDefault(variable, variable);
        OrderedDictionary<string, HashSet<string>> DimsOf(string tid) => tableVars.GetValueOrDefault(tid) ?? new();

        // How many tables have each dimension: ones most have (køn, alder, område) say little.
        var dimFrequency = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var dims in tableVars.Values)
            foreach (var variable in dims.Keys)
                dimFrequency[variable] = dimFrequency.GetValueOrDefault(variable) + 1;

        // How many tables carry each value, counted on the normalised form, which is what reaches the index.
        var valueTables = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (tid, dims) in tableVars)
            foreach (var vals in dims.Values)
                foreach (var raw in vals)
                {
                    var key = Lower(NormaliseValue(raw));
                    if (!valueTables.TryGetValue(key, out var tids))
                        valueTables[key] = tids = new(StringComparer.Ordinal);
                    tids.Add(tid);
                }
        var valueDf = valueTables.ToDictionary(kv => kv.Key, kv => kv.Value.Count, StringComparer.Ordinal);

        // The same within a subject family: a value can be rare in the bank yet carried by every table
        // it is confused with.
        var tableLevel3 = new Dictionary<string, string>(StringComparer.Ordinal);
        var familySize = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var t in tables)
        {
            var level3 = Family(t);
            tableLevel3[Str(t, "maintable")!] = level3;
            familySize[level3] = familySize.GetValueOrDefault(level3) + 1;
        }
        var familyValueCount = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        foreach (var (tid, dims) in tableVars)
        {
            var level3 = tableLevel3.GetValueOrDefault(tid, string.Empty);
            if (!familyValueCount.TryGetValue(level3, out var counts))
                familyValueCount[level3] = counts = new(StringComparer.Ordinal);
            var present = new HashSet<string>(dims.Values.SelectMany(vals => vals).Select(raw => Lower(NormaliseValue(raw))),
                StringComparer.Ordinal);
            foreach (var value in present)
                counts[value] = counts.GetValueOrDefault(value) + 1;
        }

        bool IsFamilyBoilerplate(string value, string level3)
        {
            var size = familySize.GetValueOrDefault(level3);
            if (size < FamilyMinSize || FamilyDfMaxShare >= 1.0)
                return false;
            var count = familyValueCount.TryGetValue(level3, out var counts) ? counts.GetValueOrDefault(Lower(value)) : 0;
            return (double)count / size > FamilyDfMaxShare;
        }

        bool IsUbiquitous(string value, string level3) =>
            (ValueDfMax > 0 && valueDf.GetValueOrDefault(Lower(value)) > ValueDfMax) || IsFamilyBoilerplate(value, level3);

        int Position(string description, string variable) =>
            Lower(description).IndexOf(Lower(Label(variable)), StringComparison.Ordinal);

        // --- The embedded digest ---
        string BuildValueDigest(string tid, string description, string level3)
        {
            var cleaned = new OrderedDictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var (variable, vals) in DimsOf(tid))
                if (CleanSorted(vals, words) is { Count: > 0 } clean)
                    cleaned[variable] = clean;
            if (cleaned.Count == 0)
                return string.Empty;

            var distinctive = cleaned.ToDictionary(kv => kv.Key, kv => kv.Value.Where(v => !IsUbiquitous(v, level3)).ToList());
            var ubiquitous = cleaned.ToDictionary(kv => kv.Key, kv => kv.Value.Where(v => IsUbiquitous(v, level3)).ToList());

            // A dimension whose values are nearly all bank-wide boilerplate ("område": the same 98 names as
            // 400 other tables) names the table's shape, never its subject, so it goes behind the others.
            bool IsGeneric(string variable) =>
                distinctive[variable].Count <= Math.Max(1, cleaned[variable].Count / 5);

            // Titles list dimensions by significance, as Statistics Denmark's do ("X efter A, B, C og tid").
            (int Generic, int Absent, int Order) Significance(string variable)
            {
                var generic = IsGeneric(variable) ? 1 : 0;
                var position = Position(description, variable);
                return position >= 0 ? (generic, 0, position) : (generic, 1, -dimFrequency.GetValueOrDefault(variable));
            }

            var ordered = cleaned.Keys.OrderBy(Significance).ToList();

            string Render(string variable, int count)
            {
                var vals = cleaned[variable];
                // The budget goes to values that tell this table apart; ubiquitous ones only fill the floor.
                var pool = distinctive[variable];
                if (pool.Count < count)
                    pool = [.. pool, .. ubiquitous[variable].Take(count - pool.Count)];
                // The leading dimension is read from the head, where classification order puts the top-level
                // groups people search with; the others evenly across their range.
                var chosen = variable == ordered[0] ? pool.Take(count).ToList() : PickSpread(pool, count);
                var text = $"{Label(variable)}: " + string.Join(", ", chosen);
                return vals.Count > chosen.Count ? text + words.AndOthers : text;
            }

            int Total(Dictionary<string, int> allocation) =>
                allocation.Where(a => a.Value > 0).Sum(a => Render(a.Key, a.Value).Length)
                + 2 * (Math.Max(allocation.Count, 1) - 1);

            // Pass 1: a floor for every dimension, dropping the least significant until the floors fit.
            var allowance = cleaned.ToDictionary(kv => kv.Key, kv => Math.Min(ValueFloor, kv.Value.Count), StringComparer.Ordinal);
            while (allowance.Count > 1 && Total(allowance) > ValueBudget)
                allowance.Remove(ordered.Last(allowance.ContainsKey));

            // Pass 2: the leading dimension takes what is left, but only up to its distinctive values:
            // padding it with ubiquitous ones would spend the surplus re-listing the municipalities.
            var lead = ordered.First(allowance.ContainsKey);
            var leadCap = Math.Min(LeadDimensionMax, Math.Max(distinctive[lead].Count, allowance[lead]));
            while (allowance[lead] < leadCap)
            {
                allowance[lead]++;
                if (Total(allowance) > ValueBudget)
                {
                    allowance[lead]--;
                    break;
                }
            }

            return string.Join("; ", ordered.Where(allowance.ContainsKey).Select(v => Render(v, allowance[v])));
        }

        // --- The keyword-only field ---
        // Every value, unfiltered: here a ubiquitous value costs only index size, and may be what a user
        // types. Most significant dimension first, so the budget, when it binds, cuts the least.
        string BuildFullValues(string tid, string description)
        {
            var parts = new List<string>();
            var used = 0;
            var dims = DimsOf(tid);
            (int Absent, int Order) Significance(string variable)
            {
                var position = Position(description, variable);
                return position >= 0 ? (0, position) : (1, -dimFrequency.GetValueOrDefault(variable));
            }

            foreach (var variable in dims.Keys.OrderBy(Significance))
            {
                var vals = CleanSorted(dims[variable], words);
                if (vals.Count == 0)
                    continue;
                var label = Label(variable);
                var remaining = FullValuesBudget - used - label.Length - 2;
                if (remaining <= 0)
                    break;
                var kept = new List<string>();
                foreach (var value in vals)
                {
                    if (remaining - (value.Length + 2) < 0)
                        break;
                    kept.Add(value);
                    remaining -= value.Length + 2;
                }
                if (kept.Count == 0)
                    break;
                var chunk = $"{label}: " + string.Join(", ", kept);
                parts.Add(chunk);
                used += chunk.Length + 2;
            }
            return string.Join("; ", parts);
        }

        // --- Frequency into the title ---
        // Before grouping, so families that differ only in how often they publish stop colliding at the
        // root. Appended: the head of a title carries most of the embedding's weight.
        var frequencyAdded = 0;
        foreach (var t in tables)
        {
            if (words.Frequencies.GetValueOrDefault(Str(t, "timescale") ?? string.Empty) is { } label
                && !Lower(Str(t, "description")!).Contains(label, StringComparison.Ordinal))
            {
                t["description"] = $"{Str(t, "description")} ({label})";
                frequencyAdded++;
            }
        }

        string PeriodOf(JsonObject t)
        {
            var label = words.Frequencies.GetValueOrDefault(Str(t, "timescale") ?? string.Empty);
            return FormatPeriod(Str(t, "starttidspunkt"), Str(t, "sluttidspunkt"), Str(t, "timescale"), words,
                skipFrequency: words.Frequencies.Count == 0 || label is not null && Lower(Str(t, "description")!).Contains(label, StringComparison.Ordinal));
        }

        // --- Disambiguate colliding titles ---
        var groups = new OrderedDictionary<string, List<int>>(StringComparer.Ordinal);
        for (var i = 0; i < tables.Count; i++)
        {
            var description = Str(tables[i], "description")!;
            if (!groups.TryGetValue(description, out var indices))
                groups[description] = indices = [];
            indices.Add(i);
        }

        int unique = 0, disambiguated = 0, byDimensions = 0, byValues = 0, byPeriod = 0, byTableCode = 0;
        int vintages = 0, parallelSlices = 0, trueDuplicates = 0;

        void SetPeriodOnly(List<int> indices)
        {
            foreach (var i in indices)
            {
                tables[i]["disambiguated"] = $"({PeriodOf(tables[i])})";
                disambiguated++;
            }
            byPeriod++;
        }

        foreach (var indices in groups.Values)
        {
            if (indices.Count == 1)
            {
                unique++;
                continue;
            }

            var ids = indices.Select(i => Str(tables[i], "maintable")!).ToList();
            var memberVarnames = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            foreach (var tid in ids)
                memberVarnames[tid] = new HashSet<string>(DimsOf(tid).Keys, StringComparer.Ordinal);
            var allHaveVars = ids.All(tid => memberVarnames[tid].Count > 0);

            // 1. Differing dimensions: name what is unique to each member.
            if (allHaveVars && CountDistinct(memberVarnames.Values) > 1)
            {
                var common = Intersect(memberVarnames.Values);
                foreach (var i in indices)
                {
                    var uniqueVars = memberVarnames[Str(tables[i], "maintable")!].Except(common).ToList();
                    var names = string.Join(", ", uniqueVars.Select(Label).Order(StringComparer.Ordinal));
                    tables[i]["disambiguated"] = uniqueVars.Count > 0
                        ? $"({PeriodOf(tables[i])}, {words.By}{names})"
                        : $"({PeriodOf(tables[i])})";
                    disambiguated++;
                }
                byDimensions++;
            }
            // 2. Same dimensions: summarise the one that best separates them.
            else if (allHaveVars)
            {
                string? bestVar = null;
                (int Distinct, int Size, string Var) best = (0, 0, string.Empty);
                foreach (var variable in Intersect(memberVarnames.Values).Order(StringComparer.Ordinal))
                {
                    var valSets = ids.Select(tid => DimsOf(tid)[variable]).ToList();
                    (int Distinct, int Size, string Var) key = (CountDistinct(valSets), valSets.Sum(s => s.Count), variable);
                    if (key.Distinct > best.Distinct || (key.Distinct == best.Distinct && CompareKey(key, best) > 0))
                        (bestVar, best) = (variable, key);
                }

                if (bestVar is not null && best.Distinct > 1)
                {
                    foreach (var i in indices)
                    {
                        var tid = Str(tables[i], "maintable")!;
                        var siblings = new HashSet<string>(StringComparer.Ordinal);
                        foreach (var other in ids)
                            if (other != tid)
                                siblings.UnionWith(DimsOf(other)[bestVar]);
                        var summary = SummariseValues(DimsOf(tid)[bestVar], words, exclude: siblings);
                        tables[i]["disambiguated"] = summary.Length > 0
                            ? $"({PeriodOf(tables[i])}, {Label(bestVar)}: {summary})"
                            : $"({PeriodOf(tables[i])})";
                        disambiguated++;
                    }
                    byValues++;
                }
                else
                    SetPeriodOnly(indices);
            }
            // 3. No value data at all: period only.
            else
                SetPeriodOnly(indices);

            // 4. Anything still identical: the table code.
            var seen = new OrderedDictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (var i in indices)
            {
                var title = Str(tables[i], "disambiguated")!;
                if (!seen.TryGetValue(title, out var same))
                    seen[title] = same = [];
                same.Add(i);
            }
            foreach (var (title, same) in seen)
            {
                if (same.Count < 2)
                    continue;
                foreach (var i in same)
                {
                    var code = Str(tables[i], "maintable");
                    tables[i]["disambiguated"] = title.EndsWith(')') ? $"{title[..^1]}, {code})" : $"{title} ({code})";
                }
                byTableCode += same.Count;
            }

            // The family's kind, and its most recent member as canonical.
            var fingerprints = new OrderedDictionary<string, List<int>>(StringComparer.Ordinal);
            foreach (var i in indices)
            {
                var fingerprint = Fingerprint(tables[i]);
                if (!fingerprints.TryGetValue(fingerprint, out var same))
                    fingerprints[fingerprint] = same = [];
                same.Add(i);
            }
            var periods = indices
                .Select(i => (Str(tables[i], "starttidspunkt") ?? "", Str(tables[i], "sluttidspunkt") ?? "", Str(tables[i], "timescale") ?? ""))
                .Distinct()
                .Count();
            foreach (var same in fingerprints.Values)
            {
                if (same.Count > 1)
                {
                    foreach (var i in same)
                        tables[i]["family_type"] = "true_duplicate";
                    trueDuplicates += same.Count;
                }
                else if (periods == 1)
                {
                    tables[same[0]]["family_type"] = "parallel_slice";
                    parallelSlices++;
                }
                else
                {
                    tables[same[0]]["family_type"] = "vintage";
                    vintages++;
                }
            }

            // Latest end, then earliest start; the first of equals.
            var latest = indices[0];
            foreach (var i in indices.Skip(1))
                if (CompareRecency(tables[i], tables[latest]) > 0)
                    latest = i;
            tables[latest]["canonical"] = true;
            foreach (var i in indices)
            {
                if (i == latest)
                    continue;
                tables[i]["canonical"] = false;
                tables[i]["canonical_table"] = Str(tables[latest], "maintable");
            }
        }

        // --- Value fields ---
        // A numeric field anything ranks on needs a value on every record; the source has nulls.
        foreach (var t in tables)
            if (t["visninger"] is null)
                t["visninger"] = 0;

        int withValues = 0, withKeywords = 0;
        foreach (var t in tables)
        {
            var tid = Str(t, "maintable")!;
            var description = Str(t, "description") ?? string.Empty;
            var digest = BuildValueDigest(tid, description, Family(t));
            if (digest.Length > 0)
            {
                t["values"] = digest;
                withValues++;
            }
            var full = BuildFullValues(tid, description);
            if (full.Length > 0)
            {
                t[KeywordsField] = full;
                withKeywords++;
            }
        }

        // --- Field order ---
        // The knowledge base writes a record as text in key order, so position is part of a field's weight.
        foreach (var t in tables)
        {
            var fields = t.ToList();
            t.Clear();
            foreach (var key in HeadFields)
                foreach (var field in fields.Where(f => f.Key == key))
                    t[key] = field.Value;
            foreach (var (key, value) in fields)
                if (!HeadFields.Contains(key))
                    t[key] = value;
        }

        // --- Verify ---
        var titles = tables.Select(t => Str(t, "disambiguated") is { } suffix
            ? $"{Str(t, "description")} {suffix}".Trim()
            : Str(t, "description")!).ToList();
        var collisions = titles.Count - titles.Distinct(StringComparer.Ordinal).Count();
        if (collisions > 0)
            throw new InvalidOperationException($"Still {collisions} colliding titles.");

        return new CatalogueBuild(tableArray, new CatalogueStats(
            tables.Count, unique, frequencyAdded, disambiguated, byDimensions, byValues, byPeriod, byTableCode,
            vintages, parallelSlices, trueDuplicates, withValues, withKeywords));
    }

    /// <summary>The period, e.g. "2007K1–2026K1, kvartalsvis"; without the frequency word when the title
    /// already has it, so a title doesn't end "(årlig) (2007–2025, årlig)".</summary>
    internal static string FormatPeriod(
        string? start, string? end, string? timescale, CatalogueWords words, bool skipFrequency = false)
    {
        start = string.IsNullOrEmpty(start) ? "?" : start;
        end = string.IsNullOrEmpty(end) ? "?" : end;
        var label = words.Frequencies.GetValueOrDefault(timescale ?? string.Empty)
            ?? (string.IsNullOrEmpty(timescale) ? "?" : timescale);
        var span = start == end ? start : $"{start}–{end}";
        return skipFrequency ? span : $"{span}, {label}";
    }

    /// <summary>A value without its classification code, and SHOUTED values in sentence case.</summary>
    internal static string NormaliseValue(string value)
    {
        value = CodePrefix().Replace(value.Trim(), string.Empty);
        value = Whitespace().Replace(value, " ");
        return IsUpper(value) && value.Length > 3 ? Capitalize(value) : value;
    }

    /// <summary>Normalised, de-duplicated, aggregate-free values in a stable order.</summary>
    internal static List<string> CleanSorted(IEnumerable<string> values, CatalogueWords words)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in values.Order(StringComparer.Ordinal))
        {
            var value = NormaliseValue(raw);
            if (IsInformative(value, words) && seen.Add(Lower(value)))
                result.Add(value);
        }
        return result;
    }

    /// <summary>
    /// <paramref name="limit"/> values spread across the list, not its head: the first three countries
    /// are "Afghanistan, Albanien, Algeriet" every time.
    /// </summary>
    internal static List<string> PickSpread(List<string> values, int limit)
    {
        if (values.Count <= limit)
            return values;
        if (limit == 1)
            return [values[0]];
        var step = (double)(values.Count - 1) / (limit - 1);
        // Half to even, as Python's round().
        return Enumerable.Range(0, limit).Select(i => values[(int)Math.Round(i * step)]).ToList();
    }

    /// <summary>
    /// A few values to characterise a dimension in a title suffix, preferring ones outside
    /// <paramref name="exclude"/> (what the siblings have): the alphabetical head would give colliding
    /// tables the same summary.
    /// </summary>
    internal static string SummariseValues(
        IEnumerable<string> values, CatalogueWords words, int limit = 3, IReadOnlyCollection<string>? exclude = null)
    {
        var vals = CleanSorted(values, words);
        if (vals.Count == 0)
            return string.Empty;
        var pool = vals;
        if (exclude is { Count: > 0 })
        {
            var shared = new HashSet<string>(exclude.Select(Lower), StringComparer.Ordinal);
            if (vals.Where(v => !shared.Contains(Lower(v))).ToList() is { Count: > 0 } distinctive)
                pool = distinctive;
        }
        return string.Join(", ", PickSpread(pool, limit)) + (pool.Count > limit ? words.AndOthers : string.Empty);
    }

    private static bool IsInformative(string value, CatalogueWords words) =>
        value.Length > 0 && !words.Totals.Contains(Lower(value.Trim()));

    private static string Lower(string s) => s.ToLowerInvariant();

    /// <summary>Python's <c>str.isupper</c>: at least one cased character, and none of them lower or title case.</summary>
    private static bool IsUpper(string s)
    {
        var cased = false;
        foreach (var c in s)
        {
            switch (CharUnicodeInfo.GetUnicodeCategory(c))
            {
                case UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter:
                    return false;
                case UnicodeCategory.UppercaseLetter:
                    cased = true;
                    break;
            }
        }
        return cased;
    }

    /// <summary>Python's <c>str.capitalize</c>.</summary>
    private static string Capitalize(string s) => char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();

    /// <summary>All the source's fields but the ones the build adds: equal for true duplicates only.</summary>
    private static string Fingerprint(JsonObject t) =>
        string.Join('\u0001', t.Where(f => !AddedFields.Contains(f.Key))
            .OrderBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => $"{f.Key}\u0000{f.Value?.ToJsonString() ?? "null"}"));

    /// <summary>Later end first; on equal ends, the earlier start (character by character in reverse,
    /// a shorter prefix still first, as the Python script compared them).</summary>
    private static int CompareRecency(JsonObject a, JsonObject b)
    {
        var byEnd = string.CompareOrdinal(Str(a, "sluttidspunkt") ?? "", Str(b, "sluttidspunkt") ?? "");
        if (byEnd != 0)
            return byEnd;
        var (x, y) = (Str(a, "starttidspunkt") ?? "", Str(b, "starttidspunkt") ?? "");
        for (var i = 0; i < Math.Min(x.Length, y.Length); i++)
            if (x[i] != y[i])
                return y[i].CompareTo(x[i]);
        return x.Length.CompareTo(y.Length);
    }

    private static int CompareKey((int Distinct, int Size, string Var) a, (int Distinct, int Size, string Var) b) =>
        a.Distinct != b.Distinct ? a.Distinct.CompareTo(b.Distinct)
        : a.Size != b.Size ? a.Size.CompareTo(b.Size)
        : string.CompareOrdinal(a.Var, b.Var);

    private static int CountDistinct(IEnumerable<HashSet<string>> sets)
    {
        var distinct = new List<HashSet<string>>();
        foreach (var set in sets)
            if (!distinct.Any(d => d.SetEquals(set)))
                distinct.Add(set);
        return distinct.Count;
    }

    private static HashSet<string> Intersect(IEnumerable<HashSet<string>> sets)
    {
        HashSet<string>? result = null;
        foreach (var set in sets)
        {
            if (result is null)
                result = new HashSet<string>(set, StringComparer.Ordinal);
            else
                result.IntersectWith(set);
        }
        return result ?? new HashSet<string>(StringComparer.Ordinal);
    }

    /// <summary>The deepest subject level the table has: not every site has three.</summary>
    private static string Family(JsonObject t) => Str(t, "level3") ?? Str(t, "level2") ?? Str(t, "level1") ?? string.Empty;

    private static string? Str(JsonObject t, string key) =>
        t[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
}
