using PxWebAiSearch.Api.Application.Search;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class TablePeriodsTests
{
    [TestMethod]
    public void A_question_names_years_on_their_own()
    {
        CollectionAssert.AreEqual(new[] { 1950, 2025 }, TablePeriods.YearsIn("Hvor mange mænd pr. 1. januar 1950 og 2025?"));
        CollectionAssert.AreEqual(new[] { 2026 }, TablePeriods.YearsIn("dieselbiler i maj 2026, ikke 12026 eller 1000 kr."));
        Assert.IsEmpty(TablePeriods.YearsIn("Hvor mange 17-årige bor i 8000 Aarhus C?"));
    }

    [TestMethod]
    [DataRow("Hvor mange bor i 2000 Frederiksberg?", DisplayName = "a postcode and place")]
    [DataRow("Boliger i 1850 Frederiksberg C", DisplayName = "a postcode and place, with a district letter")]
    [DataRow("Huse over 2000 m2 i Aarhus", DisplayName = "a size")]
    [DataRow("Biler under 1900 kr. om måneden", DisplayName = "an amount")]
    [DataRow("Hvor mange født i 1950 bor i Odense?", DisplayName = "a birth year")]
    [DataRow("Boliger opført i perioden 1900‑1919", DisplayName = "when what is counted was built")]
    [DataRow("Antal biler i 20２５", DisplayName = "digits from another script")]
    public void A_number_that_is_not_the_period_asked_about_is_not_a_year(string question)
    {
        Assert.IsEmpty(TablePeriods.YearsIn(question));
    }

    [TestMethod]
    [DataRow("Befolkningen 2010-2020", new[] { 2010, 2020 })]
    [DataRow("Ledige fra 2010 til 2020", new[] { 2010, 2020 })]
    [DataRow("Lønindekset i 2023 Q3", new[] { 2023 })]
    [DataRow("Ledige 2023K3", new[] { 2023 })]
    [DataRow("BNP i 2020-priser i 2023", new[] { 2023 })]
    [DataRow("Inflationen siden 1930", new[] { 1930 })]
    [DataRow("Lejligheder opført i Århus i 2022", new[] { 2022 })]
    public void A_year_is_found_in_a_year_context(string question, int[] years)
    {
        CollectionAssert.AreEqual(years, TablePeriods.YearsIn(question));
    }

    [TestMethod]
    public void A_period_is_read_as_years()
    {
        Assert.AreEqual(2008, TablePeriods.YearOf("2008M01", last: false));
        Assert.AreEqual(2020, TablePeriods.YearOf("2019:2020", last: true));
        Assert.AreEqual(2019, TablePeriods.YearOf("2019:2020", last: false));
        Assert.AreEqual(2023, TablePeriods.YearOf("AUG - DEC 2023", last: true));
        Assert.AreEqual(2024, TablePeriods.YearOf("20241231", last: true));
        Assert.AreEqual(2025, TablePeriods.YearOf("202501", last: true));
        Assert.IsNull(TablePeriods.YearOf(null, last: true));
    }

    [TestMethod]
    public void Each_table_has_the_period_of_its_own_record()
    {
        // Two records in one passage, the first without a period, after the end of another table's.
        var hits = TableCodes.Extract([new KbPassage(Guid.Empty, "t.json",
            "sluttidspunkt: 1999\nmaintable: NOPERIOD\ndescription: x\n" +
            "maintable: AUF01\nstarttidspunkt: 2017M07\nsluttidspunkt: 2026M07\nvalues: 1850, 1900", 1)]);

        CollectionAssert.AreEqual(new[] { "NOPERIOD", "AUF01" }, hits.ConvertAll(h => h.Code));
        Assert.IsNull(hits[0].FirstYear);
        Assert.IsNull(hits[0].LastYear);
        Assert.AreEqual(2017, hits[1].FirstYear);
        Assert.AreEqual(2026, hits[1].LastYear);
    }

    [TestMethod]
    public void Tables_that_do_not_reach_the_year_go_after_those_that_do()
    {
        List<TableHit> hits = [Hit("NEW", 2010, 2026), Hit("MID", 1980, 2026), Hit("UNKNOWN"), Hit("OLD", 1901, 2026)];

        CollectionAssert.AreEqual(new[] { "UNKNOWN", "OLD", "NEW", "MID" },
            TablePeriods.DemoteOutside(hits, [1950, 2025]).Select(h => h.Code).ToArray());
        // No year, or one no table reaches: nothing moves.
        Assert.AreSame(hits, TablePeriods.DemoteOutside(hits, []));
        Assert.AreSame(hits, TablePeriods.DemoteOutside(hits, [1850]));
    }

    private static TableHit Hit(string code, int? first = null, int? last = null) => new(code, 1, $"maintable: {code}", first, last);
}
