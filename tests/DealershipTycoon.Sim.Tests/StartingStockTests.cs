using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Every starting lot has something for each kind of shopper to buy.</summary>
public class StartingStockTests
{
    [Theory]
    [InlineData("used_lot_1985")]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Each_body_style_has_a_car_on_sale_that_a_typical_shopper_can_pay_for(string scenario)
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var sim = PlayableScenarios.Create(TestContent.Database, scenario, seed);
            foreach (var body in TestContent.Database.BodyTypes)
            {
                Assert.Contains(sim.Cars.Values, c => c.Status == CarStatus.OnStall && sim.IsForSale(c)
                    && sim.GetModelInfo(c.ModelId).BodyType == body.Id
                    && c.StickerPrice <= sim.TypicalBuyerBudget * 1.1);
            }
        }
    }

    [Fact]
    public void A_new_career_starts_with_three_cars_on_loan_and_the_list_begins_at_selling_one()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "used_lot_1985", 3);

        Assert.Equal(3, sim.Cars.Count);
        Assert.Equal(sim.Cars.Values.Sum(c => c.FloorplanOwed), sim.Ledger.FloorplanBalance);
        Assert.True(sim.IsGoalDone(Goals.BuyThree));
        Assert.False(sim.IsGoalDone(Goals.SellForProfit));
    }
}
