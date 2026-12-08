using System.Text.Json;
using System.Text.Json.Nodes;
using PxWebAiSearch.Api.Application.Search;
using PxWebAiSearch.Api.Endpoints.PxWeb;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class TableSearchEndpointTests
{
    private static readonly SearchResult Result = new(
        new SearchIntent("Befolkningen efter byområde, køn og tid", ["Sengeløse"]),
        [new TableHit("BY3", 0.91, "maintable: BY3"), new TableHit("FOLK1A", 0.80, "maintable: FOLK1A")]);

    [TestMethod]
    public void The_answer_has_the_tables_ids_in_the_searchs_order_and_the_intent_as_the_note()
    {
        var response = TableSearchResponse.From(Result);

        CollectionAssert.AreEqual(new[] { "BY3", "FOLK1A" }, response.Tables.Select(t => t.Id).ToList());
        CollectionAssert.AreEqual(new double?[] { 0.91, 0.80 }, response.Tables.Select(t => t.Score).ToList());
        Assert.AreEqual("Befolkningen efter byområde, køn og tid", response.Note);
    }

    [TestMethod]
    public void The_answer_is_PxWebApis_table_search_contract_in_JSON()
    {
        // The web defaults are what the API answers with: camelCase, as the contract has it.
        var json = JsonSerializer.Serialize(TableSearchResponse.From(Result), JsonSerializerOptions.Web);

        Assert.IsTrue(JsonNode.DeepEquals(
            JsonNode.Parse("""{"tables":[{"id":"BY3","score":0.91},{"id":"FOLK1A","score":0.8}],"note":"Befolkningen efter byområde, køn og tid"}"""),
            JsonNode.Parse(json)), json);
    }
}
