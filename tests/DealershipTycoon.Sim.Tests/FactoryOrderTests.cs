using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class FactoryOrderTests
{
    [Fact]
    public void Regional_factory_delivery_fees_are_separate_from_auction_fees_in_new_and_existing_saves()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "regional_late", seed: 17);
        var spec = sim.CurrentFactoryLineup().First();
        var units = new Dictionary<string, int> { [spec.Id] = 2 };
        var quote = PlaceFactoryOrderCommand.Quote(sim, units);
        long openingCash = sim.Ledger.Cash;
        long openingDebt = sim.Ledger.FloorplanBalance;
        var openingDeliveries = sim.Ledger.Entries.Where(entry => entry.Category == LedgerCategory.FactoryDelivery).ToArray();
        long totalDeliveryFees = quote.Delivery - openingDeliveries.Sum(entry => entry.Amount);

        Assert.True(new PlaceFactoryOrderCommand(units, quote.Invoice).Execute(sim).Succeeded);
        Assert.Equal(openingCash - quote.Delivery, sim.Ledger.Cash);
        Assert.Equal(openingDebt + quote.Invoice, sim.Ledger.FloorplanBalance);
        const long auctionFee = 75;
        sim.Pay(LedgerCategory.AuctionFees, auctionFee, "Inspection: auction car");

        var saved = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, saved.Version);
        var legacyEntries = saved.Ledger.Entries.Select(entry => entry.Category == nameof(LedgerCategory.FactoryDelivery)
            ? entry with { Category = nameof(LedgerCategory.AuctionFees) }
            : entry).ToArray();
        Assert.Equal(openingDeliveries.Length + 2, legacyEntries.Count(entry => entry.Category == nameof(LedgerCategory.AuctionFees)
            && entry.Memo.StartsWith("Factory delivery: ", StringComparison.Ordinal)));
        var legacy = saved with { Ledger = saved.Ledger with { Entries = legacyEntries } };

        foreach (var state in new[] { sim, Simulation.FromSave(TestContent.Database, saved), Simulation.FromSave(TestContent.Database, legacy) })
        {
            Assert.Equal(sim.Ledger.Cash, state.Ledger.Cash);
            Assert.Equal(sim.Ledger.FloorplanBalance, state.Ledger.FloorplanBalance);
            var sheet = DealershipAnalytics.BuildMonthlySpreadsheet(state, cashLedgerMode: true);
            Assert.Equal(-totalDeliveryFees, Assert.Single(sheet.Rows, row => row.Label == "Factory delivery fees").Total);
            Assert.Equal(-auctionFee, Assert.Single(sheet.Rows, row => row.Label == "Auction fees").Total);
            var expenses = DealershipAnalytics.BuildExpenseBreakdown(state);
            Assert.Equal(totalDeliveryFees, Assert.Single(expenses, slice => slice.ColorKey == "factory_delivery").Amount);
            Assert.Equal(auctionFee, Assert.Single(expenses, slice => slice.ColorKey == "other").Amount);
        }
    }

    [Fact]
    public void One_order_buys_multiple_trims_and_finances_the_quoted_invoice()
    {
        var sim = TestContent.NewGame(21);
        sim.State.Rules.Sandbox = true;
        InventoryTests.AddStalls(sim, 3);
        sim.State.Rules.Sandbox = false;
        var specs = sim.CurrentFactoryLineup().GroupBy(s => s.ManufacturerId).First(g => g.Count() >= 2).Take(2).ToArray();
        Assert.False(sim.CanOrderNewCars);
        Assert.True(new SignFranchiseCommand(specs[0].ManufacturerId).Execute(sim).Succeeded);
        var units = new Dictionary<string, int> { [specs[0].Id] = 2, [specs[1].Id] = 1 };
        var quote = PlaceFactoryOrderCommand.Quote(sim, units);
        long loan = sim.Ledger.FloorplanBalance;
        long cash = sim.Ledger.Cash;
        long independentInvoice = 2 * OrderNewCarCommand.Invoice(specs[0]) + OrderNewCarCommand.Invoice(specs[1]);

        Assert.Null(quote.BlockedReason);
        Assert.InRange((independentInvoice - quote.Invoice) / (double)independentInvoice, .036, .044);
        var events = InventoryTests.Run(sim, new PlaceFactoryOrderCommand(units, quote.Invoice));
        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Equal(3, Assert.Single(events.OfType<BulkActionFinished>()).Done);
        Assert.Equal(2, sim.Cars.Values.Count(c => c.ModelYearSpecId == specs[0].Id));
        Assert.Single(sim.Cars.Values, c => c.ModelYearSpecId == specs[1].Id);
        Assert.All(sim.Cars.Values, c => Assert.True(c.IsFactoryNew && c.StallId > 0));
        Assert.Equal(loan + quote.Invoice, sim.Ledger.FloorplanBalance);
        Assert.Equal(cash - 3 * OrderNewCarCommand.DeliveryFee, sim.Ledger.Cash);
    }

    [Theory]
    [InlineData("parking")]
    [InlineData("credit")]
    [InlineData("delivery")]
    [InlineData("price")]
    [InlineData("trim")]
    public void A_blocked_order_delivers_nothing_and_consumes_no_randomness(string shortage)
    {
        var sim = TestContent.NewGame(23);
        var spec = sim.CurrentFactoryLineup().First();
        Assert.True(new SignFranchiseCommand(spec.ManufacturerId).Execute(sim).Succeeded);
        InventoryTests.AddStalls(sim, shortage == "parking" ? 1 : 2);
        var units = new Dictionary<string, int> { [spec.Id] = 2 };
        var quote = PlaceFactoryOrderCommand.Quote(sim, units);
        if (shortage == "credit") sim.Ledger.FloorplanLimit = quote.Invoice - 1;
        if (shortage == "delivery") sim.Pay(LedgerCategory.Other, sim.Ledger.Cash - quote.Delivery + 1, "Test cash");
        if (shortage == "trim")
        {
            units[spec.Id] = 1;
            units["missing"] = 1;
        }

        long cash = sim.Ledger.Cash;
        long loan = sim.Ledger.FloorplanBalance;
        var rng = sim.State.Random.GetState();
        Assert.False(new PlaceFactoryOrderCommand(units, shortage == "price" ? quote.Invoice - 1 : long.MaxValue).Execute(sim).Succeeded);
        Assert.Empty(sim.Cars);
        Assert.Equal(loan, sim.Ledger.FloorplanBalance);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Equal(rng, sim.State.Random.GetState());
    }

    [Fact]
    public void Signed_brand_restricts_factory_orders_even_in_sandbox_and_survives_loading_until_expiry()
    {
        var sim = TestContent.NewGame(25);
        var specs = sim.CurrentFactoryLineup().DistinctBy(s => s.ManufacturerId).Take(2).ToArray();
        var (first, second) = (specs[0], specs[1]);
        Assert.True(new SignFranchiseCommand(first.ManufacturerId).Execute(sim).Succeeded);
        Assert.False(new SignFranchiseCommand(second.ManufacturerId).Execute(sim).Succeeded);
        Assert.False(new SignFranchiseCommand(first.ManufacturerId).Execute(sim).Succeeded);
        Assert.All(sim.CurrentFactoryLineup(), spec => Assert.Equal(first.ManufacturerId, spec.ManufacturerId));
        sim.State.Rules.Sandbox = true;
        Assert.Contains("only allows", new OrderNewCarCommand(second.Id).Execute(sim).Error);
        Assert.Contains("only allows", PlaceFactoryOrderCommand.Quote(sim, new Dictionary<string, int> { [second.Id] = 1 }).BlockedReason);
        Assert.NotEmpty(sim.State.AuctionCars);

        sim.State.Rules.Sandbox = false;
        var save = SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave()));
        int end = save.Rules.FranchiseEndsDay;
        Assert.Equal(sim.Today + Simulation.FranchiseYears * 12 * sim.Calendar.DaysPerMonth, end);
        var active = Simulation.FromSave(sim.Content, save with { Clock = save.Clock with { Tick = (long)end * SimTime.TicksPerDay - 1 } });
        var expired = Simulation.FromSave(sim.Content, save with { Clock = save.Clock with { Tick = (long)end * SimTime.TicksPerDay } });
        Assert.Equal(first.ManufacturerId, active.FranchiseMaker?.Id);
        Assert.Null(expired.FranchiseMaker);
        Assert.False(expired.CanOrderNewCars);
    }

    [Fact]
    public void Loading_a_version_25_save_preserves_independent_factory_access()
    {
        var sim = Simulation.NewGame(TestContent.Database, "crossroads_mid", 27);
        var old = JsonNode.Parse(SaveSerializer.Serialize(sim.CreateSave()))!.AsObject();
        old["version"] = 25;
        old["rules"]!.AsObject().Remove("franchiseMakerId");
        old["rules"]!.AsObject().Remove("franchiseEndsDay");
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(old.ToJsonString()));
        Assert.Null(loaded.FranchiseMaker);
        Assert.True(loaded.CanOrderNewCars);
        Assert.Equal(sim.CurrentFactoryLineup().Select(s => s.Id), loaded.CurrentFactoryLineup().Select(s => s.Id));
    }

    [Fact]
    public void Bulk_factory_order_above_twenty_cars_succeeds_when_parking_and_credit_allow()
    {
        var sim = TestContent.NewGame(29);
        sim.State.Rules.Sandbox = true;
        InventoryTests.Run(sim, new PaintFloorCommand(0, new TileRect(10, 20, 40, 16), "asphalt"));
        InventoryTests.AddStalls(sim, 12);
        for (int i = 0; i < 12; i++)
        {
            var e = InventoryTests.Run(sim, new PlaceStallCommand(0, new TileCoord(10 + i * 3, 21), GridRotation.R0));
            Assert.Empty(e.OfType<CommandRejected>());
        }
        var specs = sim.CurrentFactoryLineup().Take(3).ToArray();
        Assert.Equal(3, specs.Length);

        var units = new Dictionary<string, int>
        {
            [specs[0].Id] = 10,
            [specs[1].Id] = 8,
            [specs[2].Id] = 6,
        };
        var quote = PlaceFactoryOrderCommand.Quote(sim, units);
        Assert.Null(quote.BlockedReason);
        Assert.Equal(24, quote.Cars);

        var events = InventoryTests.Run(sim, new PlaceFactoryOrderCommand(units, quote.Invoice));
        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Equal(24, Assert.Single(events.OfType<BulkActionFinished>()).Done);
        Assert.Equal(24, sim.Cars.Count);
        Assert.All(sim.Cars.Values, c => Assert.True(c.IsFactoryNew));
    }
}
