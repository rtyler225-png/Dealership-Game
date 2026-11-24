using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.State;

/// <summary>
/// Everything that is saved. If it isn't reachable from here, it isn't in a save file, so derived
/// data (caches, path graphs, room detection results) must be rebuildable from this state.
/// </summary>
public sealed class SimState
{
    public SimState(string scenarioId, GameClock clock, SimRandom random, StoreHours storeHours, World world)
    {
        ScenarioId = scenarioId;
        Clock = clock;
        Random = random;
        StoreHours = storeHours;
        World = world;
    }

    public string ScenarioId { get; }

    public GameClock Clock { get; }

    public SimRandom Random { get; }

    public StoreHours StoreHours { get; internal set; }

    public World World { get; }
}
