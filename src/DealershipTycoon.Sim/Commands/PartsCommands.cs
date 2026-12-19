using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Commands;

public sealed record SetPartsReplenishmentCommand(PartsReplenishment Policy) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!Policy.Valid(sim.Content)) return CommandResult.Fail("Check parts targets, daily budget and cash reserve.");
        sim.State.Rules.PartsRestock = Policy.Snapshot();
        return CommandResult.Ok;
    }
}

/// <summary>Stocks spare parts for a category inside the store's Parts Room to skip repair order lead times.</summary>
public sealed record BuyPartsStockCommand(string CategoryId, int Units, long MaxCost = long.MaxValue) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var quantities = new Dictionary<string, int> { [CategoryId] = Units };
        var quote = OrderPartsStockCommand.Quote(sim, quantities);
        if (quote.BlockedReason is { } reason) return CommandResult.Fail(reason);
        if (quote.Cost > MaxCost) return CommandResult.Fail("Parts prices rose. Check the new price and try again.");

        OrderPartsStockCommand.Buy(sim, quantities, quote.Cost);
        return CommandResult.Ok;
    }
}

public sealed record PartsStockQuote(long Units, long Cost, int FreeSpaces, string? BlockedReason);

/// <summary>Buys a mixed stock order in one transaction at or below the total shown at checkout.</summary>
public sealed record OrderPartsStockCommand(IReadOnlyDictionary<string, int> Quantities, long MaxCost) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var quote = Quote(sim, Quantities);
        if (quote.BlockedReason is { } reason) return CommandResult.Fail(reason);
        if (quote.Cost > MaxCost) return CommandResult.Fail("Parts prices rose. Check the new order total and try again.");

        Buy(sim, Quantities, quote.Cost);
        sim.Publish(new PartsStockOrderPlaced(sim.Clock.Tick, quote.Units, Quantities.Count, quote.Cost));
        return CommandResult.Ok;
    }

    public static PartsStockQuote Quote(Simulation sim, IReadOnlyDictionary<string, int> quantities)
    {
        int capacity = PartsMarketState.PartsCapacity(sim);
        int free = Math.Max(0, capacity - sim.PartsMarket.TotalStockUnits - PartsMarketState.ReservedKits(sim));
        long units = 0, cost = 0;
        foreach (var (id, quantity) in quantities)
        {
            if (quantity <= 0 || !sim.Content.PartCategories.TryGet(id, out var def))
                return new(0, 0, free, "Unknown part category or invalid quantity.");

            units += quantity;
            cost += UnitPrice(sim, def) * quantity;
        }

        string? blockedReason = units switch
        {
            0 => "Add some parts to the order first.",
            _ when capacity == 0 => "Build a parts room with a Parts Shelf first.",
            _ when units > free => $"Need {units} free storage spaces. You have {free}.",
            _ when !sim.CanAfford(cost) => $"Need {cost:C0} cash to buy these parts.",
            _ => null,
        };
        return new(units, cost, free, blockedReason);
    }

    public static long UnitPrice(Simulation sim, PartCategoryDef category) =>
        (long)Math.Round(category.StockUnitCost * (sim.PartsMarket.FindCategory(category.Id)?.PriceIndex ?? 1));

    internal static void Buy(Simulation sim, IReadOnlyDictionary<string, int> quantities, long cost)
    {
        string details = string.Join(", ", quantities.Select(line => $"{line.Value}x {sim.Content.PartCategories.Get(line.Key).Name}"));
        sim.Pay(LedgerCategory.Recon, cost, $"Parts for stock: {details}");
        foreach (var (id, quantity) in quantities)
            sim.PartsMarket.MutableStockUnits[id] = sim.PartsMarket.StockCount(id) + quantity;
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
            return CommandResult.Fail("The specialist needs a known problem in their area before they can quote.");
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
    /// suspected or diagnosed, or verified as failing. A named symptom without a part diagnosis
    /// uses one repair estimate. Hidden faults never affect the quote.
    /// </summary>
    public static long EstimateSubletCost(Simulation sim, Car car, string shopType)
    {
        const double markup = 1.35;
        long total = 0;
        var knownDefects = car.KnownDefects.Select(defect => defect.DefectId).ToHashSet(StringComparer.Ordinal);
        var supportedDefects = new HashSet<string>(StringComparer.Ordinal);
        var pricedDefects = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var pid = (PartId)i;
            var part = car.Parts[i];
            if (!PartCategoryCatalog.MatchesSubletShop(pid, shopType))
            {
                continue;
            }

            string? defect = sim.Content.VehicleParts[i].LegacyDefectId;
            if (defect is not null) supportedDefects.Add(defect);
            if (!IsKnownProblem(part)) continue;
            if (part.Knowledge == PartKnowledge.Suspected && defect is not null && knownDefects.Contains(defect)) continue;
            if (defect is not null) pricedDefects.Add(defect);

            var (itemCost, _, _) = DiagnosticEngine.EstimateItem(
                sim.Content,
                sim.State.Catalog,
                car,
                pid,
                RepairTier.Oem,
                sim.State.PartsMarket,
                includeLabor: true);
            total += (long)Math.Round(itemCost * markup);
        }

        foreach (string defect in knownDefects)
        {
            if (supportedDefects.Contains(defect) && !pricedDefects.Contains(defect))
                total += (long)Math.Round(sim.Guide.EstimateLegacyRepair(defect) * markup);
        }

        return total;
    }

    /// <summary>Days the car spends off the lot at the given shop.</summary>
    public static int SubletDays(string shopType) => shopType == "body_shop" ? 3 : 2;

    private static bool IsKnownProblem(PartState part) =>
        part.Knowledge switch
        {
            PartKnowledge.Suspected or PartKnowledge.Diagnosed => true,
            PartKnowledge.Verified => part.FaultState is PartFaultState.Failing or PartFaultState.Failed,
            _ => false,
        };
}
