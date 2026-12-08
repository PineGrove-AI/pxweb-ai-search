using System.Text.RegularExpressions;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;

namespace PxWebAiSearch.Api.Application.Search;

/// <summary>One table found by a search: its code (PxWeb's table id) and the passage it was found in.</summary>
/// <param name="FirstYear">The year of its first period, if its record in the passage has one.</param>
/// <param name="LastYear">The year of its last period.</param>
public sealed record TableHit(string Code, double Score, string Passage, int? FirstYear = null, int? LastYear = null);

/// <summary>
/// Table codes from knowledge base passages. The table catalogue is one JSON file of records, one per
/// table, each with a <c>maintable: CODE</c> line; a passage can hold several. Read the way the
/// evaluation that tuned the search read them, so ranking matches what it measured.
/// </summary>
public static partial class TableCodes
{
    // The whole line: ids can have dots and more (V02.01).
    [GeneratedRegex(@"^maintable: (.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex MainTable();

    [GeneratedRegex(@"^starttidspunkt: (.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex FirstPeriod();

    [GeneratedRegex(@"^sluttidspunkt: (.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex LastPeriod();

    /// <summary>Each table code once, best first: passages in order, then records within a passage in order.</summary>
    public static List<TableHit> Extract(IEnumerable<KbPassage> passages)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var hits = new List<TableHit>();
        foreach (var passage in passages)
        {
            var records = MainTable().Matches(passage.Content);
            for (var i = 0; i < records.Count; i++)
            {
                var code = records[i].Groups[1].Value;
                if (!seen.Add(code))
                    continue;
                // Up to the next table's record: its period isn't this one's.
                var end = i + 1 < records.Count ? records[i + 1].Index : passage.Content.Length;
                var record = passage.Content[records[i].Index..end];
                hits.Add(new TableHit(code, passage.Score, passage.Content,
                    TablePeriods.YearOf(Value(FirstPeriod(), record), last: false),
                    TablePeriods.YearOf(Value(LastPeriod(), record), last: true)));
            }
        }
        return hits;
    }

    private static string? Value(Regex line, string record) =>
        line.Match(record) is { Success: true } m ? m.Groups[1].Value : null;
}
