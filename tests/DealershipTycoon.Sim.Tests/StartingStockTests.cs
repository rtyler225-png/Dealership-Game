using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Starting lots have something for the shoppers who walk in.</summary>
public class StartingStockTests
{
    [Theory]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Premade_lots_have_every_kind_of_car_on_sale(string scenario)
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var sim = PlayableScenarios.Create(TestContent.Database, scenario, seed);
            foreach (string demographic in Demographics.All)
            {
                Assert.Contains(sim.Cars.Values, c => OnSale(sim, c) && sim.Guide.SegmentIdFor(c) == demographic);
            }
        }
    }

    /// <summary>The cars most shoppers come for are there at a price a typical walk-in can pay.</summary>
    [Theory]
    [InlineData("used_lot_1985")]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void The_three_most_wanted_kinds_start_affordable(string scenario)
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var sim = PlayableScenarios.Create(TestContent.Database, scenario, seed);
            foreach (string demographic in new[] { Demographics.Commuter, Demographics.Family, Demographics.Utility })
            {
                Assert.Contains(sim.Cars.Values, c => OnSale(sim, c) && sim.Guide.SegmentIdFor(c) == demographic
                    && c.StickerPrice <= sim.TypicalBuyerBudget * 1.1);
            }
        }
    }

    private static bool OnSale(Simulation sim, Car car) => car.Status == CarStatus.OnStall && sim.IsForSale(car);

    [Fact]
    public void A_new_career_starts_with_three_cars_on_loan_and_the_list_begins_at_selling_one()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "used_lot_1985", 3);

        Assert.Equal(3, sim.Cars.Count);
        Assert.Equal(sim.Cars.Values.Sum(c => c.FloorplanOwed), sim.Ledger.FloorplanBalance);
        Assert.Empty(sim.State.CompletedGoals);
        Assert.Equal(Goals.CheckStock, Goals.All[0]);
        Assert.Equal(Goals.SellForProfit, Goals.All[1]);
        Goals.Check(sim);
        Assert.Empty(sim.State.CompletedGoals);
    }
}
