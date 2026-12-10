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

    [Fact]
    public void Default_markup_policy_prices_new_arrivals_persists_in_save_and_logs_policy()
    {
        var sim = TestContent.NewGame(51);
        DemoSetup.Build(sim);
        InventoryTests.Run(sim, new SetDefaultMarkupCommand(0.25));

        var car = InventoryTests.BuyCar(sim);
        long expected = MarketGuide.StickerFor(sim.Guide.Retail(car), 0.25);
        Assert.Equal(expected, car.StickerPrice);
        Assert.Equal(0.25, sim.EffectiveDefaultMarkup, precision: 4);
        Assert.Contains(sim.Log.Recent(category: SimLog.Categories.Policy),
            e => e.Text.Contains("DefaultMarkup=+25%") && e.Text.Contains("SetDefaultMarkupCommand"));

        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(SaveData.CurrentVersion, sim.CreateSave().Version);
        Assert.Equal(0.25, loaded.EffectiveDefaultMarkup, precision: 4);
        Assert.Equal(expected, loaded.FindCar(car.Id)!.StickerPrice);
    }

    [Fact]
    public void High_reputation_sales_gain_uses_diminishing_returns_above_85_percent()
    {
        var sim = TestContent.NewGame(53);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        sim.State.Reputation = 0.80;
        var carA = sim.Cars.Values.First(c => !c.IsServiceVehicle);
        var buyerA = sim.AddPerson(People.PersonKind.Customer, new Grid.TileCoord(10, 10).Center);
        buyerA.Customer = new People.CustomerMind
        {
            Budget = 50_000,
            WantedDemographic = null,
            PatienceMinutes = 30,
            Haggle = People.HaggleStyle.Normal,
            CarsToBrowse = 2,
            Entrance = new Grid.TileCoord(10, 10),
        };
        sim.CompleteSale(buyerA, carA, carA.StickerPrice, 0);
        Assert.Equal(0.81, sim.State.Reputation, precision: 4);

        sim.State.Reputation = 0.90;
        var carB = sim.Cars.Values.First(c => !c.IsServiceVehicle && c.Id != carA.Id);
        var buyerB = sim.AddPerson(People.PersonKind.Customer, new Grid.TileCoord(10, 10).Center);
        buyerB.Customer = new People.CustomerMind
        {
            Budget = 50_000,
            WantedDemographic = null,
            PatienceMinutes = 30,
            Haggle = People.HaggleStyle.Normal,
            CarsToBrowse = 2,
            Entrance = new Grid.TileCoord(10, 10),
        };
        sim.CompleteSale(buyerB, carB, carB.StickerPrice, 0);
        Assert.Equal(0.903, sim.State.Reputation, precision: 4);
    }

    [Fact]
    public void Daily_economy_equity_includes_active_store_loan_receivables()
    {
        var sim = Building.PlayableScenarios.Create(TestContent.Database, "route9_early", 7);
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));

        var car = sim.Cars.Values.First(c => !c.IsServiceVehicle && sim.IsForSale(c));
        var buyer = sim.AddPerson(People.PersonKind.Customer, new Grid.TileCoord(10, 10).Center);
        buyer.Customer = new People.CustomerMind
        {
            Credit = CreditGrade.Fair,
            CreditScore = 590,
            CanPutDown = 20,
            Budget = 30_000,
            WantedDemographic = null,
            PatienceMinutes = 40,
            Haggle = People.HaggleStyle.Normal,
            CarsToBrowse = 2,
            Entrance = new Grid.TileCoord(10, 10),
        };
        sim.CompleteLoanSale(buyer, car, 0);

        long initialReceivable = sim.Loans.Where(l => l.Status is LoanStatus.Open or LoanStatus.Towing)
            .Sum(l => Math.Max(0, l.Financed - l.Collected));
        Assert.True(initialReceivable > 0);

        for (int t = 0; t < SimTime.TicksPerDay + 2; t++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        long midnightReceivable = sim.Loans.Where(l => l.Status is LoanStatus.Open or LoanStatus.Towing)
            .Sum(l => Math.Max(0, l.Financed - l.Collected));
        var econLine = sim.Log.Recent(category: SimLog.Categories.Economy).Last();
        long expectedEquity = sim.Ledger.Cash
            + sim.Cars.Values.Where(c => !c.IsServiceVehicle).Sum(c => sim.Guide.Wholesale(c))
            + midnightReceivable
            - sim.Ledger.FloorplanBalance
            - sim.State.BankLoans.Where(b => b.Status == BankLoanStatus.Active).Sum(b => b.RemainingBalance);
        Assert.Contains($"Equity={expectedEquity} ", econLine.Text);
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
