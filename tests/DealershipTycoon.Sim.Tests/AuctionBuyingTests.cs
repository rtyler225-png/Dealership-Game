using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class AuctionBuyingTests
{
    [Fact]
    public void Criteria_use_the_public_grade_odometer_and_only_observed_problems()
    {
        var defect = new CarDefect("rough_engine", false);
        var car = new Car(1, "model", 1980, 135_000, 20, "paint", [defect]);
        var lot = new AuctionLot(2, car.Id, 3.5, [], 500);
        var rule = new AuctionBuyingRule(true, 8, 35_000, 3.5, true, true);
        Assert.Null(rule.Block(lot, car, 1988, beforeInspection: true));
        Assert.NotNull(rule.Block(lot, car, 1988));
        lot.Inspected = true;
        Assert.Null(rule.Block(lot, car, 1988));
        Assert.NotNull(rule.Block(lot, car, 1989));
        Assert.NotNull((rule with { MaxMiles = 34_999 }).Block(lot, car, 1988));
        Assert.NotNull((rule with { MinGrade = 4 }).Block(lot, car, 1988));
        car.MutableObservedSymptoms.Add("noise");
        Assert.NotNull(rule.Block(lot, car, 1988));
        car.MutableObservedSymptoms.Clear();
        defect.Known = true;
        Assert.NotNull(rule.Block(lot, car, 1988));
        Assert.Null((rule with { Enabled = false }).Block(lot, car, 2000));
    }

    [Fact]
    public void A_prepared_batch_rechecks_the_rule_and_only_bids_on_inspected_lots()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 3);
        var lots = sim.State.Auction.Lots.Take(2).ToArray();
        var batch = new PlaceBidsCommand(lots.Select(l => l.Id).ToArray(), 10, MaxCars: 1);
        var car = sim.FindAnyCar(lots[0].CarId)!;
        Assert.Null(batch.Quote(sim, lots[0], car).Block);
        Assert.True(new SetAuctionBuyingRuleCommand(new(true, RequireInspection: true)).Execute(sim).Succeeded);
        Assert.NotNull(batch.Quote(sim, lots[0], car).Block);
        Assert.True(new InspectLotCommand(lots[1].Id).Execute(sim).Succeeded);
        Assert.True(batch.Execute(sim).Succeeded);
        Assert.Equal(LotStatus.Open, lots[0].Status);
        Assert.Equal(LotStatus.Won, lots[1].Status);
        Assert.True(new PlaceBidCommand(lots[0].Id, lots[0].RivalTopBid + 100).Execute(sim).Succeeded);
    }

    [Fact]
    public void Batch_filters_persist_per_career_and_older_careers_keep_unrestricted_bidding()
    {
        var sim = TestContent.NewGame();
        var rule = new AuctionBuyingRule(true, 12, 85_000, 2.5, true, true);
        Assert.True(new SetAuctionBuyingRuleCommand(rule).Execute(sim).Succeeded);
        foreach (var bad in new[] { rule with { MinGrade = 1.1 }, rule with { MinGrade = double.NaN },
                     rule with { MaxMiles = -1 }, rule with { MaxAge = 151 } })
            Assert.False(new SetAuctionBuyingRuleCommand(bad).Execute(sim).Succeeded);
        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        var node = JsonNode.Parse(SaveSerializer.Serialize(save))!;
        AuctionBuyingRule Load() => Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(node.ToJsonString())).State.Rules.AuctionBuying;
        Assert.Equal(rule, Load());
        node["rules"]!["auctionBuying"]!["minGrade"] = 7;
        Assert.False(Load().Enabled);
        node["version"] = 43;
        node["rules"]!.AsObject().Remove("auctionBuying");
        Assert.Equal(new AuctionBuyingRule(), Load());
    }
}
