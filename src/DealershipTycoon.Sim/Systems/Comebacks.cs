using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Comebacks (docs/full-game-plan.md section 10): a used car sold with problems nobody knew about can bring its buyer
/// back within <see cref="WindowDays"/> days. Under the store's warranty the store pays for the repair. As Is, the
/// store's policy decides: help with repairs up to the goodwill limit, or refuse and take the reputation hit.
/// Problems the store knew about were priced in and shown to the buyer, so they never come back. A warranty also
/// covers parts that were only worn and give out in the window, so a warranty on a tired car is a gamble.
/// </summary>
public static class Comebacks
{
    public const int WindowDays = 30;

    /// <summary>Chance a hidden problem shows up at some point in the window.</summary>
    public const double HiddenChance = 0.6;

    /// <summary>Chance a patched part (symptoms masked, not fixed) gives out in the window.</summary>
    public const double PatchedChance = 0.5;

    /// <summary>Chance a worn part gives out in the window (warranty buyers only).</summary>
    public const double WornChance = 0.08;

    /// <summary>How much more customers will pay for a car with the store's warranty.</summary>
    public const double WarrantyPremium = 0.05;

    public const long DefaultGoodwillLimit = 250;

    private const double HonouredReputation = 0.003;
    private const double GoodwillReputation = 0.005;
    private const double RefusedReputation = -0.03;

    private static double DailyChance(double inWindow) => 1 - Math.Pow(1 - inWindow, 1.0 / WindowDays);

    /// <summary>Remembers a retail sale's hidden problems. Factory-new cars are the maker's problem.</summary>
    internal static void RecordSale(Simulation sim, Car car, string description, long price)
    {
        if (car.IsFactoryNew)
        {
            return;
        }

        var problems = sim.Guide.HiddenProblems(car, includeWear: car.BuyersGuide == BuyersGuide.Warranty30);
        if (problems.Count > 0)
        {
            sim.State.MutableSoldCars.Add(new SoldCar(car.Id, description, sim.Today, price, car.BuyersGuide, problems));
        }
    }

    /// <summary>Once a day: hidden problems may show up; sales past the window are forgotten.</summary>
    internal static void CheckDaily(Simulation sim)
    {
        var sold = sim.State.MutableSoldCars;
        foreach (var car in sold.ToList())
        {
            foreach (var problem in car.Problems.ToList())
            {
                if (sim.State.Random.Chance(DailyChance(problem.Chance)))
                {
                    car.MutableProblems.Remove(problem);
                    CameBack(sim, car, problem);
                }
            }
        }

        sold.RemoveAll(c => c.Problems.Count == 0 || sim.Today - c.SoldDay >= WindowDays);
    }

    private static void CameBack(Simulation sim, SoldCar car, HiddenProblem problem)
    {
        bool warranty = car.Guide == BuyersGuide.Warranty30;
        bool paid = warranty || problem.RepairCost <= sim.State.Rules.AsIsGoodwillLimit;
        if (paid)
        {
            sim.Pay(LedgerCategory.Comebacks, problem.RepairCost,
                $"{(warranty ? "Warranty repair" : "Goodwill repair")}: {problem.Name.ToLowerInvariant()} on {car.Description}");
        }

        sim.ChangeReputation(warranty ? HonouredReputation : paid ? GoodwillReputation : RefusedReputation);
        sim.Unlock(Unlocks.Comebacks);
        sim.Publish(new CarCameBack(sim.Clock.Tick, car.CarId, car.Description, problem.Name, problem.RepairCost, car.Guide, paid));
    }
}
