using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class AuctionHouseTests
{
    [Fact]
    public void New_career_starts_with_only_local_unlocked_and_rejects_locked_house_commands()
    {
        var sim = TestContent.NewGame(11);
        Assert.True(sim.IsAuctionHouseUnlocked(AuctionHouseKind.Local));
        Assert.False(sim.IsAuctionHouseUnlocked(AuctionHouseKind.ScrapYard));
        Assert.False(sim.IsAuctionHouseUnlocked(AuctionHouseKind.Repo));
        Assert.False(sim.IsAuctionHouseUnlocked(AuctionHouseKind.Salvage));
        Assert.All(sim.State.Auction.Lots, l => Assert.Equal(AuctionHouseKind.Local, l.House));

        // Even if a locked lot exists in state, direct bidding/starting/inspecting fails while locked.
        var car = CarFactory.CreateForAuctionHouse(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), sim.Clock.CurrentDate.Year, AuctionHouseKind.Repo);
        sim.State.MutableAuctionCars.Add(car.Id, car);
        var lockedLot = new AuctionLot(sim.State.NewId(), car.Id, 3.0, [new AuctionRival("Bank", 2000, 0.5)], 1000, AuctionHouseKind.Repo);
        sim.State.Auction.MutableLots.Add(lockedLot);
        InventoryTests.AddStalls(sim, 1);

        Assert.False(new StartAuctionCommand(lockedLot.Id).Execute(sim).Succeeded);
        Assert.False(new PlaceBidCommand(lockedLot.Id, 2500).Execute(sim).Succeeded);
        Assert.False(new InspectLotCommand(lockedLot.Id).Execute(sim).Succeeded);

        var status = sim.GetAuctionHouseStatus(AuctionHouseKind.Repo);
        Assert.False(status.Unlocked);
        Assert.NotEmpty(status.ProgressLines);
        Assert.Contains(status.ProgressLines, line => line.Contains("0/10"));
    }

    [Fact]
    public void Specialist_houses_unlock_on_achievements_and_comeback_shortcut()
    {
        // Comeback shortcut unlocks Scrap yard.
        var comebackSim = TestContent.NewGame(13);
        comebackSim.Unlock(Unlocks.Comebacks);
        Unlocks.CheckDaily(comebackSim);
        Assert.True(comebackSim.IsAuctionHouseUnlocked(AuctionHouseKind.ScrapYard));
        Assert.False(comebackSim.IsAuctionHouseUnlocked(AuctionHouseKind.Repo));
        Assert.False(comebackSim.IsAuctionHouseUnlocked(AuctionHouseKind.Salvage));

        // Sales + reputation unlock Repo without a repair shop.
        var repoSim = TestContent.NewGame(15);
        for (int i = 0; i < Unlocks.RepoMinSales; i++)
        {
            repoSim.Ledger.MutableDisposals.Add(new CarDisposal(0, DisposalKind.Retail, "1980 Test Car", 2000, 1500, 3));
        }
        repoSim.State.Reputation = Unlocks.RepoMinReputation;
        Unlocks.CheckDaily(repoSim);
        Assert.True(repoSim.IsAuctionHouseUnlocked(AuctionHouseKind.Repo));
        Assert.False(repoSim.IsAuctionHouseUnlocked(AuctionHouseKind.Salvage));

        // Repair shop + mechanic + 15 sales unlock Scrap yard and Salvage.
        var shopSim = PlayableScenarios.Create(TestContent.Database, "route9_early", 19);
        shopSim.State.MutableUnlocked.Remove(Unlocks.ScrapYardAuction);
        shopSim.State.MutableUnlocked.Remove(Unlocks.SalvageAuction);
        shopSim.State.MutableUnlocked.Remove(Unlocks.Comebacks);
        Assert.False(shopSim.IsAuctionHouseUnlocked(AuctionHouseKind.ScrapYard));
        Assert.False(shopSim.IsAuctionHouseUnlocked(AuctionHouseKind.Salvage));
        for (int i = 0; i < Unlocks.SalvageMinSales; i++)
        {
            shopSim.Ledger.MutableDisposals.Add(new CarDisposal(0, DisposalKind.Retail, "1980 Test Car", 2000, 1500, 3));
        }
        Unlocks.CheckDaily(shopSim);
        Assert.True(shopSim.IsAuctionHouseUnlocked(AuctionHouseKind.ScrapYard));
        Assert.True(shopSim.IsAuctionHouseUnlocked(AuctionHouseKind.Salvage));
    }

    [Fact]
    public void Established_scenarios_unlock_and_populate_all_four_houses_with_distinct_profiles()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 23);
        sim.State.Rules.Sandbox = true;

        var scrapLots = sim.State.Auction.Lots.Where(l => l.House == AuctionHouseKind.ScrapYard).ToList();
        var repoLots = sim.State.Auction.Lots.Where(l => l.House == AuctionHouseKind.Repo).ToList();
        var salvageLots = sim.State.Auction.Lots.Where(l => l.House == AuctionHouseKind.Salvage).ToList();
        Assert.NotEmpty(scrapLots);
        Assert.NotEmpty(repoLots);
        Assert.NotEmpty(salvageLots);

        // Scrap yard: ungraded, rough, no inspection, no arbitration, lower buyer fee, specialist rivals.
        Assert.All(scrapLots, l =>
        {
            Assert.False(l.HasGrade);
            Assert.Equal(0, l.Grade);
            var car = sim.FindAnyCar(l.CarId)!;
            Assert.True(car.Condition <= 45, $"Scrap yard car condition {car.Condition} should be <= 45");
            Assert.All(l.Rivals, r => Assert.Contains(r.Name, AuctionHouses.Profile(AuctionHouseKind.ScrapYard).SpecialistRivals));
        });
        Assert.False(new InspectLotCommand(scrapLots[0].Id).Execute(sim).Succeeded);
        Assert.True(sim.BuyerFeeFor(2000, AuctionHouseKind.ScrapYard) < sim.BuyerFeeFor(2000, AuctionHouseKind.Local));

        // Repo: graded, inspection allowed, lower buyer fee than Local, bank/repo rivals.
        Assert.All(repoLots, l =>
        {
            Assert.True(l.HasGrade);
            Assert.All(l.Rivals, r => Assert.Contains(r.Name, AuctionHouses.Profile(AuctionHouseKind.Repo).SpecialistRivals));
        });
        Assert.True(new InspectLotCommand(repoLots[0].Id).Execute(sim).Succeeded);
        Assert.True(sim.BuyerFeeFor(2000, AuctionHouseKind.Repo) < sim.BuyerFeeFor(2000, AuctionHouseKind.Local));

        // Salvage: salvage title brand, higher buyer fee & inspection cost, specialist rebuilder rivals.
        Assert.All(salvageLots, l =>
        {
            Assert.True(l.HasGrade);
            var car = sim.FindAnyCar(l.CarId)!;
            Assert.Equal("Salvage", car.TitleBrand);
            Assert.All(l.Rivals, r => Assert.Contains(r.Name, AuctionHouses.Profile(AuctionHouseKind.Salvage).SpecialistRivals));
        });
        Assert.True(sim.BuyerFeeFor(2000, AuctionHouseKind.Salvage) > sim.BuyerFeeFor(2000, AuctionHouseKind.Local));
        Assert.True(sim.InspectionCostFor(AuctionHouseKind.Salvage) > sim.InspectionCostFor(AuctionHouseKind.Local));
        Assert.True(new InspectLotCommand(salvageLots[0].Id).Execute(sim).Succeeded);

        // Arbitration rights: Repo gets window; Scrap yard and Salvage do not.
        Assert.True(sim.ParkingRoom >= 3, $"crossroads_mid should have at least 3 free parking spaces, had {sim.ParkingRoom}");
        Assert.True(new PlaceBidCommand(scrapLots[0].Id, scrapLots[0].RivalTopBid + 500).Execute(sim).Succeeded);
        Assert.Equal(0, sim.FindCar(scrapLots[0].CarId)!.ArbitrationUntilDay);

        Assert.True(new PlaceBidCommand(salvageLots[0].Id, salvageLots[0].RivalTopBid + 500).Execute(sim).Succeeded);
        Assert.Equal(0, sim.FindCar(salvageLots[0].CarId)!.ArbitrationUntilDay);

        Assert.True(new PlaceBidCommand(repoLots[0].Id, repoLots[0].RivalTopBid + 500).Execute(sim).Succeeded);
        Assert.True(sim.FindCar(repoLots[0].CarId)!.ArbitrationUntilDay > sim.Today);
    }

    [Fact]
    public void Salvage_title_applies_retail_discount_compared_to_clean_equivalent()
    {
        var sim = TestContent.NewGame(29);
        var clean = CarFactory.Create(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), sim.Clock.CurrentDate.Year);
        clean.TitleBrand = "Clean";
        clean.Condition = 80;
        var salvage = new Car(sim.State.NewId(), clean.ModelId, clean.Year, clean.ActualMileage, clean.Condition, clean.PaintId, [])
        {
            ModelYearSpecId = clean.ModelYearSpecId,
            TitleBrand = "Salvage",
        };
        for (int i = 0; i < clean.Parts.Count; i++)
        {
            salvage.Parts[i].ExactHealth = clean.Parts[i].ExactHealth;
            salvage.Parts[i].FaultState = clean.Parts[i].FaultState;
            salvage.Parts[i].QualityTier = clean.Parts[i].QualityTier;
        }

        long cleanRetail = sim.Guide.Retail(clean);
        long salvageRetail = sim.Guide.Retail(salvage);
        double ratio = salvageRetail / (double)Math.Max(1, cleanRetail);
        Assert.InRange(ratio, 0.74, 0.82);
    }

    [Fact]
    public void Buying_rules_block_ungraded_and_uninspectable_scrap_yard_lots()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", 31);
        var scrap = sim.State.Auction.Lots.First(l => l.House == AuctionHouseKind.ScrapYard);
        var car = sim.FindAnyCar(scrap.CarId)!;

        var gradeRule = new AuctionBuyingRule(Enabled: true, MinGrade: 2.0);
        Assert.Contains("grade", gradeRule.Block(scrap, car, sim.Clock.CurrentDate.Year)!, StringComparison.OrdinalIgnoreCase);

        var inspectRule = new AuctionBuyingRule(Enabled: true, RequireInspection: true);
        Assert.Contains("inspection", inspectRule.Block(scrap, car, sim.Clock.CurrentDate.Year, beforeInspection: true)!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("inspection", inspectRule.Block(scrap, car, sim.Clock.CurrentDate.Year, beforeInspection: false)!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Save_v51_roundtrips_lot_houses_and_v50_loads_as_local()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 37);
        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        string json = SaveSerializer.Serialize(save);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(json));

        foreach (var kind in AuctionHouses.All)
        {
            Assert.Equal(
                sim.State.Auction.Lots.Count(l => l.House == kind),
                loaded.State.Auction.Lots.Count(l => l.House == kind));
        }

        // Simulate a v50 save where `house` is omitted on auction lots.
        var node = JsonNode.Parse(json)!;
        node["version"] = 50;
        var lots = node["extra"]!["auctionLots"]!.AsArray();
        foreach (var lot in lots)
        {
            lot!.AsObject().Remove("house");
        }
        var migrated = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(node.ToJsonString()));
        Assert.NotEmpty(migrated.State.Auction.Lots);
        Assert.All(migrated.State.Auction.Lots, l => Assert.Equal(AuctionHouseKind.Local, l.House));
    }
}
