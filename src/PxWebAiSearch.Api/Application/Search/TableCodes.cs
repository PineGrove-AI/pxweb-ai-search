using System.Text.RegularExpressions;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;

namespace PxWebAiSearch.Api.Application.Search;

/// <summary>One table found by a search: its code (PxWeb's table id) and the passage it was found in.</summary>
public sealed record TableHit(string Code, double Score, string Passage);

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

    /// <summary>Each table code once, best first: passages in order, then records within a passage in order.</summary>
    public static List<TableHit> Extract(IEnumerable<KbPassage> passages)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var hits = new List<TableHit>();
        foreach (var passage in passages)
            foreach (Match record in MainTable().Matches(passage.Content))
                if (seen.Add(record.Groups[1].Value))
                    hits.Add(new TableHit(record.Groups[1].Value, passage.Score, passage.Content));
        return hits;
    }
}
