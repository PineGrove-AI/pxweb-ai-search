using PxWebAiSearch.Api.Application.Search;
using PxWebAiSearch.Api.Infrastructure.KnowledgeBase;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class TableCodesTests
{
    private static KbPassage Passage(string content, double score) => new(Guid.NewGuid(), "tables.json", content, score);

    [TestMethod]
    public void Codes_come_best_first_and_once_each()
    {
        var hits = TableCodes.Extract(
        [
            Passage("maintable: FOLK1A\ndescription: Befolkningen\nmaintable: BY3", 0.9),
            Passage("maintable: BY3\nmaintable: AKU110K", 0.5),
        ]);

        CollectionAssert.AreEqual(new[] { "FOLK1A", "BY3", "AKU110K" }, hits.ConvertAll(h => h.Code));
        Assert.AreEqual(0.9, hits[1].Score);
        Assert.AreEqual(0.5, hits[2].Score);
    }

    [TestMethod]
    public void A_code_is_the_whole_line()
    {
        var hits = TableCodes.Extract([Passage("maintable: V02.01\r\ncanonical_table: X1\nmaintable: TAB-5 ", 1)]);

        CollectionAssert.AreEqual(new[] { "V02.01", "TAB-5" }, hits.ConvertAll(h => h.Code));
    }

    [TestMethod]
    public void A_passage_without_a_table_record_gives_nothing()
    {
        Assert.IsEmpty(TableCodes.Extract([Passage("description: no record here", 1)]));
    }
}
