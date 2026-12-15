using System.Text.Json.Nodes;
using PxWebAiSearch.Api.Application.Catalogue;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class CatalogueBuilderTests
{
    [TestMethod]
    public void A_table_whose_title_lacks_its_frequency_gets_it()
    {
        var build = CatalogueBuilder.Build(
            [Table("A1", "Ledige efter område og tid", "måned"), Table("A2", "Ledige efter område og tid", "år")],
            [], CatalogueWords.Danish);

        Assert.AreEqual("Ledige efter område og tid (månedlig)", build.Tables[0]!["description"]!.GetValue<string>());
        Assert.AreEqual("Ledige efter område og tid (årlig)", build.Tables[1]!["description"]!.GetValue<string>());
        Assert.IsNull(build.Tables[0]!["disambiguated"]);
        Assert.AreEqual(2, build.Stats.Unique);
    }

    [TestMethod]
    public void Twins_are_told_apart_by_the_values_only_one_of_them_has()
    {
        var build = CatalogueBuilder.Build(
            [Table("B1", "Ledige efter a-kasse og tid", "år", end: "2020"), Table("B2", "Ledige efter a-kasse og tid", "år")],
            [Value("B1", "AKASSE", "a-kasse", "Frie"), Value("B1", "AKASSE", "a-kasse", "Krifa"),
             Value("B2", "AKASSE", "a-kasse", "Frie"), Value("B2", "AKASSE", "a-kasse", "Lederne")], CatalogueWords.Danish);

        Assert.AreEqual("(2007–2020, a-kasse: Krifa)", build.Tables[0]!["disambiguated"]!.GetValue<string>());
        Assert.AreEqual("(2007–2025, a-kasse: Lederne)", build.Tables[1]!["disambiguated"]!.GetValue<string>());
        // The most recent is canonical, and its twin points to it.
        Assert.IsTrue(build.Tables[1]!["canonical"]!.GetValue<bool>());
        Assert.AreEqual("B2", build.Tables[0]!["canonical_table"]!.GetValue<string>());
        Assert.AreEqual("vintage", build.Tables[0]!["family_type"]!.GetValue<string>());
    }

    [TestMethod]
    public void Records_lead_with_their_title_and_carry_values_and_keywords()
    {
        var build = CatalogueBuilder.Build(
            [Table("C1", "Biler efter drivmiddel og tid", "år", views: null)],
            [Value("C1", "DRIV", "drivmiddel", "I alt"), Value("C1", "DRIV", "drivmiddel", "20 DIESEL"),
             Value("C1", "DRIV", "drivmiddel", "10 BENZIN")], CatalogueWords.Danish);
        var record = build.Tables[0]!.AsObject();

        CollectionAssert.AreEqual(new[] { "maintable", "level3", "description" }, record.Select(f => f.Key).Take(3).ToList());
        Assert.AreEqual("drivmiddel: Benzin, Diesel", record["values"]!.GetValue<string>());
        Assert.AreEqual("drivmiddel: Benzin, Diesel", record[CatalogueBuilder.KeywordsField]!.GetValue<string>());
        Assert.AreEqual(0, record["visninger"]!.GetValue<int>());
    }

    [TestMethod]
    public void Written_descriptions_follow_the_title()
    {
        var table = Table("D1", "Befolkning efter område og tid", "år");
        table["semantic_description"] = "Hvor mange der bor i hver kommune.";
        table["pxweb_description"] = "Folketal 1. januar";

        var record = CatalogueBuilder.Build([table], [], CatalogueWords.Danish).Tables[0]!.AsObject();

        CollectionAssert.AreEqual(
            new[] { "maintable", "level3", "description", "pxweb_description", "semantic_description" },
            record.Select(f => f.Key).Take(5).ToList());
    }

    [TestMethod]
    public void A_language_without_words_of_its_own_gets_none_of_the_others()
    {
        var build = CatalogueBuilder.Build(
            [Table("V1", "Dân số theo giới tính", null), Table("V2", "Dân số theo giới tính", null)],
            [Value("V1", "giới tính", "giới tính", "Nam"), Value("V1", "tỉnh", "tỉnh", "Hà Nội"),
             Value("V2", "giới tính", "giới tính", "Nam"), Value("V2", "tuổi", "tuổi", "0-4")], CatalogueWords.For("vi"));

        Assert.AreEqual("(2007–2025, tỉnh)", build.Tables[0]!["disambiguated"]!.GetValue<string>());
        Assert.AreEqual("(2007–2025, tuổi)", build.Tables[1]!["disambiguated"]!.GetValue<string>());
        Assert.AreEqual("Dân số theo giới tính", build.Tables[0]!["description"]!.GetValue<string>());
    }

    [TestMethod]
    [DataRow("da", "efter ")]
    [DataRow("da-DK", "efter ")]
    [DataRow("EN", "by ")]
    [DataRow("vi", "")]
    public void Words_are_found_by_language(string language, string by) =>
        Assert.AreEqual(by, CatalogueWords.For(language).By);

    [TestMethod]
    [DataRow("01 FØDEVARER OG DRIKKEVARER", "Fødevarer og drikkevarer")]
    [DataRow("657-00657 Herning Kommune", "Herning Kommune")]
    [DataRow("H302050  Fødevareuddannelser   i øvrigt", "Fødevareuddannelser i øvrigt")]
    [DataRow("2020-priser, kædede værdier", "2020-priser, kædede værdier")]
    [DataRow("EU", "EU")]
    public void Values_lose_their_classification_codes(string raw, string expected) =>
        Assert.AreEqual(expected, CatalogueBuilder.NormaliseValue(raw));

    [TestMethod]
    public void Long_dimensions_are_sampled_across_their_range()
    {
        var values = Enumerable.Range(0, 10).Select(i => i.ToString()).ToList();

        // Steps of 4.5 round half to even, as Python's round(): 0, 4.5 -> 4, 9.
        CollectionAssert.AreEqual(new[] { "0", "4", "9" }, CatalogueBuilder.PickSpread(values, 3));
    }

    private static JsonObject Table(string code, string description, string? timescale, string end = "2025", int? views = 1) => new()
    {
        ["maintable"] = code,
        ["level3"] = "Arbejdsløshed",
        ["description"] = description,
        ["visninger"] = views,
        ["starttidspunkt"] = "2007",
        ["sluttidspunkt"] = end,
        ["timescale"] = timescale,
    };

    private static TableValue Value(string table, string variable, string label, string value) => new(table, variable, label, value);
}
