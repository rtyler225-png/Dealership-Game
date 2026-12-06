using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Dev;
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
        var (_, low) = RunUntilTradeInDeal(new SetTradeInTermsCommand(TradeInPlan.Keep, 70, 0, 0, false));
        var (_, high) = RunUntilTradeInDeal(new SetTradeInTermsCommand(TradeInPlan.Keep, 105, 0, 0, false));
        Assert.InRange(low.TradeInAllowance / (double)low.TradeInAcv, 0.65, 0.76);
        Assert.InRange(high.TradeInAllowance / (double)high.TradeInAcv, 1.0, 1.1);
    }

    [Fact]
    public void An_accepted_trade_follows_the_default_handling()
    {
        var (_, deal) = RunUntilTradeInDeal(new SetTradeInTermsCommand(TradeInPlan.Wholesale, 95, 0, 0, false));
        Assert.Equal(TradeInPlan.Wholesale, deal.TradeInPlan);
    }

    [Fact]
    public void A_trade_below_the_condition_floor_or_over_the_mileage_limit_is_turned_down()
    {
        var (_, byCondition) = RunUntilTradeInDeal(new SetTradeInTermsCommand(TradeInPlan.Keep, 95, 100, 0, false));
        Assert.Equal(TradeInPlan.Decline, byCondition.TradeInPlan);
        var (_, byMiles) = RunUntilTradeInDeal(new SetTradeInTermsCommand(TradeInPlan.Keep, 95, 0, 1, false));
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
            Assert.True(new SetTradeInTermsCommand(TradeInPlan.Keep, 95, 0, 0, true).Execute(sim).Succeeded);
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
    [InlineData(TradeInPlan.Decline, 95)]
    [InlineData(TradeInPlan.Keep, 59)]
    [InlineData(TradeInPlan.Keep, 111)]
    public void Impossible_terms_are_refused(TradeInPlan plan, int percent)
    {
        var sim = TestContent.NewGame(3);
        Assert.False(new SetTradeInTermsCommand(plan, percent, 0, 0, false).Execute(sim).Succeeded);
    }

    [Fact]
    public void Trade_in_terms_survive_saving()
    {
        var sim = TestContent.NewGame(3);
        Assert.True(new SetTradeInTermsCommand(TradeInPlan.KeepAndRecon, 85, 40, 120_000, true).Execute(sim).Succeeded);
        var rules = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave()))).State.Rules;
        Assert.Equal(TradeInPlan.KeepAndRecon, rules.DefaultTradeInPlan);
        Assert.Equal(85, rules.TradeInOfferPercent);
        Assert.Equal(40, rules.TradeInMinCondition);
        Assert.Equal(120_000, rules.TradeInMaxMiles);
        Assert.True(rules.RefuseUpsideDownTradeIns);
    }
}
