using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class PartsReplenishmentTests
{
    private static Simulation Store() => PlayableScenarios.Create(TestContent.Database, "regional_late", 17);

    [Fact]
    public void Rechecks_prices_budget_cash_and_capacity_before_ordering()
    {
        var sim = Store();
        var targets = new Dictionary<string, int> { ["brakes"] = 10 };
        long price = OrderPartsStockCommand.UnitPrice(sim, sim.Content.PartCategories.Get("brakes"));
        long cash = sim.Ledger.Cash;
        var rule = new PartsReplenishment(true, price * 3, cash - price * 2, targets);
        Assert.False(sim.State.Rules.PartsRestock.Enabled);
        Assert.Equal(2, rule.Preview(sim).Order["brakes"]);
        Assert.Equal(3, (rule with { CashReserve = 0 }).Preview(sim).Order["brakes"]);
        Assert.Equal(0, sim.PartsMarket.TotalStockUnits);
        sim.PartsMarket.MutableCategories["brakes"].PriceIndex *= 1.6;
        rule.Run(sim);
        Assert.Equal(1, sim.PartsMarket.StockCount("brakes"));
        Assert.InRange(sim.Ledger.Cash, rule.CashReserve, cash - 1);
        Assert.Empty(rule.Preview(sim).Order);
        sim.PartsMarket.MutableStockUnits["engine"] = PartsMarketState.PartsCapacity(sim) - 1;
        Assert.Empty((rule with { CashReserve = 0 }).Preview(sim).Order);
    }

    [Fact]
    public void Saved_rule_fills_only_deficits_at_midnight_and_logs_one_purchase()
    {
        var sim = Store();
        var targets = new Dictionary<string, int> { ["engine"] = 2, ["brakes"] = 3 };
        var rule = new PartsReplenishment(true, 10000, 0, targets);
        Assert.True(new SetPartsReplenishmentCommand(rule).Execute(sim).Succeeded);
        targets.Clear();
        Assert.Equal(2, sim.State.Rules.PartsRestock.Targets.Count);
        Assert.True(new BuyPartsStockCommand("engine", 1).Execute(sim).Succeeded);
        var json = JsonNode.Parse(SaveSerializer.Serialize(sim.CreateSave()))!;
        Simulation Load() => Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(json.ToJsonString()));
        var loaded = Load();
        var events = new List<SimEvent>();
        for (int i = 0; i < SimTime.TicksPerDay * 2; i++)
        {
            loaded.Tick();
            loaded.DrainEvents(events);
        }
        Assert.Equal(2, loaded.PartsMarket.StockCount("engine"));
        Assert.Equal(3, loaded.PartsMarket.StockCount("brakes"));
        Assert.Single(events.OfType<PartsStockOrderPlaced>(), e => e.Automatic && e.Units == 4);
        Assert.Single(loaded.State.WorldHistory, e => e.Headline.StartsWith("Automatic parts order"));
        json["rules"]!["partsRestock"]!["dailyBudget"] = -1;
        Assert.False(Load().State.Rules.PartsRestock.Enabled);
        json["version"] = 45;
        json["rules"]!.AsObject().Remove("partsRestock");
        Assert.False(Load().State.Rules.PartsRestock.Enabled);
    }

    [Fact]
    public void Last_space_goes_to_the_lowest_stock_that_fits_the_budget()
    {
        var sim = Store();
        var prices = sim.Content.PartCategories.Select(c => (c.Id, Price: OrderPartsStockCommand.UnitPrice(sim, c)))
            .OrderBy(c => c.Price).ToArray();
        var cheap = prices.First();
        var expensive = prices.Last();
        Assert.True(cheap.Price < expensive.Price);
        int capacity = PartsMarketState.PartsCapacity(sim);
        sim.PartsMarket.MutableStockUnits[cheap.Id] = capacity - 1;
        var targets = new Dictionary<string, int> { [cheap.Id] = capacity, [expensive.Id] = 2 };
        var rule = new PartsReplenishment(true, expensive.Price, 0, targets);
        Assert.Equal(expensive.Id, Assert.Single(rule.Preview(sim).Order).Key);
        rule = rule with { DailyBudget = cheap.Price };
        Assert.Equal(cheap.Id, Assert.Single(rule.Preview(sim).Order).Key);
        rule.Run(sim);
        Assert.Equal(capacity, sim.PartsMarket.TotalStockUnits);
        Assert.Empty(rule.Preview(sim).Order);
    }

    [Fact]
    public void Usage_tracks_peak_and_longest_shortage_for_seven_days_and_migrates()
    {
        var sim = Store();
        var market = sim.PartsMarket;
        int day = sim.Today;
        market.RecordRequest(day, "engine", 2);
        market.RecordRequest(day, "engine", 3);
        market.RecordRequest(day + 1, "engine", 0);
        market.RecordRequest(day + 1, "brakes", 1);
        Assert.Equal(new KitUsage(3, 2, 0, 2, 3), market.RecentUsage("engine", day + 6));
        Assert.Equal(new KitUsage(1, 0, 0, 1, 0), market.RecentUsage("engine", day + 7));
        Assert.Equal(3, market.Activity.Count);
        var json = JsonNode.Parse(SaveSerializer.Serialize(sim.CreateSave()))!;
        json["version"] = 46;
        json["extra"]!["partsMarket"]!.AsObject().Remove("activity");
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(json.ToJsonString()));
        Assert.Empty(loaded.PartsMarket.Activity);
        market.PruneActivity(day + 8);
        Assert.Empty(market.Activity);
    }

    [Fact]
    public void Batch_targets_preview_without_spending_preserve_limits_and_skip_missing_history()
    {
        var sim = Store();
        var cash = sim.Ledger.Cash;
        var rule = new PartsReplenishment(false, 850, 3000,
            new Dictionary<string, int> { ["engine"] = 2, ["brakes"] = 3, ["transmission"] = 5 });
        Assert.True(new SetPartsReplenishmentCommand(rule).Execute(sim).Succeeded);
        string[] selected = ["engine", "brakes"];
        sim.PartsMarket.RecordRequest(sim.Today, "engine", 2);
        var peaks = rule.WithTargets(sim, selected, null);
        Assert.Equal(1, peaks.Targets["engine"]);
        Assert.Equal(3, peaks.Targets["brakes"]);
        Assert.Equal(5, peaks.Targets["transmission"]);
        var fixedTargets = rule.WithTargets(sim, selected, 4);
        Assert.All(selected, id => Assert.Equal(4, fixedTargets.Targets[id]));
        Assert.Equal(2, sim.State.Rules.PartsRestock.Targets["engine"]);
        Assert.Equal(3, sim.State.Rules.PartsRestock.Targets["brakes"]);
        Assert.True(new SetPartsReplenishmentCommand(fixedTargets).Execute(sim).Succeeded);
        var cleared = fixedTargets.WithTargets(sim, selected, 0);
        Assert.Equal("transmission", Assert.Single(cleared.Targets).Key);
        Assert.Equal(850, cleared.DailyBudget);
        Assert.Equal(3000, cleared.CashReserve);
        Assert.False(sim.State.Rules.PartsRestock.Enabled);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Equal(0, sim.PartsMarket.TotalStockUnits);
        var enabled = fixedTargets with { Enabled = true };
        Assert.Same(enabled, enabled.WithTargets(sim, selected, 0));
    }

    [Fact]
    public void Invalid_or_disabled_rules_cannot_buy()
    {
        var sim = Store();
        var rule = new PartsReplenishment(false, 1000, 0, new Dictionary<string, int> { ["engine"] = 1 });
        foreach (var bad in new[] { rule with { DailyBudget = 0 }, rule with { CashReserve = -1 },
            rule with { Targets = new Dictionary<string, int> { ["bad"] = 1 } }, PartsReplenishment.Off with { Enabled = true } })
            Assert.False(new SetPartsReplenishmentCommand(bad).Execute(sim).Succeeded);
        Assert.True(new SetPartsReplenishmentCommand(rule).Execute(sim).Succeeded);
        sim.State.Rules.PartsRestock.Run(sim);
        Assert.Equal(0, sim.PartsMarket.TotalStockUnits);
    }
}
