using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim.State;

/// <summary>Game rules chosen for this save.</summary>
public sealed class GameRules
{
    /// <summary>Unlimited cash and no bankruptcy. Once turned on, the game no longer counts as a career.</summary>
    public bool Sandbox { get; set; }

    /// <summary>Set when a career game ends in bankruptcy.</summary>
    public bool Bankrupt { get; set; }

    /// <summary>True once sandbox has been used, so the save no longer counts as a career.</summary>
    public bool EverSandbox { get; set; }

    /// <summary>Store policy: salespeople take customers' trade-ins on deals.</summary>
    public bool AcceptTradeIns { get; set; } = true;
}

/// <summary>
/// Everything that is saved. If it isn't reachable from here, it isn't in a save file, so derived
/// data (caches, path graphs, room detection results) must be rebuildable from this state.
/// </summary>
public sealed class SimState
{
    public SimState(string scenarioId, GameClock clock, SimRandom random, StoreHours storeHours, World world, Ledger ledger)
    {
        ScenarioId = scenarioId;
        Clock = clock;
        Random = random;
        StoreHours = storeHours;
        World = world;
        Ledger = ledger;
    }

    public string ScenarioId { get; }

    public GameClock Clock { get; }

    public SimRandom Random { get; }

    public StoreHours StoreHours { get; internal set; }

    public World World { get; }

    public Ledger Ledger { get; }

    public GameRules Rules { get; } = new();

    /// <summary>Cars the store owns, by id.</summary>
    public Dictionary<int, Car> Cars { get; } = [];

    public AuctionHouse Auction { get; } = new();

    /// <summary>People on the payroll.</summary>
    public List<StaffMember> Staff { get; } = [];

    /// <summary>This week's hiring candidates.</summary>
    public List<StaffMember> Candidates { get; } = [];

    /// <summary>Cars waiting for (or in) the recon bay, in order.</summary>
    public List<int> ReconQueue { get; } = [];

    /// <summary>How the public sees the store, 0 to 1. Sales and happy customers raise it; walkouts lower it.</summary>
    public double Reputation { get; set; } = 0.5;

    /// <summary>The next id handed out to a placed object, stall, car or person. Ids are never reused.</summary>
    public int NextId { get; internal set; } = 1;

    internal int NewId() => NextId++;
}
