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
    public const string ScrapYardAuction = "auction_scrap_yard";
    public const string RepoAuction = "auction_repo";
    public const string SalvageAuction = "auction_salvage";

    public static readonly IReadOnlyList<string> All =
    [
        Market,
        PartsWaits,
        AuctionSelling,
        TradeIns,
        Comebacks,
        ScrapYardAuction,
        RepoAuction,
        SalvageAuction,
    ];

    /// <summary>Days a car can sit before selling it at the auction is suggested.</summary>
    public const int SlowSellerDays = 10;

    /// <summary>Achievement thresholds for specialist auction houses.</summary>
    public const int RepoMinSales = 10;
    public const double RepoMinReputation = 0.55;
    public const int SalvageMinSales = 15;

    internal static bool HasRepairShop(Simulation sim) =>
        sim.World.Floors.Any(f => sim.RoomsOn(f.Level).Rooms.Any(r => r.TypeId == "recon_bay"));

    internal static bool HasMechanic(Simulation sim) =>
        sim.Staff.Any(s => s.Role == "recon_tech");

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

        bool shopReady = HasRepairShop(sim) && HasMechanic(sim);
        if (shopReady || sim.IsUnlocked(Comebacks))
        {
            sim.Unlock(ScrapYardAuction);
        }

        if (sim.CarsRetailed >= RepoMinSales && sim.State.Reputation >= RepoMinReputation)
        {
            sim.Unlock(RepoAuction);
        }

        if (shopReady && sim.CarsRetailed >= SalvageMinSales)
        {
            sim.Unlock(SalvageAuction);
        }
    }
}

/// <summary>A system the player hasn't used yet just became useful: show its one-time intro.</summary>
public sealed record SystemUnlocked(long Tick, string UnlockId) : SimEvent(Tick);
