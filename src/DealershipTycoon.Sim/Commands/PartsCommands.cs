using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Stocks spare parts for a category inside the store's Parts Room to skip repair order lead times.</summary>
public sealed record BuyPartsStockCommand(string CategoryId, int Units) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (Units <= 0 || !sim.Content.PartCategories.TryGet(CategoryId, out var def))
        {
            return CommandResult.Fail("Unknown part category or invalid quantity.");
        }

        int capacity = PartsMarketState.PartsCapacity(sim);
        if (capacity <= 0)
        {
            return CommandResult.Fail("Build a Parts Room (enclosed room with a Parts Shelf) first.");
        }

        int currentTotal = sim.State.PartsMarket.TotalStockUnits;
        if (currentTotal + Units > capacity)
        {
            return CommandResult.Fail($"Parts Room full ({currentTotal}/{capacity} slots). Add another Parts Shelf.");
        }

        double priceMult = sim.State.PartsMarket.FindCategory(CategoryId)?.PriceIndex ?? 1.0;
        long totalCost = (long)Math.Round(def.StockUnitCost * priceMult) * Units;
        if (!sim.CanAfford(totalCost))
        {
            return CommandResult.Fail($"Need {totalCost:C0} cash to stock {Units} {def.Name} kit(s).");
        }

        sim.Pay(LedgerCategory.Recon, totalCost, $"Parts for stock: {Units}x {def.Name}");
        sim.State.PartsMarket.MutableStockUnits[CategoryId] = sim.State.PartsMarket.StockCount(CategoryId) + Units;
        return CommandResult.Ok;
    }
}

/// <summary>Sends a car off-site to a specialist sublet shop (body, transmission, machine, or tire/alignment).</summary>
public sealed record SubletCarCommand(int CarId, string ShopType) : ISimCommand
{
    public static readonly string[] ValidShops = ["body_shop", "transmission_shop", "machine_shop", "alignment_tire_shop"];

    public CommandResult Execute(Simulation sim)
    {
        if (!ValidShops.Contains(ShopType, StringComparer.Ordinal))
        {
            return CommandResult.Fail($"Unknown sublet shop '{ShopType}'.");
        }

        if (sim.FindCar(CarId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (car.Status is not (CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon))
        {
            return CommandResult.Fail("Wait until the car is parked before sending it to a specialist.");
        }

        long est = EstimateSubletCost(sim, car, ShopType);
        if (est <= 0)
        {
            return CommandResult.Fail("Nothing known to be wrong in that shop's area. Fix the car up first so your mechanic can find problems.");
        }

        if (!sim.CanAfford(est))
        {
            return CommandResult.Fail($"The specialist wants ${est:N0} up front.");
        }

        int days = SubletDays(ShopType);
        sim.ReleaseCarFromWork(car);
        if (car.StallId != 0 && sim.World.FindStall(car.StallId) is { } stall)
        {
            if (stall.CarId == car.Id) stall.CarId = 0;
            car.StallId = 0;
        }

        sim.Pay(LedgerCategory.Recon, est, $"Specialist ({ShopType.Replace('_', ' ')}): {sim.Describe(car)}");
        car.ReconSpent += est;
        car.ReconInspected = false;
        car.ActiveReconPlan = null;
        car.WaitingForPartsUntilDay = 0;
        car.SubletShopType = ShopType;
        car.SubletReturnDay = sim.Today + days;
        car.Status = CarStatus.Sublet;

        sim.Publish(new CarSubletStarted(sim.Clock.Tick, car.Id, ShopType, car.SubletReturnDay, est));
        return CommandResult.Ok;
    }

    /// <summary>
    /// The shop's up-front quote, built only from what the dealership knows: parts in the shop's area that are
    /// suspected or diagnosed, or verified as failing. Hidden faults never show up here (they would leak the
    /// hidden inspection state); the shop still finds and fixes them when the car comes back.
    /// </summary>
    public static long EstimateSubletCost(Simulation sim, Car car, string shopType)
    {
        long total = 0;
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var pid = (PartId)i;
            var part = car.Parts[i];
            if (!PartCategoryCatalog.MatchesSubletShop(pid, shopType) || !IsKnownProblem(sim, car, i, part))
            {
                continue;
            }

            var (itemCost, _, _) = DiagnosticEngine.EstimateItem(
                sim.Content,
                sim.State.Catalog,
                car,
                pid,
                RepairTier.Oem,
                sim.State.PartsMarket);
            total += (long)Math.Round(itemCost * 1.35);
        }

        return total;
    }

    /// <summary>Days the car spends off the lot at the given shop.</summary>
    public static int SubletDays(string shopType) => shopType == "body_shop" ? 3 : 2;

    private static bool IsKnownProblem(Simulation sim, Car car, int partIndex, PartState part)
    {
        // A known defect on the car's legacy defect list (e.g. "Bald tires") counts as a known problem for its part.
        if (sim.Content.VehicleParts[partIndex].LegacyDefectId is { } legacyId
            && car.KnownDefects.Any(d => string.Equals(d.DefectId, legacyId, StringComparison.Ordinal)))
        {
            return true;
        }

        return part.Knowledge switch
        {
            PartKnowledge.Suspected or PartKnowledge.Diagnosed => true,
            PartKnowledge.Verified => part.FaultState is PartFaultState.Failing or PartFaultState.Failed,
            _ => false,
        };
    }
}
