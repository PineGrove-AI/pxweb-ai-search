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
/// start in 2010 above BEFOLK2, the only one back to 1901. In the eval this lifted pass@3 by about 4 points
/// (89% to 93%). A breakdown-based rerank was also tried here and was at best neutral, so it was removed.
/// Years are found by the words around them, in Danish and English. Without such words nothing moves.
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

    /// <summary>The word just before a number, and what follows it.</summary>
    [GeneratedRegex(@"(\p{L}+\.?)[\s,]*$")]
    private static partial Regex WordBefore();

    [GeneratedRegex(@"^\s*([\p{L}0-9²]+|%)")]
    private static partial Regex WordAfter();

    private const string Hyphens = "-‐‑‒–—";

    [GeneratedRegex(@"\b(født|fødte|opført|opførte|bygget|byggede)\s+((i|før|efter|fra|siden|omkring)\s+)?((perioden|året|år|ca\.)\s+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex DescribesWhatIsCounted();

    /// <summary>Words that put a year right after them: "i 2022", "siden 1930", "maj 2026", "pr. 1. januar 1950".</summary>
    private static readonly HashSet<string> YearWords = new(StringComparer.Ordinal)
    {
        "i", "pr", "pr.", "per", "siden", "fra", "til", "før", "efter", "inden", "frem", "mellem", "omkring", "ca.",
        "år", "året", "årene", "årstal", "periode", "perioden", "kvartal", "kvartalet", "måned", "måneden",
        "primo", "medio", "ultimo", "januar", "februar", "marts", "april", "maj", "juni", "juli", "august",
        "september", "oktober", "november", "december", "jan.", "feb.", "mar.", "apr.", "jun.", "jul.", "aug.",
        "sep.", "sept.", "okt.", "nov.", "dec.", "in", "since", "from", "until", "year",
    };

    /// <summary>Words that join a second year to a first: "1950 og 2025", "2010 til 2020".</summary>
    private static readonly HashSet<string> JoinWords = new(StringComparer.Ordinal) { "og", "eller", "samt", "til", "and", "or", "to" };

    /// <summary>What follows a number that is an amount, a size or a price base, not a period: "2000 kr.",
    /// "1900 m2", "2020-priser".</summary>
    private static readonly HashSet<string> NotPeriodAfter = new(StringComparer.Ordinal)
    {
        "kr", "kroner", "mio", "mia", "m2", "m²", "km", "ton", "tons", "personer", "stk", "procent", "%", "timer", "kwh",
        "dkk", "euro", "priser", "pris", "niveau",
    };

    internal static int? YearOf(string? period, bool last)
    {
        var years = FourDigits().Matches(period ?? string.Empty);
        return years.Count == 0 ? null : int.Parse((last ? years[^1] : years[0]).Value, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The years a question names as a period, in order, each once. A number from 1800 to 2099 counts only in a
    /// year's context: after a year word ("i", "siden", "pr. 1. januar", a month), after another year it is joined
    /// to ("1950 og 2025", "1900-1919"), or before a quarter or month code ("2023K3", "2023 Q3"). Not a postcode
    /// and place ("2000 Frederiksberg"), an amount or size ("2000 kr.", "1900 m2"), a price base ("2020-priser")
    /// or a year that describes what is counted ("født i 1950", "opført i 1900-1919": people or buildings now).
    /// </summary>
    public static List<int> YearsIn(string question)
    {
        var years = new List<int>();
        int? lastEnd = null;
        foreach (Match m in CandidateYear().Matches(question))
        {
            var before = question[..m.Index];
            var after = question[(m.Index + m.Length)..];
            if (IsPeriodYear(before, after, joined: lastEnd is { } end && IsJoined(question[end..m.Index])))
            {
                var year = int.Parse(m.Value, CultureInfo.InvariantCulture);
                if (!years.Contains(year))
                    years.Add(year);
                lastEnd = m.Index + m.Length;
            }
        }
        return years;
    }

    /// <summary>Between two years only a joining word or a hyphen: "1950 og 2025", "1900‑1919", "2010 til 2020".</summary>
    private static bool IsJoined(string between)
    {
        var t = between.Trim();
        return t.Length == 0 || (t.Length == 1 && Hyphens.Contains(t[0])) || JoinWords.Contains(t.ToLowerInvariant());
    }

    private static bool IsPeriodYear(string before, string after, bool joined)
    {
        // A year that describes the people or things counted, not the table's period: "født i 1950",
        // "opført i perioden 1900-1919", "bygget før 1960".
        if (DescribesWhatIsCounted().IsMatch(before))
            return false;
        // A price base or a range's start: "2020-priser" is not a period, "2010-2020" is one.
        if (after.Length > 0 && Hyphens.Contains(after[0]))
        {
            var rest = after[1..];
            if (WordAfter().Match(rest) is { Success: true } w && NotPeriodAfter.Contains(w.Groups[1].Value.ToLowerInvariant()))
                return false;
            if (CandidateYear().Match(rest) is { Success: true, Index: 0 })
                return true;
        }
        if (WordAfter().Match(after) is { Success: true } next)
        {
            var word = next.Groups[1].Value;
            if (NotPeriodAfter.Contains(word.ToLowerInvariant().TrimEnd('.')))
                return false;
            // A capitalised word right after the number is a place: "2000 Frederiksberg", "1850 Frederiksberg C".
            if (char.IsUpper(word[0]) && !YearWords.Contains(word.ToLowerInvariant()) && !IsPeriodCode(word))
                return false;
            if (IsPeriodCode(word))
                return true;
        }
        if (joined)
            return true;
        if (WordBefore().Match(before) is not { Success: true } prev)
            return false;
        var w0 = prev.Groups[1].Value.ToLowerInvariant();
        return YearWords.Contains(w0) || YearWords.Contains(w0.TrimEnd('.'));
    }

    /// <summary>A quarter, half-year or month code after a year: "K3", "Q3", "H1", "M05".</summary>
    private static bool IsPeriodCode(string word) =>
        word.Length is >= 2 and <= 3 && "KQHM".Contains(char.ToUpperInvariant(word[0])) && word[1..].All(char.IsAsciiDigit);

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
