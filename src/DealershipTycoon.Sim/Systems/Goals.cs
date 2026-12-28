using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// First-week goals that teach the loop to a new dealer (docs/approachability-plan.md). A goal is recorded the moment
/// it's reached and stays done, even if the car later sells or the salesperson quits. New Game only: established
/// stores and saves from before goals start with every goal done.
/// </summary>
public static class Goals
{
    public const string CheckStock = "check_stock";
    public const string AddParking = "add_parking";
    public const string BuyThree = "buy_three";
    public const string HireSalesperson = "hire_salesperson";
    public const string BreakRoom = "break_room";
    public const string FixOne = "fix_one";
    public const string SellForProfit = "sell_for_profit";
    public const string ProfitTarget = "profit_target";

    /// <summary>Starter lot begins with 4 stalls (3 For Sale + 1 Off Sale); placing 2 more reaches 6.</summary>
    public const int StarterParkingGoalStalls = 6;

    /// <summary>Total profit on car sales that completes the last goal.</summary>
    public const long ProfitTargetDollars = 2_000;

    /// <summary>Pre-Build-244 goal set, kept so established/completed older saves stay tutorial-free.</summary>
    public static readonly IReadOnlyList<string> LegacyAll = [BuyThree, SellForProfit, HireSalesperson, BreakRoom, FixOne, ProfitTarget];

    /// <summary>In the order a new dealer meets them.</summary>
    public static readonly IReadOnlyList<string> All = [CheckStock, SellForProfit, AddParking, BuyThree, HireSalesperson, BreakRoom, FixOne, ProfitTarget];

    /// <summary>Profit from every car sold to a customer or at the auction, less what store loans wrote off.</summary>
    public static long SalesProfit(Simulation sim) =>
        sim.Ledger.Disposals.Where(d => d.Kind is DisposalKind.Retail or DisposalKind.Wholesale or DisposalKind.Auction or DisposalKind.WriteOff).Sum(d => d.Profit);

    /// <summary>Reads state only; no randomness.</summary>
    internal static void Check(Simulation sim)
    {
        if (sim.World.Ground.Stalls.Count >= StarterParkingGoalStalls) sim.CompleteGoal(AddParking);
        if (sim.Staff.Any(s => s.Role == "salesperson")) sim.CompleteGoal(HireSalesperson);
        if (sim.RoomsOn(0).Rooms.Any(r => r.TypeId == "break_room")) sim.CompleteGoal(BreakRoom);
        if (sim.Ledger.Disposals.Any(d => d.Kind == DisposalKind.Retail && d.Profit > 0)) sim.CompleteGoal(SellForProfit);
        if (SalesProfit(sim) >= ProfitTargetDollars) sim.CompleteGoal(ProfitTarget);
    }
}

/// <summary>Checks the first-week goals once a game minute until they're all done.</summary>
internal sealed class GoalsSystem : ISimSystem
{
    public void Tick(Simulation sim)
    {
        if (sim.Clock.Tick % SimTime.TicksPerMinute == 0 && sim.State.CompletedGoals.Count < Goals.All.Count)
        {
            Goals.Check(sim);
        }
    }
}

/// <summary>A first-week goal was just reached; <paramref name="AllDone"/> when it was the last one.</summary>
public sealed record GoalCompleted(long Tick, string GoalId, bool AllDone) : SimEvent(Tick);
