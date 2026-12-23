using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Commands;

public sealed record SetStaffDiscountCommand(int? Percent) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (Percent is < 0 or > 50) return CommandResult.Fail("Choose a staff discount between 0% and 50%.");
        sim.State.Rules.StaffDiscountPercent = Percent;
        return CommandResult.Ok;
    }
}

public sealed record SetWholesalePolicyCommand(WholesalePolicy Policy) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!Policy.Valid) return CommandResult.Fail("Check the minimum stock age, dealer gross, daily sale limit and display minimum.");
        sim.State.Rules.AutoWholesale = Policy;
        return CommandResult.Ok;
    }
}

public sealed record SetStockProtectionCommand(IReadOnlyList<int> CarIds, bool? SkipMarkdowns, bool? SkipDealerSales) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (CarIds.Count == 0 || (SkipMarkdowns is null && SkipDealerSales is null))
            return CommandResult.Fail("Choose used stock and a protection to change.");
        var cars = CarIds.Distinct().Select(sim.FindCar).ToArray();
        if (cars.Any(c => c is not { IsFactoryNew: false, IsServiceVehicle: false }))
            return CommandResult.Fail("The selection changed. Review the used cars and try again.");
        foreach (var car in cars)
        {
            if (SkipMarkdowns is bool cuts) car!.SkipMarkdowns = cuts;
            if (SkipDealerSales is bool sales) car!.SkipAutoWholesale = sales;
        }
        return CommandResult.Ok;
    }
}

public sealed record SetSkipAutoWholesaleCommand(int CarId, bool Skip) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindCar(CarId) is not { IsFactoryNew: false, IsServiceVehicle: false } car)
            return CommandResult.Fail("Choose a used car in stock.");
        car.SkipAutoWholesale = Skip;
        return CommandResult.Ok;
    }
}

public sealed record SetSkipMarkdownsCommand(int CarId, bool Skip) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindCar(CarId) is not { IsFactoryNew: false, IsServiceVehicle: false } car)
            return CommandResult.Fail("Choose a used car in stock.");
        car.SkipMarkdowns = Skip;
        return CommandResult.Ok;
    }
}

public sealed record SetMarkdownPolicyCommand(MarkdownPolicy Policy) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!Policy.Valid) return CommandResult.Fail("Check the markdown age, interval, percentage and gross profit.");
        sim.State.Rules.Markdowns = Policy;
        return CommandResult.Ok;
    }
}

/// <summary>Sets one car's Buyers Guide: As Is or the store's 30-day warranty.</summary>
public sealed record SetBuyersGuideCommand(int CarId, BuyersGuide Guide) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindCar(CarId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (car.IsServiceVehicle)
        {
            return CommandResult.Fail("Service vehicles are not for sale.");
        }

        if (car.IsFactoryNew)
        {
            return CommandResult.Fail("New cars carry the maker's warranty.");
        }

        car.BuyersGuide = Guide;
        return CommandResult.Ok;
    }
}

/// <summary>Sets the Buyers Guide on several cars at once.</summary>
public sealed record SetBuyersGuidesCommand(IReadOnlyList<int> CarIds, BuyersGuide Guide) : ISimCommand
{
    public CommandResult Execute(Simulation sim) =>
        BulkAction.Run(sim, Guide == BuyersGuide.Warranty30 ? BulkAction.Warranty : BulkAction.AsIs, CarIds,
            id => new SetBuyersGuideCommand(id, Guide).Execute(sim));
}

/// <summary>
/// Store selling policy: the Buyers Guide new stock gets, and how much the store pays toward an As Is buyer's repair
/// when they come back (above it, the store refuses and its reputation suffers).
/// </summary>
public sealed record SetSalesPolicyCommand(BuyersGuide DefaultGuide, long AsIsGoodwillLimit) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (AsIsGoodwillLimit is < 0 or > 1_000_000_000L)
        {
            return CommandResult.Fail("Pick a goodwill limit between $0 and $1,000,000,000.");
        }

        sim.State.Rules.DefaultBuyersGuide = DefaultGuide;
        sim.State.Rules.AsIsGoodwillLimit = AsIsGoodwillLimit;
        return CommandResult.Ok;
    }
}

/// <summary>Sets the store-wide default markup over retail guide for newly acquired vehicles.</summary>
public sealed record SetDefaultMarkupCommand(double Markup) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!double.IsFinite(Markup) || Markup < -0.99 || Markup > 100.0)
        {
            return CommandResult.Fail("Pick a markup between -99% and +10,000%.");
        }

        sim.State.Rules.DefaultMarkup = Markup;
        return CommandResult.Ok;
    }
}

/// <summary>Tells buyers about a car's known problems, or keeps them quiet (with the risks in Systems.Comebacks).</summary>
public sealed record SetDisclosureCommand(int CarId, bool Disclose) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.FindCar(CarId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (car.IsServiceVehicle)
        {
            return CommandResult.Fail("Service vehicles are not for sale.");
        }

        // Same price, but buyers now see a different car: keep the markup the price had.
        long before = sim.Guide.BuyerValue(car);
        car.DiscloseProblems = Disclose;
        car.PricedAtValue = (long)Math.Round(car.PricedAtValue * (double)sim.Guide.BuyerValue(car) / Math.Max(1, before));
        return CommandResult.Ok;
    }
}

/// <summary>Buys a used tow truck as a real dealership vehicle, in rough or good condition.</summary>
public sealed record BuyTowTruckCommand(bool GoodCondition = true) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (sim.GameOverBlock() is { } gameOver) return gameOver;
        if (sim.FindTowTruck() is not null || sim.State.Rules.OwnsTowTruck) return CommandResult.Fail("You already own a tow truck.");
        long price = GoodCondition ? StoreLoans.GoodTowTruckPrice : StoreLoans.RoughTowTruckPrice;
        if (!sim.CanAfford(price)) return CommandResult.Fail($"A tow truck costs ${price:N0}.");
        sim.Pay(LedgerCategory.Construction, price, GoodCondition ? "Good tow truck" : "Rough tow truck");
        var truck = sim.CreateTowTruck(GoodCondition, price);
        sim.State.Rules.OwnsTowTruck = true;
        sim.Publish(new DealershipTycoon.Sim.Events.CarAcquired(sim.Clock.Tick, truck.Id, "tow truck"));
        return CommandResult.Ok;
    }
}

/// <summary>Store loan policy: whether to lend, the weakest credit to take and the smallest down payment.</summary>
public sealed record SetLendingPolicyCommand(bool Enabled, CreditGrade WeakestCredit, int MinDownPercent) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (MinDownPercent is < StoreLoans.MinDownPercent or > StoreLoans.MaxDownPercent)
        {
            return CommandResult.Fail($"Pick a down payment between {StoreLoans.MinDownPercent}% and {StoreLoans.MaxDownPercent}%.");
        }

        sim.State.Rules.LendingEnabled = Enabled;
        sim.State.Rules.WeakestCredit = WeakestCredit;
        sim.State.Rules.MinDownPercent = MinDownPercent;
        return CommandResult.Ok;
    }
}

public sealed record SetStoreLoanAprCommand(double Apr) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (!StoreLoans.ValidApr(Apr)) return CommandResult.Fail($"Choose a non-negative APR up to {StoreLoans.MaxApr:P0}.");
        sim.State.Rules.StoreLoanApr = Apr;
        return CommandResult.Ok;
    }
}
