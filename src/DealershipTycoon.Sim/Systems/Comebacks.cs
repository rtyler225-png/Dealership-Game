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
/// A store can keep known problems quiet (<see cref="Car.DiscloseProblems"/> off): buyers pay as if the car were
/// clean, but a test drive can expose it, and a concealed problem that comes back is always the store's bill, costs
/// more reputation and can bring a complaint to the state: a growing fine, and a week's licence suspension at
/// <see cref="ComplaintsForSuspension"/> complaints in a year.
/// </summary>
public static class Comebacks
{
    public const int WindowDays = 30;
    public const string HistoryCategory = "Comebacks";

    /// <summary>Chance a hidden problem shows up at some point in the window.</summary>
    public const double HiddenChance = 0.6;

    /// <summary>Chance a patched part (symptoms masked, not fixed) gives out in the window.</summary>
    public const double PatchedChance = 0.5;

    /// <summary>Chance a worn part gives out in the window (warranty buyers only).</summary>
    public const double WornChance = 0.08;

    /// <summary>How much more customers will pay for a car with the store's warranty.</summary>
    public const double WarrantyPremium = 0.05;

    public const long DefaultGoodwillLimit = 250;

    public const double ComplaintChance = 0.4;
    public const long FinePerComplaint = 750;
    public const int ComplaintsForSuspension = 3;
    public const int SuspensionDays = 7;
    public const int ComplaintMemoryDays = 365;
    public const double SpottedReputation = -0.01;

    /// <summary>A misled buyer wants the repair and their costs: the store pays this multiple of the repair.</summary>
    public const double ConcealedPayout = 1.5;
    public const double ConcealedReputation = -0.04;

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

        var problems = sim.Guide.HiddenProblems(car, includeWear: car.BuyersGuide == BuyersGuide.Warranty30).ToList();
        if (!car.DiscloseProblems)
        {
            problems.AddRange(sim.Guide.KnownProblems(car));
        }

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

    /// <summary>Complaints filed in the last year.</summary>
    public static int ComplaintsThisYear(Simulation sim) => sim.State.Complaints.Count(day => sim.Today - day < ComplaintMemoryDays);

    /// <summary>Is the dealer licence suspended today (no customers)?</summary>
    public static bool Suspended(Simulation sim) => sim.Today < sim.State.LicenceSuspendedUntilDay;

    private static void CameBack(Simulation sim, SoldCar car, HiddenProblem problem)
    {
        if (problem.Concealed)
        {
            CameBackConcealed(sim, car, problem);
            return;
        }

        bool warranty = car.Guide == BuyersGuide.Warranty30;
        bool paid = warranty || problem.RepairCost <= sim.State.Rules.AsIsGoodwillLimit;
        if (paid)
        {
            sim.Pay(LedgerCategory.Comebacks, problem.RepairCost,
                $"{(warranty ? "Warranty repair" : "Goodwill repair")}: {problem.Name.ToLowerInvariant()} on {car.Description}");
        }

        sim.ChangeReputation(warranty ? HonouredReputation : paid ? GoodwillReputation : RefusedReputation);
        City.CitySystem.RecordComebackOutcome(sim, paid, concealed: false);
        sim.Unlock(Unlocks.Comebacks);
        sim.Publish(new CarCameBack(sim.Clock.Tick, car.CarId, car.Description, problem.Name, problem.RepairCost, car.Guide, paid));
    }

    /// <summary>The buyer finds a problem the store knew about. As Is doesn't cover hiding it: the store pays the repair and the buyer's costs.</summary>
    private static void CameBackConcealed(Simulation sim, SoldCar car, HiddenProblem problem)
    {
        long cost = (long)Math.Round(problem.RepairCost * ConcealedPayout);
        sim.Pay(LedgerCategory.Comebacks, cost, $"Repair and costs for a hidden problem: {problem.Name.ToLowerInvariant()} on {car.Description}");
        sim.ChangeReputation(ConcealedReputation);
        City.CitySystem.RecordComebackOutcome(sim, paidByDealer: true, concealed: true);
        sim.Unlock(Unlocks.Comebacks);
        sim.Publish(new CarCameBack(sim.Clock.Tick, car.CarId, car.Description, problem.Name, cost, car.Guide, true, Concealed: true));
        if (!sim.State.Random.Chance(ComplaintChance))
        {
            return;
        }

        sim.State.MutableComplaints.Add(sim.Today);
        sim.State.MutableComplaints.RemoveAll(day => sim.Today - day >= ComplaintMemoryDays);
        int count = ComplaintsThisYear(sim);
        long fine = FinePerComplaint * count;
        sim.Pay(LedgerCategory.Comebacks, fine, $"State fine: consumer complaint about the {car.Description}");
        sim.Publish(new ComplaintFiled(sim.Clock.Tick, car.Description, problem.Name, fine, count));
        if (count >= ComplaintsForSuspension)
        {
            sim.State.LicenceSuspendedUntilDay = Math.Max(sim.State.LicenceSuspendedUntilDay, sim.Today + SuspensionDays);
            sim.State.MutableComplaints.Clear(); // the suspension settles the record
            sim.Ledger.AdjustCredit(-35);
            BankLoans.RecalculateFloorplanLimit(sim);
            sim.Publish(new LicenceSuspended(sim.Clock.Tick, sim.State.LicenceSuspendedUntilDay));
        }
    }
}
