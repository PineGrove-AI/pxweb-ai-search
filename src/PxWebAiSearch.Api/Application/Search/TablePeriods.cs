using System.Globalization;
using System.Text.RegularExpressions;

namespace PxWebAiSearch.Api.Application.Search;

/// <summary>
/// The years a question names, and the reordering that uses them: the tables that can't cover them give way to
/// those that can. Each table's period comes with its catalogue record (<see cref="TableCodes"/>), so it is
/// always the searched catalogue's, in any language and after a database swap.
/// </summary>
/// <remarks>
/// The search matches meaning and words, not periods: "Befolkningen pr. 1. januar 1950" ranked tables that
/// start in 2010 above BEFOLK2, the only one back to 1901. The years are the intent agent's reading of the
/// question (<see cref="SearchIntent.Years"/>), so no language's words are needed to tell the year asked about
/// from a birth year, a price base or a postcode. Only a year that is in the question counts (<see cref="Appears"/>):
/// one the model made up moves nothing.
/// </remarks>
public static partial class TablePeriods
{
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

    /// <summary>Whether <paramref name="year"/> is written in <paramref name="question"/> as a number of its own:
    /// "1950" in "1. januar 1950" or "1950'erne", not in "21950" or "19500".</summary>
    public static bool Appears(string question, int year) =>
        CandidateYear().Matches(question).Any(m => m.Value == year.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// <paramref name="hits"/> with the tables that can't cover every year in <paramref name="years"/> moved
    /// after the ones that can, each group in the search's order. A table without a known period counts as
    /// covering. Only when some hit covers them: a year no table reaches (a typo, the future) moves nothing.
    /// </summary>
    public static List<TableHit> DemoteOutside(List<TableHit> hits, IReadOnlyCollection<int> years)
    {
        if (years.Count == 0)
            return hits;
        static bool Known(TableHit h) => h.FirstYear is not null && h.LastYear is not null;
        bool Covers(TableHit h) => !Known(h) || years.All(y => h.FirstYear <= y && y <= h.LastYear);
        // Only when a table with a known period reaches the years: otherwise the unknowns would jump ahead for nothing.
        if (!hits.Any(h => Known(h) && Covers(h)))
            return hits;
        var covering = hits.Where(Covers).ToList();
        if (covering.Count == hits.Count)
            return hits;
        return [.. covering, .. hits.Where(h => !Covers(h))];
    }
}
