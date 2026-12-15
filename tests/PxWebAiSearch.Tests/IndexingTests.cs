using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using PxWebAiSearch.Api.Application.Catalogue;
using static PxWebAiSearch.Tests.FakePxWebApi;

namespace PxWebAiSearch.Tests;

[TestClass]
public sealed class IndexingTests
{
    private static Dictionary<string, List<Table>> Data(string title = "Befolkning") => new()
    {
        ["da"] = [new("FOLK1A", title, Values: ["Aalborg", "Aarhus"]), new("BIL5", "Biler", Values: ["Benzin"])],
        ["vi"] = [new("V02.01", "Dân số", Values: ["Hà Nội"])],
    };

    private static IndexingStack Stack() => new() { PxWebApi = { Languages = Data() } };

    [TestMethod]
    public async Task Reindex_rebuilds_PxWebApi_first_then_every_language_and_empties_the_cache_last()
    {
        var stack = Stack();
        stack.PxWebApi.Next = Data("Ny befolkning");

        var run = await stack.ReindexAsync();

        Assert.AreEqual("completed", run.State, string.Join(" ", run.Problems));
        Assert.AreEqual("updated", run.Languages["da"].Outcome);
        Assert.AreEqual(1, run.Languages["vi"].Tables);
        var calls = stack.PxWebApi.Calls;
        Assert.IsLessThan(calls.IndexOf("POST admin/searchindex"), calls.IndexOf("PUT admin/database"));
        Assert.IsLessThan(calls.IndexOf("GET tables"), calls.IndexOf("POST admin/searchindex"));
        Assert.AreEqual("DELETE admin/cache", calls[^1]);
        // What the rebuild published, not what was there before.
        StringAssert.Contains(Encoding.UTF8.GetString(stack.Kb.File("table-catalogue-da-a.json").Content), "Ny befolkning");
        Assert.AreEqual("table-catalogue-vi-a.json", stack.LiveFile("vi"));
    }

    [TestMethod]
    public async Task New_tables_are_found_although_PxWebApi_has_the_old_ones_in_its_cache()
    {
        var stack = Stack();
        stack.PxWebApi.CachedIds = ["FOLK1A", "BIL5", "V02.01"];
        stack.PxWebApi.Next = Data();
        stack.PxWebApi.Next["da"].Add(new("NY1", "Ny tabel"));

        var run = await stack.ReindexAsync();

        Assert.AreEqual(3, run.Languages["da"].Tables);
        var calls = stack.PxWebApi.Calls;
        Assert.IsLessThan(calls.IndexOf("DELETE admin/cache"), calls.IndexOf("PUT admin/database"));
        Assert.IsLessThan(calls.IndexOf("POST admin/searchindex"), calls.IndexOf("DELETE admin/cache"));
    }

    [TestMethod]
    public async Task A_database_has_no_menu_to_rebuild()
    {
        var stack = Stack();
        stack.PxWebApi.IsDatabase = true;

        Assert.AreEqual("completed", (await stack.ReindexAsync()).State);
        CollectionAssert.Contains(stack.PxWebApi.Calls, "POST admin/searchindex");
    }

    [TestMethod]
    public async Task A_PX_file_that_cannot_be_read_is_reported_and_the_others_are_indexed()
    {
        var stack = Stack();
        stack.PxWebApi.MenuErrors.Add("PX file is corrupted BROKEN.px");

        var run = await stack.ReindexAsync();

        Assert.AreEqual("completed", run.State);
        CollectionAssert.AreEqual(new[] { "PX file is corrupted BROKEN.px" }, run.Problems.ToList());
    }

    [TestMethod]
    public async Task An_update_goes_to_the_file_that_is_not_searched_and_is_switched_to()
    {
        var stack = Stack();
        await stack.ReindexAsync();
        var first = stack.Kb.File("table-catalogue-da-a.json").Content;

        stack.PxWebApi.Next = Data("Nyt navn");
        var run = await stack.ReindexAsync();

        Assert.AreEqual("table-catalogue-da-b.json", stack.LiveFile("da"));
        CollectionAssert.AreEqual(first, stack.Kb.File("table-catalogue-da-a.json").Content);
        // The other language hadn't changed, so it was neither written nor switched.
        Assert.AreEqual("unchanged", run.Languages["vi"].Outcome);
        Assert.AreEqual("table-catalogue-vi-a.json", stack.LiveFile("vi"));

        stack.PxWebApi.Next = Data("Nyere navn");
        await stack.ReindexAsync();
        Assert.AreEqual("table-catalogue-da-a.json", stack.LiveFile("da"));
        Assert.HasCount(3, stack.Kb.Files);
    }

    [TestMethod]
    public async Task When_embedding_keeps_failing_the_old_index_is_still_searched_and_untouched()
    {
        var stack = Stack();
        await stack.ReindexAsync();
        var live = stack.Kb.File("table-catalogue-da-a.json");
        var content = live.Content;

        stack.PxWebApi.Next = Data("Nyt navn");
        stack.Kb.FailWrites = 3;
        var run = await stack.ReindexAsync();

        Assert.AreEqual("failed", run.State);
        Assert.AreEqual("failed", run.Languages["da"].Outcome);
        StringAssert.Contains(run.Languages["da"].Error, "Embedding failed");
        Assert.AreEqual(live.Id, stack.Live.Get("da").Catalogue.FileId);
        Assert.AreEqual("Completed", live.Status);
        CollectionAssert.AreEqual(content, live.Content);
        // The other language is still brought up to date, and the next run repairs this one.
        Assert.AreEqual("unchanged", run.Languages["vi"].Outcome);
        Assert.AreEqual("completed", (await stack.ReindexAsync()).State);
        Assert.AreEqual("table-catalogue-da-b.json", stack.LiveFile("da"));
    }

    [TestMethod]
    public async Task A_failed_embedding_is_tried_again_with_bytes_the_knowledge_base_reads_as_new()
    {
        var stack = Stack();
        stack.PxWebApi.Languages.Remove("vi");
        stack.Kb.FailWrites = 1;

        var run = await stack.ReindexAsync();

        Assert.AreEqual("completed", run.State);
        Assert.AreEqual(2, stack.Kb.Writes);
        Assert.HasCount(1, stack.Kb.Files);
        // Still the JSON it was.
        Assert.HasCount(2, JsonNode.Parse(stack.Kb.Files[0].Content)!.AsArray());
    }

    [TestMethod]
    public async Task Languages_with_the_same_tables_have_files_of_their_own()
    {
        var stack = Stack();
        List<Table> same = [new("T1", "Same", Values: ["x"])];
        stack.PxWebApi.Languages = new() { ["vi"] = same, ["th"] = same };

        await stack.ReindexAsync();

        Assert.AreNotEqual(stack.Live.Get("vi").Catalogue.FileId, stack.Live.Get("th").Catalogue.FileId);
    }

    [TestMethod]
    public async Task A_swap_while_reading_starts_the_reading_over()
    {
        var stack = Stack();
        var swapped = false;
        stack.PxWebApi.OnCall = call =>
        {
            if (!swapped && call == "GET tables/BIL5/metadata")
            {
                swapped = true;
                stack.PxWebApi.Languages = new()
                {
                    ["da"] = [new("FOLK1A", "Grøn", "2026-02-02T08:00:00Z", "Vejle"), new("BIL5", "Biler", "2026-02-02T08:00:00Z", "Diesel")],
                };
            }
        };

        var data = await stack.Reader.ReadAsync("da", default);

        Assert.IsTrue(swapped);
        Assert.AreEqual("Grøn", data.Tables[0]!["label"]!.GetValue<string>());
        CollectionAssert.AreEqual(new[] { "Vejle", "Diesel" }, data.Values.ConvertAll(v => v.Value));
    }

    [TestMethod]
    public async Task A_swap_that_only_changes_values_is_never_mixed_into_one_catalogue()
    {
        var stack = Stack();
        // One table at a time, so the swap comes after FOLK1A was read and before BIL5 is.
        stack.Settings.Parallel = 1;
        var swapped = false;
        stack.PxWebApi.OnCall = call =>
        {
            if (!swapped && call == "GET tables/BIL5/metadata")
            {
                swapped = true;
                // The same tables, titles and update times: only the values differ, so the list looks the same.
                stack.PxWebApi.Languages = new()
                {
                    ["da"] = [new("FOLK1A", "Befolkning", Values: ["Vejle"]), new("BIL5", "Biler", Values: ["Diesel"])],
                    ["vi"] = Data()["vi"],
                };
            }
        };

        var data = await stack.Reader.ReadAsync("da", default);

        Assert.IsTrue(swapped);
        CollectionAssert.AreEqual(new[] { "Vejle", "Diesel" }, data.Values.ConvertAll(v => v.Value));
    }

    [TestMethod]
    public async Task A_table_left_out_is_indexed_once_PxWebApi_can_give_it_again()
    {
        var stack = Stack();
        stack.PxWebApi.Broken.Add("BIL5");
        await stack.Service.CheckAsync(default);
        CollectionAssert.AreEqual(new[] { "BIL5" }, stack.Service.Status.Finished[0].Languages["da"].Skipped);

        // Still broken: only that table is looked at (with the client's retries), and there is no run.
        var calls = stack.PxWebApi.Calls.Count;
        await stack.Service.CheckAsync(default);
        Assert.HasCount(1, stack.Service.Status.Finished);
        var metadata = stack.PxWebApi.Calls.Skip(calls).Where(c => c.Contains("/metadata")).Distinct().ToList();
        CollectionAssert.AreEqual(new[] { "GET tables/BIL5/metadata" }, metadata);

        // Readable again, with the same table list: indexed by the next check.
        stack.PxWebApi.Broken.Clear();
        await stack.Service.CheckAsync(default);

        var run = stack.Service.Status.Finished[0];
        Assert.HasCount(2, stack.Service.Status.Finished);
        Assert.AreEqual("updated", run.Languages["da"].Outcome);
        Assert.AreEqual(2, run.Languages["da"].Tables);
        Assert.IsEmpty(run.Languages["da"].Skipped);
        Assert.AreEqual(2, stack.Live.Find("da")!.Tables);
    }

    [TestMethod]
    public async Task Data_that_never_settles_is_not_indexed()
    {
        var stack = Stack();
        var version = 0;
        stack.PxWebApi.OnCall = call =>
        {
            if (call == "GET tables")
                stack.PxWebApi.Languages["da"] = [new("FOLK1A", $"Version {++version}")];
        };

        var run = await stack.ReindexAsync();

        StringAssert.Contains(run.Languages["da"].Error, "kept changing");
        Assert.IsNull(stack.Live.Find("da"));
    }

    [TestMethod]
    public async Task One_broken_table_is_left_out_and_named()
    {
        var stack = Stack();
        stack.PxWebApi.Broken.Add("BIL5");

        var run = await stack.ReindexAsync();

        Assert.AreEqual("updated", run.Languages["da"].Outcome);
        Assert.AreEqual(1, run.Languages["da"].Tables);
        CollectionAssert.AreEqual(new[] { "BIL5" }, run.Languages["da"].Skipped);
    }

    [TestMethod]
    public async Task Too_many_broken_tables_leave_the_index_as_it_was()
    {
        var stack = Stack();
        await stack.ReindexAsync();
        stack.PxWebApi.Next = Data("Nyt navn");
        stack.PxWebApi.Broken.UnionWith(["FOLK1A", "BIL5"]);

        var run = await stack.ReindexAsync();

        StringAssert.Contains(run.Languages["da"].Error, "2 of 2 tables");
        Assert.AreEqual("table-catalogue-da-a.json", stack.LiveFile("da"));
    }

    [TestMethod]
    public async Task When_PxWebApi_does_not_answer_nothing_changes()
    {
        var stack = Stack();
        await stack.ReindexAsync();
        var writes = stack.Kb.Writes;
        stack.PxWebApi.Down = HttpStatusCode.BadGateway;

        var run = await stack.ReindexAsync();

        Assert.AreEqual("failed", run.State);
        StringAssert.Contains(run.Problems[0], "502");
        Assert.AreEqual(writes, stack.Kb.Writes);
        Assert.AreEqual(2, stack.Live.Get("da").Catalogue.Tables);
    }

    [TestMethod]
    public async Task A_request_during_a_run_is_a_run_of_its_own_and_more_join_it()
    {
        var stack = Stack();
        IndexingRun? second = null, third = null;
        stack.PxWebApi.OnCall = call =>
        {
            if (second is null && call == "GET tables")
            {
                second = stack.Service.Request(fresh: false);
                third = stack.Service.Request(fresh: true);
            }
        };

        var first = await stack.ReindexAsync();
        await stack.Service.RunRequestedAsync(default);

        Assert.AreEqual(1, first.Id);
        Assert.AreEqual(2, second!.Id);
        Assert.AreEqual(2, third!.Id);
        Assert.AreEqual(2, stack.Service.Status.Finished[0].Id);
        Assert.IsTrue(stack.Service.Status.Finished[0].Fresh);
        Assert.IsNull(stack.Service.Status.Queued);
    }

    [TestMethod]
    public async Task Fresh_embeds_again_even_though_nothing_changed()
    {
        var stack = Stack();
        await stack.ReindexAsync();
        var writes = stack.Kb.Writes;

        Assert.AreEqual("unchanged", (await stack.ReindexAsync()).Languages["da"].Outcome);
        Assert.AreEqual(writes, stack.Kb.Writes);
        Assert.AreEqual("updated", (await stack.ReindexAsync(fresh: true)).Languages["da"].Outcome);
    }

    [TestMethod]
    public async Task A_check_indexes_only_the_language_that_changed_and_leaves_PxWebApis_index_alone()
    {
        var stack = Stack();
        await stack.Service.CheckAsync(default);
        Assert.AreEqual("updated", stack.Service.Status.Finished[0].Languages["da"].Outcome);

        await stack.Service.CheckAsync(default);
        Assert.HasCount(1, stack.Service.Status.Finished);

        stack.PxWebApi.Languages["vi"] = [new("V02.01", "Dân số trung bình", Values: ["Huế"])];
        await stack.Service.CheckAsync(default);

        var run = stack.Service.Status.Finished[0];
        Assert.AreEqual("automatic", run.Trigger);
        CollectionAssert.AreEqual(new[] { "vi" }, run.Languages.Keys.ToList());
        Assert.DoesNotContain("POST admin/searchindex", stack.PxWebApi.Calls);
    }

    [TestMethod]
    public async Task A_check_never_drops_most_of_the_tables_but_reindex_does()
    {
        var stack = Stack();
        stack.PxWebApi.Languages["da"].AddRange([new("A", "A"), new("B", "B"), new("C", "C")]);
        await stack.Service.CheckAsync(default);
        stack.PxWebApi.Languages["da"] = [new("FOLK1A", "Befolkning")];

        await stack.Service.CheckAsync(default);
        StringAssert.Contains(stack.Service.Status.Finished[0].Languages["da"].Error, "1 tables where the index has 5");
        Assert.AreEqual(5, stack.Live.Get("da").Catalogue.Tables);

        await stack.ReindexAsync();
        Assert.AreEqual(1, stack.Live.Get("da").Catalogue.Tables);
    }

    [TestMethod]
    public async Task Nothing_is_checked_before_the_knowledge_base_is_set_up()
    {
        var stack = Stack();
        stack.KbSettings.ApiKey = "";

        await stack.Service.CheckAsync(default);

        Assert.IsEmpty(stack.PxWebApi.Calls);
    }

    [TestMethod]
    public async Task A_restart_goes_on_with_the_same_index_and_embeds_nothing()
    {
        var stack = Stack();
        await stack.ReindexAsync();
        stack.PxWebApi.Next = Data("Nyt navn");
        await stack.ReindexAsync();
        var writes = stack.Kb.Writes;

        stack.Restart();

        Assert.AreEqual("table-catalogue-da-b.json", stack.LiveFile("da"));
        Assert.AreEqual("da", stack.Live.Get(null).Language);
        await stack.Service.CheckAsync(default);
        Assert.AreEqual("unchanged", stack.Service.Status.Finished[0].Languages["da"].Outcome);
        Assert.AreEqual(writes, stack.Kb.Writes);
    }

    [TestMethod]
    public async Task An_index_the_knowledge_base_no_longer_has_is_built_again()
    {
        var stack = Stack();
        await stack.ReindexAsync();
        stack.Kb.Files.Clear();

        Assert.AreEqual("updated", (await stack.ReindexAsync()).Languages["da"].Outcome);
        Assert.AreEqual("Completed", stack.Kb.Files.Single(f => f.Id == stack.Live.Get("da").Catalogue.FileId).Status);
    }

    [TestMethod]
    public async Task An_unreadable_state_file_means_indexing_again()
    {
        var stack = Stack();
        await stack.ReindexAsync();
        await File.WriteAllTextAsync(Path.Combine(stack.Settings.StateDirectory, "live.json"), "{ half");

        stack.Restart();

        Assert.ThrowsExactly<NoCatalogueException>(() => stack.Live.Get("da"));
        Assert.AreEqual("updated", (await stack.ReindexAsync()).Languages["da"].Outcome);
    }

    [TestMethod]
    public async Task The_knowledge_base_may_restart_meanwhile()
    {
        var stack = Stack();
        stack.Kb.Unavailable = 2;

        Assert.AreEqual("completed", (await stack.ReindexAsync()).State);
    }

    [TestMethod]
    public async Task A_language_is_never_answered_with_anothers_tables()
    {
        var stack = Stack();
        await stack.ReindexAsync();

        Assert.AreEqual("vi", stack.Live.Get("VI").Language, ignoreCase: true);
        var e = Assert.ThrowsExactly<NoCatalogueException>(() => stack.Live.Get("en"));
        StringAssert.Contains(e.Message, "\"en\"");
    }

    [TestMethod]
    public async Task A_language_that_is_gone_or_empty_is_no_longer_searched()
    {
        var stack = Stack();
        stack.PxWebApi.Languages["en"] = [];
        var run = await stack.ReindexAsync();
        Assert.AreEqual("empty", run.Languages["en"].Outcome);
        Assert.AreEqual("completed", run.State);

        stack.PxWebApi.Next = new() { ["da"] = [] };
        run = await stack.ReindexAsync();

        Assert.AreEqual("removed", run.Languages["da"].Outcome);
        Assert.IsEmpty(stack.Live.All);
    }

    [TestMethod]
    public async Task Someone_elses_file_is_not_replaced()
    {
        var stack = Stack();
        stack.Kb.Files.Add(new() { Name = "table-catalogue-da-a.json", Owned = false });

        StringAssert.Contains((await stack.ReindexAsync()).Languages["da"].Error, "was not uploaded by KB_API_KEY");
    }

    [TestMethod]
    public async Task View_counts_and_semantic_descriptions_come_from_the_file_in_the_catalogues_language()
    {
        var stack = Stack();
        // A regional code gets its language's description.
        stack.PxWebApi.Languages["vi-VN"] = Data()["vi"];
        await File.WriteAllTextAsync(stack.Settings.ExtrasFile, """
            {
              "FOLK1A": { "views": 45728, "semantic_description": { "da": " Hvor mange der bor i landet. ", "en": "How many live here." } },
              "BIL5": { "views": 12, "owner": "someone" },
              "V02.01": { "semantic_description": { "VI": "Dân số theo tỉnh." } }
            }
            """);

        var da = await stack.Reader.ReadAsync("da", default);
        var vi = await stack.Reader.ReadAsync("vi-VN", default);

        Assert.AreEqual(45728, da.Tables[0]!["visninger"]!.GetValue<long>());
        Assert.AreEqual("Hvor mange der bor i landet.", da.Tables[0]!["semantic_description"]!.GetValue<string>());
        Assert.AreEqual(12, da.Tables[1]!["visninger"]!.GetValue<long>());
        Assert.IsNull(da.Tables[1]!["semantic_description"]);
        Assert.AreEqual(0, vi.Tables[0]!["visninger"]!.GetValue<long>());
        Assert.AreEqual("Dân số theo tỉnh.", vi.Tables[0]!["semantic_description"]!.GetValue<string>());
    }

    [TestMethod]
    public async Task A_long_semantic_description_is_cut_at_a_word()
    {
        var stack = Stack();
        var words = string.Join(' ', Enumerable.Repeat("befolkning", 200));
        await File.WriteAllTextAsync(stack.Settings.ExtrasFile, $$"""{ "FOLK1A": { "semantic_description": { "da": "{{words}}" } } }""");

        var description = (await stack.Reader.ReadAsync("da", default)).Tables[0]!["semantic_description"]!.GetValue<string>();

        Assert.IsLessThanOrEqualTo(TableExtras.SemanticDescriptionBudget, description.Length);
        Assert.EndsWith("befolkning", description);
    }

    [TestMethod]
    public async Task A_broken_file_keeps_the_catalogue_being_searched()
    {
        var stack = Stack();
        Assert.AreEqual("completed", (await stack.ReindexAsync()).State);
        await File.WriteAllTextAsync(stack.Settings.ExtrasFile, """{ "FOLK1A": { "views": 1, } """);
        stack.PxWebApi.Next = Data("Ny befolkning");

        var run = await stack.ReindexAsync();

        Assert.AreEqual("failed", run.Languages["da"].Outcome);
        StringAssert.Contains(run.Languages["da"].Error, "is not valid JSON");
    }

    [TestMethod]
    public async Task PxWebApis_description_is_kept_unless_it_is_the_title_again()
    {
        var stack = Stack();
        stack.PxWebApi.Languages = new()
        {
            ["da"] =
            [
                new("FOLK1A", "Befolkning", Values: ["Aalborg"]) { Description = "Folketal den 1. i kvartalet" },
                // A PX file with DESCRIPTION: PxWebApi gives it as the label too.
                new("BIL5", "Biler i alt", Values: ["Benzin"]) { Description = "Biler i alt" },
            ],
        };

        var data = await stack.Reader.ReadAsync("da", default);

        Assert.AreEqual("Folketal den 1. i kvartalet", data.Tables[0]!["description"]!.GetValue<string>());
        Assert.IsNull(data.Tables[1]!["description"]);
    }

    [TestMethod]
    [DataRow("13760: Arbeidsstyrken etter kjønn 2006M01-2026M10", "2006M01", "2026M10", "Arbeidsstyrken etter kjønn")]
    [DataRow("Anställningar. Månad 2015M04 - 2026M09", "2015M04", "2026M09", "Anställningar. Månad")]
    [DataRow("Folketælling 2021", "2021", "2021", "Folketælling 2021")]
    [DataRow("Befolkningen 1. januar", "2008", "2026", "Befolkningen 1. januar")]
    [DataRow("Befolkning", null, null, "Befolkning")]
    public void Titles_lose_the_id_and_the_periods_PxWebApi_adds(string label, string? first, string? last, string title) =>
        Assert.AreEqual(title, CatalogueReader.Title("13760", label, first, last));

    [TestMethod]
    public void A_tables_metadata_becomes_its_record_and_values()
    {
        var listed = JsonNode.Parse("""
            {"id":"V02.01","label":"Dân số","updated":"2026-08-10T08:00:00Z","firstPeriod":"2008K1","lastPeriod":"2026K3","timeUnit":"Quarterly",
             "paths":[[{"id":"1","label":"Borgere"},{"id":"2","label":"Befolkning"},{"id":"3","label":"Tal"},{"id":"4","label":"Kvartal"}]]}
            """)!.AsObject();
        // The order is the index's, not the labels'; one contents is left out, two are kept.
        var metadata = JsonNode.Parse("""
            {"id":["C","V1","V2","T"],"role":{"time":["T"],"metric":["C"]},"dimension":{
              "C":{"label":"indhold","category":{"index":{"c1":0},"label":{"c1":"Antal personer"},"unit":{"c1":{"base":"Antal"}}}},
              "V1":{"label":"område","category":{"index":{"2":1,"1":0},"label":{"2":"Vejle","1":"Aalborg"}}},
              "V2":{"label":"område","category":{"index":["x"],"label":{"x":"Byer"}}},
              "T":{"label":"tid","category":{"label":{"2008K1":"2008K1"}}}}}
            """)!.AsObject();

        var (table, values) = CatalogueReader.Map(listed, metadata, CatalogueWords.Danish, new Dictionary<string, TableExtra>());

        Assert.AreEqual("V02.01", table["maintable"]!.GetValue<string>());
        Assert.AreEqual("Tal - Kvartal", table["level3"]!.GetValue<string>());
        Assert.AreEqual("kvartal", table["timescale"]!.GetValue<string>());
        Assert.AreEqual("2026-08-10T08:00:00", table["updated"]!.GetValue<string>());
        Assert.AreEqual("Antal", table["unit"]!.GetValue<string>());
        Assert.AreEqual("2008-01-01", table["period_start"]!.GetValue<string>());
        Assert.AreEqual("2026-12-31", table["period_end"]!.GetValue<string>());
        CollectionAssert.AreEqual(
            new[] { "område=Aalborg", "område=Vejle", "område (V2)=Byer" }, values.ConvertAll(v => $"{v.Variable}={v.Value}"));
    }

    [TestMethod]
    public void Without_TIMEVAL_the_last_variable_with_only_years_is_the_time()
    {
        var listed = JsonNode.Parse("""{"id":"B1","label":"Boliger","firstPeriod":"","lastPeriod":""}""")!.AsObject();
        var metadata = JsonNode.Parse("""
            {"id":["X","N","T"],"dimension":{
              "X":{"label":"opførelsesår","category":{"label":{"1":"1900-1919","2":"1920-1939"}}},
              "N":{"label":"antal","category":{"label":{"1":"20000 og derover","2":"2 værelser"}}},
              "T":{"label":"năm","category":{"label":{"a":"2025M02","b":"2024M11"}}}}}
            """)!.AsObject();

        var (table, values) = CatalogueReader.Map(listed, metadata, CatalogueWords.Neutral, new Dictionary<string, TableExtra>());

        Assert.AreEqual("2024M11", table["starttidspunkt"]!.GetValue<string>());
        Assert.AreEqual("2025M02", table["sluttidspunkt"]!.GetValue<string>());
        Assert.AreEqual("2024-01-01", table["period_start"]!.GetValue<string>());
        CollectionAssert.AreEqual(new[] { "opførelsesår", "opførelsesår", "antal", "antal" }, values.ConvertAll(v => v.Variable));
    }
}
