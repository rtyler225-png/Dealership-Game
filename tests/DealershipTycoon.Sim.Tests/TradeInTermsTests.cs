using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class TradeInTermsTests
{
    /// <summary>Runs demo stores with the terms already set until a salesperson opens a deal that comes with a trade-in.</summary>
    private static (Simulation Sim, Deal Deal) RunUntilTradeInDeal(SetTradeInTermsCommand terms)
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var sim = TestContent.NewGame(seed);
            DemoSetup.Build(sim);
            sim.ProcessCommands();
            Assert.True(terms.Execute(sim).Succeeded);
            for (int i = 0; i < SimTime.TicksPerDay * 2; i++)
            {
                sim.Tick();
                sim.DrainEvents([]);
                if (sim.OpenDeals.FirstOrDefault(d => d.HasTradeIn) is { } deal)
                {
                    return (sim, deal);
                }
            }
        }

        throw new InvalidOperationException("No trade-in deal in 40 stores.");
    }

    [Fact]
    public void The_offer_percentage_sets_the_trade_allowance()
    {
        var (_, low) = RunUntilTradeInDeal(new SetTradeInTermsCommand(70, 0, 0, false));
        var (_, high) = RunUntilTradeInDeal(new SetTradeInTermsCommand(105, 0, 0, false));
        Assert.InRange(low.TradeInAllowance / (double)low.TradeInAcv, 0.65, 0.76);
        Assert.InRange(high.TradeInAllowance / (double)high.TradeInAcv, 1.0, 1.1);
    }

    [Theory]
    [InlineData(75, false, false, true)]
    [InlineData(49, false, false, false)]
    [InlineData(75, true, false, true)]
    [InlineData(75, true, true, false)]
    public void Accepted_trades_go_on_sale_only_when_they_pass_arrival_checks(int condition, bool knownProblem, bool holdKnownProblems, bool forSale)
    {
        var (sim, deal) = RunUntilTradeInDeal(new SetTradeInTermsCommand(93, 0, 0, false));
        Assert.Equal(TradeInPlan.Keep, deal.TradeInPlan);
        Assert.True(new SetArrivalStandardCommand(50, holdKnownProblems).Execute(sim).Succeeded);
        var trade = sim.FindAnyCar(deal.TradeInCarId)!;
        trade.Condition = condition;
        trade.MutableDefects.Clear();
        trade.MutableObservedSymptoms.Clear();
        if (knownProblem) trade.MutableDefects.Add(new CarDefect(sim.Content.Defects[0].Id, known: true));

        sim.TakeTradeIn(deal);
        Assert.Equal(forSale, sim.IsForSale(trade));
        Assert.Equal(!forSale, trade.HeldForStandard);
        Assert.DoesNotContain(trade.Id, sim.State.ReconQueue);

        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        var restored = loaded.FindCar(trade.Id)!;
        Assert.Equal(forSale, loaded.MeetsSaleStandard(restored));
        Assert.Equal(forSale, loaded.IsForSale(restored));
    }

    [Fact]
    public void A_trade_below_the_condition_floor_or_over_the_mileage_limit_is_turned_down()
    {
        var (_, byCondition) = RunUntilTradeInDeal(new SetTradeInTermsCommand(95, 100, 0, false));
        Assert.Equal(TradeInPlan.Decline, byCondition.TradeInPlan);
        var (_, byMiles) = RunUntilTradeInDeal(new SetTradeInTermsCommand(95, 0, 1, false));
        Assert.Equal(TradeInPlan.Decline, byMiles.TradeInPlan);
    }

    [Fact]
    public void Upside_down_trades_are_refused_only_when_asked()
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var sim = TestContent.NewGame(seed);
            DemoSetup.Build(sim);
            sim.ProcessCommands();
            Assert.True(new SetTradeInTermsCommand(95, 0, 0, true).Execute(sim).Succeeded);
            for (int i = 0; i < SimTime.TicksPerDay * 2; i++)
            {
                sim.Tick();
                sim.DrainEvents([]);
                foreach (var deal in sim.OpenDeals.Where(d => d.HasTradeIn))
                {
                    Assert.Equal(deal.TradeUpsideDown, deal.TradeInPlan == TradeInPlan.Decline);
                }
            }
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10_001)]
    public void Impossible_terms_are_refused(int percent)
    {
        var sim = TestContent.NewGame(3);
        Assert.False(new SetTradeInTermsCommand(percent, 0, 0, false).Execute(sim).Succeeded);
        Assert.True(new SetTradeInTermsCommand(0, 0, 0, false).Execute(sim).Succeeded);
        Assert.True(new SetTradeInTermsCommand(250, 0, 0, false).Execute(sim).Succeeded);
    }

    [Fact]
    public void Trade_in_terms_survive_saving()
    {
        var sim = TestContent.NewGame(3);
        Assert.True(new SetTradeInTermsCommand(93, 40, 120_000, true).Execute(sim).Succeeded);
        var rules = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave()))).State.Rules;
        Assert.Equal(93, rules.TradeInOfferPercent);
        Assert.Equal(40, rules.TradeInMinCondition);
        Assert.Equal(120_000, rules.TradeInMaxMiles);
        Assert.True(rules.RefuseUpsideDownTradeIns);
    }

    [Fact]
    public void Version_29_save_with_old_default_trade_in_plan_loads_cleanly()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        Assert.True(new SetTradeInTermsCommand(93, 40, 120_000, true).Execute(sim).Succeeded);
        var saved = sim.CreateSave();
        string json = SaveSerializer.Serialize(saved)
            .Replace($"\"version\":{SaveData.CurrentVersion}", "\"version\":29", StringComparison.Ordinal)
            .Replace("\"tradeInOfferPercent\":93", "\"defaultTradeInPlan\":\"KeepAndRecon\",\"tradeInOfferPercent\":93", StringComparison.Ordinal);

        Assert.Contains("\"defaultTradeInPlan\":\"KeepAndRecon\"", json);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(json));
        Assert.Equal(93, loaded.State.Rules.TradeInOfferPercent);
        Assert.Equal(sim.Cars.Count, loaded.Cars.Count);
        Assert.All(loaded.Cars.Values, car => Assert.False(car.IsTradeIn));
    }
}
