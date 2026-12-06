using System.Text.Json;
using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class WorldWikiTests
{
    [Fact]
    public void Vehicle_articles_link_their_trim_tables_and_show_only_available_vehicle_art()
    {
        var sim = TestContent.NewGame(12);
        var pages = new DealershipTycoon.Game.UI.WikiPages(sim);
        var catalog = sim.State.Catalog;
        var spec = catalog.ModelYearSpecs.First();
        var car = sim.State.AuctionCars.Values.First();

        string modelPage = pages.Build("model:" + spec.ModelId);
        Assert.Contains("[table=6]", modelPage);
        Assert.Contains($"[url=spec:{spec.Id}]", modelPage);
        Assert.Contains("[table=2]", pages.Build("spec:" + spec.Id));
        Assert.Equal(new(spec.ModelId, null), pages.Illustration("model:" + spec.ModelId));
        Assert.Equal(new(spec.ModelId, null), pages.Illustration("spec:" + spec.Id));
        Assert.Equal(new(car.ModelId, car.PaintId), pages.Illustration("car:" + car.Id));
        Assert.Null(pages.Illustration("car:-1"));
        Assert.Null(pages.Illustration("home"));

        int nextYear = sim.Clock.CurrentDate.Year + 1;
        WorldCatalogGenerator.AdvanceModelYear(sim.Content, catalog, nextYear);
        var future = catalog.ModelYearSpecs.First(s => s.Year == nextYear);
        Assert.Contains("Page unavailable", pages.Build("spec:" + future.Id));
        Assert.Null(pages.Illustration("spec:" + future.Id));
    }

    [Fact]
    public void Every_page_hides_unknown_unpublished_faults_but_shows_shop_discoveries()
    {
        var sim = TestContent.NewGame(8);
        var catalog = sim.State.Catalog;
        var engine = catalog.Engines.Values.First();
        var q = new CatalogQuirk("wiki_hidden_test", "test", "A unique secret factory fault", QuirkSeverity.Minor,
            QuirkScope.Engine, engine.Id, DealershipTycoon.Sim.Vehicles.PartId.Brakes, 2020, 2025, 1.2, 10000, 20000, .2);
        catalog.AddQuirk(q);
        var pages = new DealershipTycoon.Game.UI.WikiPages(sim);
        var addresses = pages.Search("").Select(e => e.Address).Concat(["home", "notices", "findings", "rival:"]).ToList();
        foreach (string address in addresses) Assert.DoesNotContain(q.Name, pages.Build(address));
        Assert.Contains("No matching pages.", pages.Build("search:" + q.Name));
        catalog.RecordKnownIssue(q.Id, IssueDiscoverySource.ShopExperience, sim.Today);
        Assert.Contains(q.Name, pages.Build("engine:" + engine.Id));
        Assert.Contains(q.Name, pages.Build("findings"));
        Assert.DoesNotContain(q.Name, pages.Build("notices"));
    }

    [Fact]
    public void Live_and_consignment_purchases_update_the_actual_winner_once()
    {
        var sim = TestContent.NewGame(55);
        InventoryTests.AddStalls(sim, 2);
        var lot = sim.State.Auction.Lots[0];
        Assert.True(new StartAuctionCommand(lot.Id).Execute(sim).Succeeded);
        new AuctionPassCommand().Execute(sim);
        Assert.Equal(LotStatus.Lost, lot.Status);
        var winner = sim.State.RivalDealers.Single(d => d.Name == lot.SoldTo);
        Assert.Equal(1, sim.State.RivalRecords[winner.Id].CarsBought);
        Assert.Equal(lot.SoldFor, sim.State.RivalRecords[winner.Id].TotalSpent);
        sim.SettleUnplayedLots();
        Assert.Equal(sim.State.Auction.Lots.Count, sim.State.RivalRecords.Values.Sum(r => r.CarsBought));

        var stocked = CustomerTests.StockedLot(cars: 1, markup: .05, seed: 71);
        var car = stocked.Cars.Values.First();
        stocked.DrainEvents([]);
        Assert.True(new ConsignCarCommand(car.Id, 0).Execute(stocked).Succeeded);
        stocked.RunConsignmentSales();
        var events = new List<SimEvent>(); stocked.DrainEvents(events);
        var sold = Assert.Single(events.OfType<CarSoldAtAuction>());
        var buyer = stocked.State.RivalDealers.Single(d => d.Name == sold.Buyer);
        var record = stocked.State.RivalRecords[buyer.Id];
        Assert.Equal(1, record.CarsBoughtFromYou);
        Assert.Contains(record.RecentBuys, p => p.FromPlayer && p.ModelId == car.ModelId && p.Price == sold.Hammer);
        Assert.Equal(car.ModelId, stocked.Ledger.Disposals.Last().ModelId);
    }

    [Fact]
    public void Notices_are_stable_and_leave_catalog_and_all_random_streams_unchanged()
    {
        var sim = TestContent.NewGame(42);
        string before = JsonSerializer.Serialize(sim.State.Catalog);
        var random = sim.State.Random.GetState();
        var marketRandom = sim.Market.MarketRandom.GetState();
        var partsRandom = sim.PartsMarket.PartsRandom.GetState();
        var notices = IndustryNotices.Generate(sim.State.Catalog);
        Assert.NotEmpty(notices);
        var rebuilt = WorldCatalogGenerator.Generate(sim.Content, 42, sim.Clock.CurrentDate.Year);
        Assert.Equal(notices, IndustryNotices.Generate(rebuilt));
        Assert.Equal(before, JsonSerializer.Serialize(sim.State.Catalog));
        Assert.Equal(random, sim.State.Random.GetState());
        Assert.Equal(marketRandom, sim.Market.MarketRandom.GetState());
        Assert.Equal(partsRandom, sim.PartsMarket.PartsRandom.GetState());
        Assert.Equal(JsonSerializer.Serialize(rebuilt.ModelYearSpecs), JsonSerializer.Serialize(sim.State.Catalog.ModelYearSpecs));
        Assert.Equal(JsonSerializer.Serialize(rebuilt.Quirks), JsonSerializer.Serialize(sim.State.Catalog.Quirks));
        foreach (var n in notices)
        {
            var q = rebuilt.FindQuirk(n.QuirkId)!;
            Assert.InRange(n.Month, 1, 12);
            Assert.False(n.IsPublished(new GameDate(n.Year, n.Month, 1) with { Year = n.Year - 1 }));
            Assert.True(n.IsPublished(new GameDate(n.Year, n.Month, 1)));
            if (n.Kind == IndustryNoticeKind.Recall)
            {
                Assert.Equal(QuirkSeverity.Major, q.Severity);
                Assert.InRange(n.Year - q.StartYear, 1, 3);
                Assert.False(rebuilt.FindManufacturer(n.ManufacturerId)!.DefunctYear <= n.Year);
            }
            else Assert.InRange(n.Year - q.StartYear, 2, 5);
        }
    }

    [Fact]
    public void Catchup_is_silent_preserves_observations_and_does_not_reveal_future_notices()
    {
        var sim = TestContent.NewGame(91);
        var date = sim.Clock.CurrentDate;
        var notices = IndustryNotices.Generate(sim.State.Catalog);
        sim.DrainEvents([]);
        IndustryNotices.CatchUp(sim);
        Assert.Equal(0, sim.PendingEventCount);
        foreach (var n in notices)
        {
            Assert.Equal(n.IsPublished(date), sim.State.Catalog.IsKnownIssue(n.QuirkId));
            if (n.IsPublished(date)) Assert.Equal(0, sim.State.Catalog.KnownIssues[n.QuirkId].ObservedCases);
        }
        var known = sim.State.Catalog.KnownIssues.Values.First();
        sim.State.Catalog.RecordKnownIssue(known.QuirkId, IssueDiscoverySource.ShopExperience, sim.Today);
        IndustryNotices.CatchUp(sim);
        Assert.Equal(1, known.ObservedCases);
        Assert.Equal(IssueDiscoverySource.TradeBulletin, known.Source);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(0, loaded.PendingEventCount);
        Assert.Equal(sim.State.Catalog.KnownIssues.Values.OrderBy(k => k.QuirkId).Select(k => (k.QuirkId, k.Source, k.ObservedCases, k.DiscoveredDay)),
            loaded.State.Catalog.KnownIssues.Values.OrderBy(k => k.QuirkId).Select(k => (k.QuirkId, k.Source, k.ObservedCases, k.DiscoveredDay)));
    }

    [Fact]
    public void New_month_publishes_news_only_for_that_month()
    {
        var sim = TestContent.NewGame(12);
        var n = IndustryNotices.Generate(sim.State.Catalog).First();
        int day = ((n.Year - sim.Calendar.EpochYear) * 12 + n.Month - sim.Calendar.EpochMonth) * sim.Calendar.DaysPerMonth;
        // Directly exercise a later publication with a fresh empty knowledge log.
        var future = IndustryNotices.Generate(sim.State.Catalog).FirstOrDefault(x => x.Year > sim.Clock.CurrentDate.Year);
        if (future is not null) n = future;
        day = ((n.Year - sim.Calendar.EpochYear) * 12 + n.Month - sim.Calendar.EpochMonth) * sim.Calendar.DaysPerMonth;
        var save = sim.CreateSave();
        var loaded = Simulation.FromSave(sim.Content, save with { Clock = save.Clock with { Tick = Math.Max(1, day) * SimTime.TicksPerDay } });
        loaded.DrainEvents([]);
        IndustryNotices.CatchUp(loaded, announce: true);
        var events = new List<SimEvent>(); loaded.DrainEvents(events);
        int expected = IndustryNotices.Generate(loaded.State.Catalog).Count(x => x.Year == loaded.Clock.CurrentDate.Year && x.Month == loaded.Clock.CurrentDate.Month);
        Assert.Equal(expected, events.OfType<IndustryNoticePublished>().Count());
    }

    [Fact]
    public void Rival_purchase_paths_are_recorded_and_roundtrip_with_capped_history()
    {
        var sim = TestContent.NewGame(2);
        sim.State.Rules.Sandbox = true;
        InventoryTests.AddStalls(sim, 2);
        var lot = sim.State.Auction.Lots.First();
        var top = lot.Rivals.MaxBy(r => r.MaxBid)!;
        Assert.True(new PlaceBidCommand(lot.Id, 100).Execute(sim).Succeeded);
        var dealer = sim.State.RivalDealers.Single(d => d.Name == top.Name);
        var record = sim.State.RivalRecords[dealer.Id];
        Assert.Equal(1, record.CarsBought);
        Assert.Equal(1, record.TimesBeatYou);
        Assert.Equal(lot.SoldFor, record.TotalSpent);
        var won = sim.State.Auction.Lots.First(l => l.Status == LotStatus.Open);
        Assert.True(new PlaceBidCommand(won.Id, 100_000).Execute(sim).Succeeded);
        foreach (var rival in won.Rivals)
            Assert.Equal(1, sim.State.RivalRecords[sim.State.RivalDealers.Single(d => d.Name == rival.Name).Id].TimesYouBeatThem);
        var car = sim.State.AuctionCars.Values.First();
        for (int i = 0; i < 10; i++) sim.RecordRivalBuy(top.Name, car, 500, fromPlayer: true);
        Assert.Equal(8, record.RecentBuys.Count);
        Assert.Equal(10, record.CarsBoughtFromYou);
        var random = sim.State.Random.GetState();
        int before = sim.State.RivalRecords.Values.Sum(r => r.CarsBought);
        int open = sim.State.Auction.Lots.Count(l => l.Status == LotStatus.Open);
        sim.SettleUnplayedLots();
        Assert.Equal(random, sim.State.Random.GetState());
        Assert.Equal(before + open, sim.State.RivalRecords.Values.Sum(r => r.CarsBought));
        sim.SettleUnplayedLots();
        Assert.Equal(before + open, sim.State.RivalRecords.Values.Sum(r => r.CarsBought));
        sim.Ledger.MutableDisposals.Add(new CarDisposal(3, DisposalKind.Retail, "test", 900, 500, 2, car.ModelId));
        var save = sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch };
        var restored = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(save)));
        Assert.Equal(SaveSerializer.Serialize(save), SaveSerializer.Serialize(restored.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
        Assert.Equal(car.ModelId, restored.Ledger.Disposals.Single().ModelId);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    public void Old_saves_migrate_without_inventing_rival_or_model_history(int version)
    {
        var sim = TestContent.NewGame(6);
        sim.Ledger.MutableDisposals.Add(new CarDisposal(1, DisposalKind.Retail, "old car", 100, 50, 2));
        var json = JsonNode.Parse(SaveSerializer.Serialize(sim.CreateSave()))!;
        json["version"] = version;
        json["extra"]!.AsObject().Remove("rivalRecords");
        json["ledger"]!["disposals"]![0]!.AsObject().Remove("modelId");
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(json.ToJsonString()));
        Assert.All(loaded.State.RivalRecords.Values, r => Assert.Equal(0, r.CarsBought));
        Assert.Equal("", loaded.Ledger.Disposals.Single().ModelId);
        Assert.Equal(SaveData.CurrentVersion, loaded.CreateSave().Version);
    }
}
