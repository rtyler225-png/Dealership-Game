using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Buy current-year factory stock using the car loan, with delivery charged in cash.</summary>
public sealed record OrderNewCarCommand(string SpecId) : ISimCommand
{
    public const long DeliveryFee = 150;
    public static long Invoice(ModelYearSpec spec) => MarketGuide.RoundTo(spec.Msrp * .88, 25);

    public static long FranchiseInvoice(ModelYearSpec spec) =>
        MarketGuide.RoundTo(Invoice(spec) * (100 - Simulation.FranchiseDiscountPercent) / 100.0, 25);

    public static long InvoiceFor(Simulation sim, ModelYearSpec spec) =>
        sim.FranchiseMaker?.Id == spec.ManufacturerId ? FranchiseInvoice(spec) : Invoice(spec);

    public CommandResult Execute(Simulation sim)
    {
        if (FindOrderable(sim, SpecId, out var spec) is { } blocked) return CommandResult.Fail(blocked);
        long cost = InvoiceFor(sim, spec!);
        if (!sim.State.Rules.Sandbox && cost > sim.Ledger.FloorplanAvailable) return CommandResult.Fail($"You need ${cost:N0} available on the car loan.");
        if (!sim.CanAfford(DeliveryFee)) return CommandResult.Fail($"You need ${DeliveryFee} cash for delivery.");
        if (sim.BestFreeStall() is null) return CommandResult.Fail("Build or free a parking space before ordering another car.");
        return Deliver(sim, spec!, cost);
    }

    internal static string? FindOrderable(Simulation sim, string id, out ModelYearSpec? spec)
    {
        spec = null;
        if (sim.State.Rules.Bankrupt) return "The bank has stopped lending for cars.";
        if (!sim.CanOrderNewCars) return "Sign a manufacturer franchise to order factory stock for this dealership.";
        spec = sim.State.Catalog.FindSpec(id);
        if (spec is null || !sim.IsCurrentFactorySpec(spec)) return "That car is not in the current factory lineup.";
        if (sim.FranchiseMaker is { } maker && maker.Id != spec.ManufacturerId)
            return $"Your franchise only allows factory orders from {maker.Name}.";
        return null;
    }

    internal static CommandResult Deliver(Simulation sim, ModelYearSpec spec, long cost)
    {
        var car = CarFactory.CreateNew(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), spec);
        sim.Pay(LedgerCategory.FactoryDelivery, DeliveryFee, "Factory delivery: " + sim.Describe(car));
        sim.AcquireCar(car, cost, "factory delivery", DeliveryFee);
        sim.SetSticker(car, spec.Msrp);
        return CommandResult.Ok;
    }
}

public sealed record SignFranchiseCommand(string MakerId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FranchiseSigningBlock(MakerId) is { } blocked) return CommandResult.Fail(blocked);
        sim.State.Rules.FranchiseMakerId = MakerId;
        sim.State.Rules.FranchiseEndsDay = sim.NewFranchiseEndsDay;
        return CommandResult.Ok;
    }
}
