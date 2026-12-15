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
    [DataRow("1901", "2026", "1901-01-01", "2026-12-31")]
    [DataRow("2008M01", "2026M07", "2008-01-01", "2026-12-31")]
    [DataRow("2019:2020", "2023:2024", "2019-01-01", "2024-12-31")]
    [DataRow(null, "2023K3", null, "2023-12-31")]
    [DataRow("Uge 1", "", null, null)]
    public void A_tables_span_is_whole_years_as_dates(string? first, string? last, string? start, string? end)
    {
        Assert.AreEqual((start, end), TablePeriods.SpanOf(first, last));
    }

    [TestMethod]
    public void Covering_years_is_starting_by_the_first_and_ending_no_earlier_than_the_last()
    {
        CollectionAssert.AreEqual(new KbSearchFilter[]
        {
            new("period_start", Max: "1950-12-31"),
            new("period_end", Min: "2025-01-01"),
        }, TablePeriods.Covering([2025, 1950]));
    }

    [TestMethod]
    public void The_covering_tables_go_first_in_the_searchs_order_then_those_only_the_filter_found()
    {
        List<TableHit> hits = [Hit("NEW"), Hit("MID"), Hit("OLD"), Hit("UNKNOWN"), Hit("FAR")];

        // The filtered search ranks BEYOND, only loosely about the question, above OLD: OLD is a closer match.
        CollectionAssert.AreEqual(new[] { "MID", "OLD", "BEYOND", "NEW", "UNKNOWN", "FAR" },
            TablePeriods.CoveringFirst([Hit("BEYOND"), Hit("OLD"), Hit("MID")], hits).Select(h => h.Code).ToArray());
        // None covers the years (a typo, the future): nothing moves.
        Assert.AreSame(hits, TablePeriods.CoveringFirst([], hits));
    }

    private static TableHit Hit(string code) => new(code, 1, $"maintable: {code}");
}
