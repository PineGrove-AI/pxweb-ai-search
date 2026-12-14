using System.Globalization;
using System.Text.RegularExpressions;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;

namespace PxWebAiSearch.Api.Application.Search;

/// <summary>
/// Tables' periods and the years a question names: each catalogue record carries its table's span as two dates
/// (<see cref="StartField"/>, <see cref="EndField"/>), and the search asks the knowledge base for the tables whose
/// span covers the years (<see cref="Covering"/>), to put them first (<see cref="CoveringFirst"/>).
/// </summary>
/// <remarks>
/// The search matches meaning and words, not periods: "Befolkningen pr. 1. januar 1950" ranked tables that
/// start in 2010 above BEFOLK2, the only one back to 1901. The years are the intent agent's reading of the
/// question (<see cref="SearchIntent.Years"/>), so no language's words are needed to tell the year asked about
/// from a birth year, a price base or a postcode. Only a year that is in the question counts (<see cref="Appears"/>):
/// one the model made up moves nothing. The filter runs in the knowledge base over the whole catalogue, so a table
/// that covers the years is found even when the search alone would rank it below the tables it returns.
/// </remarks>
public static partial class TablePeriods
{
    /// <summary>The catalogue record fields with the first day of a table's first year and the last day of its last.</summary>
    public const string StartField = "period_start";
    public const string EndField = "period_end";

    // ASCII digits only: \d also matches other scripts' digits ("２０２５"), which int.Parse refuses.
    // Only where a number starts: the last four digits of a day like 20241231 aren't a year.
    [GeneratedRegex("(?<![0-9])[0-9]{4}")]
    private static partial Regex FourDigits();

    /// <summary>A number that could be a year: 1800 to 2099, on its own.</summary>
    [GeneratedRegex("(?<![0-9])(1[89][0-9]{2}|20[0-9]{2})(?![0-9])")]
    private static partial Regex CandidateYear();

    internal static int? YearOf(string? period, bool last)
    {
        var years = FourDigits().Matches(period ?? string.Empty);
        return years.Count == 0 ? null : int.Parse((last ? years[^1] : years[0]).Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A table's span as ISO dates, from its first and last period in PxWeb's codes ("2008M01", "2023K3", "2019:2020"):
    /// whole years, as questions are read by year. Null where a period has no year.
    /// </summary>
    public static (string? Start, string? End) SpanOf(string? first, string? last) =>
        (YearOf(first, last: false) is { } from ? $"{from:D4}-01-01" : null,
         YearOf(last, last: true) is { } to ? $"{to:D4}-12-31" : null);

    /// <summary>Whether <paramref name="year"/> is written in <paramref name="question"/> as a number of its own:
    /// "1950" in "1. januar 1950" or "1950'erne", not in "21950" or "19500".</summary>
    public static bool Appears(string question, int year) =>
        CandidateYear().Matches(question).Any(m => m.Value == year.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// The knowledge base filters for tables whose span covers every one of <paramref name="years"/>: it starts by
    /// the end of the first and ends no earlier than the start of the last. A table without a known span doesn't
    /// pass, so it is neither put first nor left out (<see cref="CoveringFirst"/>).
    /// </summary>
    public static List<KbSearchFilter> Covering(IReadOnlyCollection<int> years) =>
    [
        new(StartField, Max: $"{years.Min():D4}-12-31"),
        new(EndField, Min: $"{years.Max():D4}-01-01"),
    ];

    /// <summary>
    /// <paramref name="hits"/> with the tables that cover the years first: those the search found, in its order, then
    /// those only the filtered search (<paramref name="covering"/>) found, then the rest in the search's order. The
    /// search's order comes first because it ranks every table: the filtered one ranks only the covering ones, so a
    /// table that is only loosely about the question but goes back far enough would come before a closer match.
    /// With no covering table (a year no table reaches: a typo, the future) nothing moves.
    /// </summary>
    public static List<TableHit> CoveringFirst(List<TableHit> covering, List<TableHit> hits)
    {
        if (covering.Count == 0)
            return hits;
        var covers = covering.Select(h => h.Code).ToHashSet(StringComparer.Ordinal);
        var found = hits.Select(h => h.Code).ToHashSet(StringComparer.Ordinal);
        return [.. hits.Where(h => covers.Contains(h.Code)), .. covering.Where(h => !found.Contains(h.Code)),
            .. hits.Where(h => !covers.Contains(h.Code))];
    }
}
