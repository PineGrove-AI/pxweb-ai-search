namespace PxWebAiSearch.Api.Application.Catalogue;

/// <summary>
/// The words <see cref="CatalogueBuilder"/> needs in a catalogue's language. A language without its own
/// is built with <see cref="Neutral"/>: everything else in a record is PxWebApi's own text.
/// </summary>
/// <param name="Totals">Values that only name an aggregate, in lower case: in nearly every table, so they find nothing.</param>
/// <param name="TimeScales">PxWebApi's time units as <c>timescale</c>; units not listed leave it out.</param>
/// <param name="Frequencies">What a title says for a <c>timescale</c>.</param>
/// <param name="By">Before the dimensions that tell two titles apart.</param>
/// <param name="AndOthers">After a list that was cut short.</param>
public sealed record CatalogueWords(
    IReadOnlySet<string> Totals,
    IReadOnlyDictionary<string, string> TimeScales,
    IReadOnlyDictionary<string, string> Frequencies,
    string By,
    string AndOthers)
{
    public static readonly CatalogueWords Danish = new(
        new HashSet<string>(StringComparer.Ordinal)
        {
            "i alt", "total", "hele landet", "alle", "begge køn", "uoplyst",
            "ikke oplyst", "andet", "øvrige", "hele riget",
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Annual"] = "år", ["Quarterly"] = "kvartal", ["Monthly"] = "måned", ["Weekly"] = "uge",
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["år"] = "årlig", ["måned"] = "månedlig", ["kvartal"] = "kvartalsvis",
        },
        "efter ", " m.fl.");

    public static readonly CatalogueWords English = new(
        new HashSet<string>(StringComparer.Ordinal)
        {
            "total", "all", "both sexes", "whole country", "unknown", "not stated", "other", "others",
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Annual"] = "year", ["Quarterly"] = "quarter", ["Monthly"] = "month", ["Weekly"] = "week",
        },
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["year"] = "annual", ["quarter"] = "quarterly", ["month"] = "monthly",
        },
        "by ", " etc.");

    public static readonly CatalogueWords Neutral = new(
        new HashSet<string>(), new Dictionary<string, string>(), new Dictionary<string, string>(), string.Empty, " …");

    /// <summary>By language code; a regional one (<c>en-GB</c>) has its language's words.</summary>
    public static CatalogueWords For(string language) => language.Split('-', '_')[0].ToLowerInvariant() switch
    {
        "da" => Danish,
        "en" => English,
        _ => Neutral,
    };
}
