using System.Text.Json;
using DealershipTycoon.Game.UI;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class WikiDatabaseTests
{
    [Fact]
    public void Regional_wiki_export_keeps_query_order_and_the_chosen_columns_across_pages()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "regional_late", seed: 17);
        var rows = new WikiDatabase(sim).Query(new(WikiCategory.ModelYears, SortColumn: 5, Descending: true));
        var selected = rows.Skip(90).Take(25).ToArray();
        Assert.Equal(25, selected.Length);
        var lines = WikiDatabase.RowsToTsv(WikiCategory.ModelYears, selected, [0, 5, 2]).Split('\n');
        Assert.Equal("Model / trim\tNew price\tYear", lines[0]);
        Assert.Equal(selected.Select(row => $"{row.Cells[0]}\t{row.Cells[5]}\t{row.Cells[2]}"), lines.Skip(1));
    }

    [Fact]
    public void Regional_vehicle_problem_sort_keeps_unchecked_cars_below_known_counts()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "regional_late", seed: 17);
        var cars = sim.Cars.Values.Take(4).ToArray();
        foreach (var car in cars)
        {
            car.ReconInspected = true;
            car.MutableDefects.Clear();
        }

        cars[0].ReconInspected = false;
        cars[0].MutableDefects.Add(new CarDefect(sim.Content.Defects[0].Id, known: false));
        cars[2].MutableDefects.Add(new CarDefect(sim.Content.Defects[0].Id, known: true));
        foreach (var defect in sim.Content.Defects.Take(2))
            cars[3].MutableDefects.Add(new CarDefect(defect.Id, known: true));
        string[] ids = cars.Select(car => $"car:{car.Id}").ToArray();
        var db = new WikiDatabase(sim);

        foreach (bool descending in new[] { false, true })
        {
            var rows = db.Query(new(WikiCategory.Vehicles, SortColumn: 5, Descending: descending))
                .Where(row => ids.Contains(row.Address)).ToArray();
            Assert.Equal(descending ? [ids[3], ids[2], ids[1], ids[0]] : new[] { ids[1], ids[2], ids[3], ids[0] },
                rows.Select(row => row.Address));
            Assert.Equal("None found", Assert.Single(rows, row => row.Address == ids[1]).Cells[5]);
            Assert.Equal("Not checked", rows[^1].Cells[5]);
            Assert.Null(rows[^1].Numbers[5]);
        }
    }

    [Fact]
    public void Market_snapshots_keep_public_values_after_the_market_moves_and_global_search_finds_archive_details()
    {
        var sim = TestContent.NewGame(2);
        var market = sim.Market.Segments.Values.First();
        market.WholesaleIndex = 1.25;
        sim.Publish(new MarketBookUpdated(sim.Clock.Tick, 1985, 4));
        var snapshot = sim.State.WorldHistory.Last();
        Assert.Contains("dealers pay 1.25x", snapshot.Detail);
        market.WholesaleIndex = 1.50;
        sim.Publish(new MarketBookUpdated(sim.Clock.Tick, 1985, 5));
        Assert.Contains("dealers pay 1.25x", snapshot.Detail);
        Assert.Contains("dealers pay 1.50x", sim.State.WorldHistory.Last().Detail);
        Assert.Contains(new WikiPages(sim).Search("dealers pay 1.25x"), e => e.Address.StartsWith("log:"));
    }

    [Fact]
    public void Vehicle_database_sorts_numbers_and_combines_maker_body_year_and_text_filters()
    {
        var sim = TestContent.NewGame(3); var db = new WikiDatabase(sim);
        var all = db.Query(new(WikiCategory.ModelYears, SortColumn: 5, Descending: true));
        Assert.Equal(sim.State.Catalog.ModelYearSpecs.Count, all.Count);
        Assert.True(all.Select(r => r.Numbers[5]).SequenceEqual(all.Select(r => r.Numbers[5]).OrderDescending()));
        var spec = sim.State.Catalog.ModelYearSpecs.First(s => s.Year == 1982);
        var model = sim.State.Catalog.FindModel(spec.ModelId)!;
        var filtered = db.Query(new(WikiCategory.ModelYears, model.Name, spec.ManufacturerId, model.BodyType, FromYear: 1981, ToYear: 1982));
        Assert.NotEmpty(filtered);
        Assert.Empty(db.Query(new(WikiCategory.Models, FromYear: 1985, ToYear: 1980)));
        Assert.All(filtered, r => { Assert.Equal(spec.ManufacturerId, r.MakerId); Assert.Equal(model.BodyType, r.Body); Assert.InRange(r.FirstYear, 1981, 1982); });
        var models = db.Query(new(WikiCategory.Models));
        var current = db.Query(new(WikiCategory.Models, Production: WikiProduction.Current));
        var past = db.Query(new(WikiCategory.Models, Production: WikiProduction.Historical));
        Assert.Equal(models.Count, current.Count + past.Count);
        Assert.Empty(current.Select(r => r.Address).Intersect(past.Select(r => r.Address)));
        Assert.All(current, r => Assert.True(r.Current)); Assert.All(past, r => Assert.False(r.Current));
        foreach (var row in db.Query(new(WikiCategory.Models, ToYear: 1980)))
        {
            string modelId = row.Address["model:".Length..];
            var latestThen = sim.State.Catalog.ModelYearSpecs.Where(s => s.ModelId == modelId && s.Year <= 1980).MaxBy(s => s.Year)!;
            Assert.Equal(latestThen.Msrp, row.Numbers[5]);
        }
    }

    [Fact]
    public void Every_category_is_read_only_and_unknown_faults_and_real_odometer_are_not_searchable()
    {
        var sim = TestContent.NewGame(8); var catalog = sim.State.Catalog;
        var engine = catalog.Engines.Values.First();
        var hidden = new CatalogQuirk("secret_wiki_test", "test", "Unpublished secret fault name", QuirkSeverity.Minor,
            QuirkScope.Engine, engine.Id, PartId.Brakes, 2020, 2025, 1.2, 10000, 20000, .2);
        catalog.AddQuirk(hidden);
        var car = sim.State.AuctionCars.Values.First(); car.ActualMileage = 247891;
        var db = new WikiDatabase(sim);
        string before = SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        foreach (var category in Enum.GetValues<WikiCategory>())
        {
            Assert.Empty(db.Query(new(category, Search: hidden.Name)));
            foreach (var row in db.Query(new(category)))
            {
                Assert.Equal(6, row.Cells.Count); Assert.Equal(6, row.Numbers.Count);
                Assert.DoesNotContain(hidden.Name, new WikiPages(sim).Build(row.Address));
            }
        }
        Assert.DoesNotContain("247,891", new WikiPages(sim).Build("car:" + car.Id));
        Assert.Contains("47,891", new WikiPages(sim).Build("car:" + car.Id));
        Assert.Contains("Page unavailable", new WikiPages(sim).Build("issue:" + hidden.Id));
        Assert.Equal(before, SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
    }

    [Fact]
    public void Same_database_object_adds_new_models_years_and_hardware_when_the_world_advances()
    {
        var sim = TestContent.NewGame(13); var db = new WikiDatabase(sim);
        int before = db.Query(new(WikiCategory.ModelYears)).Count;
        // A generated future catalog must not leak through a database dated in 1985.
        WorldCatalogGenerator.AdvanceModelYear(sim.Content, sim.State.Catalog, 1986);
        Assert.DoesNotContain(db.Query(new(WikiCategory.ModelYears)), r => r.FirstYear > 1985);
        Assert.DoesNotContain(db.Query(new(WikiCategory.Makers)), r => r.FirstYear > 1985);
        Assert.DoesNotContain(db.Timeline(), e => sim.Calendar.DateOf(e.Day).Year > 1985);
        int day = (12 + 1 - sim.Calendar.EpochMonth) * sim.Calendar.DaysPerMonth;
        long target = day * (long)SimTime.TicksPerDay;
        while (sim.Clock.Tick < target) sim.Clock.Advance();
        DailySystem.RunDay(sim);
        Assert.True(db.Query(new(WikiCategory.ModelYears)).Count > before);
        Assert.Contains(db.Query(new(WikiCategory.ModelYears)), r => r.FirstYear == 1986);
        Assert.Contains(db.Query(new(WikiCategory.Makers)), r => r.FirstYear == 1986);
        Assert.Contains(db.Timeline(), e => e.Category == "Model-year updates" && sim.Calendar.DateOf(e.Day).Year == 1986);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(db.Query(new(WikiCategory.ModelYears)).Select(r => r.Address), new WikiDatabase(loaded).Query(new(WikiCategory.ModelYears)).Select(r => r.Address));
    }

    [Fact]
    public void Events_keep_their_full_history_beyond_tickers_and_recent_rival_buys_and_roundtrip_exactly()
    {
        var sim = TestContent.NewGame(7); var db = new WikiDatabase(sim);
        var random = sim.State.Random.GetState(); var marketRandom = sim.Market.MarketRandom.GetState(); var partsRandom = sim.PartsMarket.PartsRandom.GetState();
        for (int i = 0; i < 80; i++) sim.Publish(new MarketNewsPublished(sim.Clock.Tick, "Public story " + i, "Archived public detail " + i, "market"));
        var rival = sim.State.RivalDealers[0]; var car = sim.State.AuctionCars.Values.First();
        for (int i = 0; i < 20; i++) sim.RecordRivalBuy(rival.Name, car, 1000 + i);
        Assert.Equal(8, sim.State.RivalRecords[rival.Id].RecentBuys.Count);
        Assert.Equal(20, sim.State.WorldHistory.Count(e => e.RivalId == rival.Id));
        Assert.Contains(db.Query(new(WikiCategory.WorldLog, Search: "Public story 0")), r => r.Cells[1] == "Public story 0");
        Assert.Contains(db.Timeline(), e => e.Headline == "Public story 0");
        var fresh = db.Query(new(WikiCategory.WorldLog, SortColumn: 0, Descending: true));
        Assert.Equal("log:event:" + (sim.State.WorldHistory.Count - 1), fresh[0].Address);
        Assert.Equal(random, sim.State.Random.GetState()); Assert.Equal(marketRandom, sim.Market.MarketRandom.GetState()); Assert.Equal(partsRandom, sim.PartsMarket.PartsRandom.GetState());
        var save = sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch };
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(save)));
        Assert.Equal(SaveSerializer.Serialize(save), SaveSerializer.Serialize(loaded.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
        Assert.Equal(db.Timeline(), new WikiDatabase(loaded).Timeline());
        Assert.Contains("Archived public detail 0", new WikiPages(loaded).Build("log:event:" + sim.State.WorldHistory.ToList().FindIndex(e => e.Headline == "Public story 0")));
    }

    [Fact]
    public void Notices_findings_sales_and_rival_totals_appear_in_existing_database_queries()
    {
        var sim = TestContent.NewGame(4); var db = new WikiDatabase(sim);
        var q = sim.State.Catalog.Quirks.First(q => !sim.State.Catalog.IsKnownIssue(q.Id));
        Assert.DoesNotContain(db.Query(new(WikiCategory.Findings)), r => r.Address == "issue:" + q.Id);
        sim.State.Catalog.RecordKnownIssue(q.Id, IssueDiscoverySource.ShopExperience, sim.Today);
        sim.Publish(new KnownIssueDiscovered(sim.Clock.Tick, q.Id, q.Name));
        Assert.Contains(db.Query(new(WikiCategory.Findings)), r => r.Address == "issue:" + q.Id);
        Assert.Contains(q.Name, new WikiPages(sim).Build("issue:" + q.Id));
        Assert.Contains(db.Timeline(), e => e.Category == "Shop findings" && e.Headline.Contains(q.Name));
        Assert.Equal(IndustryNotices.Generate(sim.State.Catalog).Count(n => n.IsPublished(sim.Clock.CurrentDate)), db.Query(new(WikiCategory.Notices)).Count);
        var model = sim.State.Catalog.Models[0];
        sim.Ledger.MutableDisposals.Add(new(0, Economy.DisposalKind.Retail, "A recorded sale", 1200, 800, 2, model.Id));
        Assert.Contains(db.Timeline(), e => e.ModelId == model.Id && e.Headline.Contains("recorded sale"));
        Assert.Contains("1 sold", new WikiPages(sim).Build("model:" + model.Id));
        var rival = sim.State.RivalDealers[0]; sim.RecordRivalBuy(rival.Name, sim.State.AuctionCars.Values.First(), 700);
        Assert.Equal(1, db.Query(new(WikiCategory.Rivals)).Single(r => r.Address == "rival:" + rival.Id).Numbers[3]);
    }

    [Theory]
    [InlineData(7)] [InlineData(8)] [InlineData(9)]
    public void Older_saves_keep_the_history_they_have_without_inventing_past_events(int version)
    {
        var sim = TestContent.NewGame(9); var save = sim.CreateSave();
        var old = save with { Version = version, Extra = save.Extra with { WorldHistory = [] } };
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(old)));
        Assert.All(loaded.State.WorldHistory, e => Assert.Equal("Market news", e.Category));
        var news = loaded.State.WorldHistory.ToList();
        loaded.Publish(new MarketNewsPublished(loaded.Clock.Tick, "New archived event", "new detail", "market"));
        var second = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(loaded.CreateSave())));
        Assert.Equal(news.Count + 1, second.State.WorldHistory.Count);
        Assert.Contains(second.State.WorldHistory, e => e.Headline == "New archived event");
        Assert.Equal(SaveData.CurrentVersion, second.CreateSave().Version);
    }
}
