using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Buy current-year factory stock using the car loan, with delivery charged in cash.</summary>
public sealed record OrderNewCarCommand(string SpecId) : ISimCommand
{
    public const long DeliveryFee = 150;
    public static long Invoice(Catalog.ModelYearSpec spec) => MarketGuide.RoundTo(spec.Msrp * .88, 25);
    public CommandResult Execute(Simulation sim)
    {
        if (!sim.CanOrderNewCars) return CommandResult.Fail("Factory stock is available in the mixed and flagship dealership scenarios, or sandbox.");
        if (sim.State.Rules.Bankrupt) return CommandResult.Fail("The bank has stopped lending for cars.");
        var spec = sim.State.Catalog.FindSpec(SpecId);
        if (spec is null || spec.Year != sim.Clock.CurrentDate.Year || sim.State.Catalog.FindManufacturer(spec.ManufacturerId)?.DefunctYear <= spec.Year)
            return CommandResult.Fail("That car is not in the current factory lineup.");
        long cost = Invoice(spec);
        if (!sim.State.Rules.Sandbox && cost > sim.Ledger.FloorplanAvailable) return CommandResult.Fail($"You need ${cost:N0} available on the car loan.");
        if (!sim.CanAfford(DeliveryFee)) return CommandResult.Fail($"You need ${DeliveryFee} cash for delivery.");
        if (sim.BestFreeStall() is null) return CommandResult.Fail("Build or free a parking space before ordering another car.");
        var car = CarFactory.CreateNew(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), spec);
        sim.Pay(LedgerCategory.AuctionFees, DeliveryFee, "Factory delivery: " + sim.Describe(car));
        sim.AcquireCar(car, cost, "factory delivery", DeliveryFee);
        sim.SetSticker(car, spec.Msrp);
        return CommandResult.Ok;
    }
}
