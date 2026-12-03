using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Deeper systems introduce themselves the first time they matter (docs/approachability-plan.md). The systems run
/// underneath either way: an unlock only decides when the screen shows up and when its one-time intro card appears.
/// A New Game starts locked; the premade scenarios, the demo store and saves from before unlocks start unlocked.
/// </summary>
public static class Unlocks
{
    public const string Market = "market";
    public const string PartsWaits = "parts_waits";
    public const string AuctionSelling = "auction_selling";
    public const string TradeIns = "trade_ins";
    public const string Comebacks = "comebacks";

    public static readonly IReadOnlyList<string> All = [Market, PartsWaits, AuctionSelling, TradeIns, Comebacks];

    /// <summary>Days a car can sit before selling it at the auction is suggested.</summary>
    public const int SlowSellerDays = 10;

    /// <summary>Daily check. Reads state only; no randomness.</summary>
    internal static void CheckDaily(Simulation sim)
    {
        if (sim.Today > 0 && sim.Calendar.IsMonthStart(sim.Today))
        {
            sim.Unlock(Market);
        }

        if (sim.Cars.Values.Any(c => c.WaitingForPartsUntilDay > sim.Today))
        {
            sim.Unlock(PartsWaits);
        }

        if (sim.Cars.Values.Any(c => c.Status == CarStatus.OnStall && c.DaysInStock(sim.Today) >= SlowSellerDays))
        {
            sim.Unlock(AuctionSelling);
        }
    }
}

/// <summary>A system the player hasn't used yet just became useful: show its one-time intro.</summary>
public sealed record SystemUnlocked(long Tick, string UnlockId) : SimEvent(Tick);
