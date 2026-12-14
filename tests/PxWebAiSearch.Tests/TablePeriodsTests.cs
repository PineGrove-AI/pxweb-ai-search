using PxWebAiSearch.Api.Application.Search;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class TablePeriodsTests
{
    [TestMethod]
    [DataRow("Hvor mange mænd pr. 1. januar 1950?", 1950, true)]
    [DataRow("Befolkningen i 1950'erne", 1950, true)]
    [DataRow("Population in the 1950s", 1950, true)]
    [DataRow("Ledige 2023K3", 2023, true)]
    [DataRow("Befolkningen 2010-2020", 2020, true)]
    [DataRow("Dieselbiler i 12026", 2026, false)]
    [DataRow("Dieselbiler i 20260", 2026, false)]
    [DataRow("Antal biler i 20２５", 2025, false)]
    [DataRow("Befolkningen sidste år", 2025, false)]
    public void A_year_counts_only_when_the_question_writes_it(string question, int year, bool appears)
    {
        Assert.AreEqual(appears, TablePeriods.Appears(question, year));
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
