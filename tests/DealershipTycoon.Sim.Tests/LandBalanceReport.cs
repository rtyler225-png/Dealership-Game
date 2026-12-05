using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.People;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

public class LandBalanceReport(ITestOutputHelper output)
{
    /// <summary>Buying ground has to be a real purchase, but one that a couple of sales from the new space pays back.</summary>
    [Fact]
    public void A_space_on_bought_land_costs_less_than_two_typical_sales_earn()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 3);
        var events = new List<SimEvent>();
        for (int tick = 0; tick < SimTime.TicksPerDay * 16; tick++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }

        var sales = events.OfType<CarSold>().ToList();
        double gross = sales.Average(s => (double)s.Profit);

        var lot = sim.World.LotBounds;
        long cash = sim.Ledger.Cash;
        int spaces = lot.Height / BuildRules.StallWidth;
        InventoryTests.Run(sim, new BuyLandCommand(LandSide.East));
        long land = cash - sim.Ledger.Cash;
        InventoryTests.Run(sim, new PaintFloorCommand(0, new TileRect(lot.Right, lot.Y, 8, lot.Height), "asphalt"));
        for (int i = 0; i < spaces; i++)
        {
            InventoryTests.Run(sim, new PlaceStallCommand(0, new TileCoord(lot.Right + 2, lot.Y + 3 * i), GridRotation.R90));
        }

        long spent = cash - sim.Ledger.Cash;
        output.WriteLine($"East strip: ${land:N0} of land, ${spent:N0} with paving and {spaces} spaces, ${spent / spaces:N0} a space; "
            + $"{sales.Count} sales in 16 days earned ${gross:N0} each");

        var added = sim.World.Ground.Stalls.Where(s => s.Rect.X >= lot.Right).ToList();
        Assert.Equal(spaces, added.Count);
        Assert.All(added, s => Assert.NotNull(sim.NavOn(0).FindPath(sim.World.VehicleExit, new TileCoord((int)s.Center.X, (int)s.Center.Y), NavMode.Drive)));
        Assert.InRange(spent / (double)spaces, gross * 0.1, gross * 2);
    }
}
