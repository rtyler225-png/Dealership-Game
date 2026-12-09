using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class LoggingTelemetryTests
{
    [Fact]
    public void Bulk_commands_and_events_format_cleanly_without_raw_clr_collection_names()
    {
        var factoryCmd = new PlaceFactoryOrderCommand(
            new Dictionary<string, int> { ["spec_a"] = 4, ["spec_b"] = 3 }, 120_000);
        var inspectCmd = new InspectLotsCommand([10, 11, 12, 13, 14, 15, 16, 17]);
        var saleCmd = new PutCarsOnSaleCommand([101, 102]);
        var bulkEvent = new BulkActionFinished(5400, BulkAction.Bid, 3,
            [new BulkSkip(1, "No credit"), new BulkSkip(2, "No credit"), new BulkSkip(3, "No parking")]);

        string fText = SimLogFormatter.FormatCommand(factoryCmd);
        string iText = SimLogFormatter.FormatCommand(inspectCmd);
        string sText = SimLogFormatter.FormatCommand(saleCmd);
        string eText = SimLogFormatter.FormatEvent(bulkEvent);

        Assert.DoesNotContain("System.Collections", fText);
        Assert.DoesNotContain("System.Collections", iText);
        Assert.DoesNotContain("System.Int32[]", sText);
        Assert.DoesNotContain("System.Collections", eText);
        Assert.Contains("Trims = 2", fText);
        Assert.Contains("TotalUnits = 7", fText);
        Assert.Contains("Count = 8", iText);
        Assert.Contains("+2 more", iText);
        Assert.Contains("Count = 2", sText);
        Assert.Contains("No credit x2", eText);
        Assert.Contains("No parking x1", eText);
    }

    [Fact]
    public void Multi_day_run_emits_economy_funnel_loans_city_policy_diag_and_staff_walk_logs()
    {
        var sim = TestContent.NewGame(31);
        DemoSetup.Build(sim);
        InventoryTests.Run(sim,
            new SetArrivalStandardCommand(95, true),
            new SetLendingPolicyCommand(true, CreditGrade.Fair, 15),
            new BuyCarCommandForTest(90)); // Ensure HoldIfBelowStandard logs a Diag entry cleanly too.

        // Advance 2 full days past midnight so daily telemetry & end-of-day [needs] fire.
        for (int t = 0; t < SimTime.TicksPerDay * 2 + 5; t++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        var entries = sim.Log.Recent();
        Assert.Contains(entries, e => e.Category == SimLog.Categories.Day);
        Assert.Contains(entries, e => e.Category == SimLog.Categories.Economy && e.Text.Contains("Floorplan=") && e.Text.Contains("In=[") && e.Text.Contains("Out=["));
        Assert.Contains(entries, e => e.Category == SimLog.Categories.Funnel && e.Text.Contains("Arrivals=") && e.Text.Contains("Stock="));
        Assert.Contains(entries, e => e.Category == SimLog.Categories.Loans && e.Text.Contains("Apr="));
        Assert.Contains(entries, e => e.Category == SimLog.Categories.City && e.Text.Contains("RoadTraffic="));
        Assert.Contains(entries, e => e.Category == SimLog.Categories.Policy && e.Text.Contains("SetLendingPolicyCommand"));
        Assert.Contains(entries, e => e.Category == SimLog.Categories.Diag && e.Text.Contains("HoldOffSale"));
        Assert.Contains(entries, e => e.Category == SimLog.Categories.Needs && e.Text.Contains("Walks:") && e.Text.Contains("idle"));
    }

    [Fact]
    public void Disabling_log_emits_zero_entries_and_preserves_exact_determinism()
    {
        var withLog = TestContent.NewGame(42);
        var noLog = TestContent.NewGame(42);
        noLog.Log.Enabled = false;
        long beforeDisable = noLog.Log.TotalWritten;

        DemoSetup.Build(withLog);
        DemoSetup.Build(noLog);

        for (int t = 0; t < SimTime.TicksPerDay * 2; t++)
        {
            withLog.Tick();
            withLog.DrainEvents([]);
            noLog.Tick();
            noLog.DrainEvents([]);
        }

        Assert.True(withLog.Log.TotalWritten > beforeDisable);
        Assert.Equal(beforeDisable, noLog.Log.TotalWritten);
        Assert.Equal(
            SaveSerializer.Serialize(withLog.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }),
            SaveSerializer.Serialize(noLog.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
    }

    private sealed record BuyCarCommandForTest(int MinCondHold) : ISimCommand
    {
        public CommandResult Execute(Simulation sim)
        {
            var spec = sim.CurrentFactoryLineup().First();
            var car = new Car(sim.State.NewId(), spec.ModelId, spec.Year, 80_000, MinCondHold - 10, "red", []);
            sim.State.MutableCars.Add(car.Id, car);
            sim.HoldIfBelowStandard(car);
            return CommandResult.Ok;
        }
    }
}
