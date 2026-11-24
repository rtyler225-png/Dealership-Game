using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.State;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim;

/// <summary>
/// One running game: content, saved state, the systems that update it, commands in and events out.
/// Pure C# with no engine references, so it runs the same in the game, in tests and in headless tools.
/// </summary>
public sealed class Simulation : ITickable
{
    private readonly List<ISimSystem> _systems;
    private readonly List<SimEvent> _events = [];

    private Simulation(ContentDatabase content, SimState state)
    {
        Content = content;
        State = state;

        // Order matters: later systems see what earlier ones did this tick. The clock runs last so every
        // system in a tick sees the same time.
        _systems =
        [
            new ClockSystem(),
        ];
    }

    public ContentDatabase Content { get; }

    public SimState State { get; }

    public GameClock Clock => State.Clock;

    public World World => State.World;

    public CommandQueue Commands { get; } = new();

    public bool IsStoreOpen => State.StoreHours.IsOpen(Clock);

    /// <summary>Closed hours run faster so nights don't drag.</summary>
    public bool ShouldFastForward => !IsStoreOpen;

    /// <summary>Events published and not yet drained. Drain them every frame.</summary>
    public int PendingEventCount => _events.Count;

    /// <summary>Starts a new game from a scenario. The same seed and commands always give the same game.</summary>
    public static Simulation NewGame(ContentDatabase content, string scenarioId, ulong seed)
    {
        var scenario = content.Scenarios.Get(scenarioId);
        var map = scenario.Map;

        var world = new World(map.Width, map.Height, map.MaxFloors, map.LotBounds);
        foreach (var fill in map.Terrain)
        {
            world.Ground.Fill(fill.Rect, content.FloorHandle(fill.Floor));
        }

        var clock = new GameClock(
            scenario.StartDateValue,
            SimTime.TicksFromMinutes(SimTime.MinuteOfDay(scenario.StartTimeValue)));

        var hours = new StoreHours(
            ScenarioDef.ParseTime(scenario.Store.OpenTime),
            ScenarioDef.ParseTime(scenario.Store.CloseTime),
            scenario.Store.OpenDays);

        var state = new SimState(scenario.Id, clock, new SimRandom(seed), hours, world);
        return new Simulation(content, state);
    }

    /// <summary>Restores a saved game. Throws <see cref="SaveLoadException"/> if the save doesn't fit this content.</summary>
    public static Simulation FromSave(ContentDatabase content, SaveData save) =>
        new(content, SaveMapper.ToState(content, save));

    public SaveData CreateSave() => SaveMapper.FromState(State, Content);

    /// <summary>Applies queued commands now. The game calls this every frame so commands work while paused.</summary>
    public void ProcessCommands()
    {
        if (Commands.Count == 0)
        {
            return;
        }

        foreach (var command in Commands.TakeAll())
        {
            var result = command.Execute(this);
            if (!result.Succeeded)
            {
                Publish(new CommandRejected(Clock.Tick, command.GetType().Name, result.Error ?? "Not allowed."));
            }
        }
    }

    /// <summary>Advances the simulation one fixed step.</summary>
    public void Tick()
    {
        ProcessCommands();
        foreach (var system in _systems)
        {
            system.Tick(this);
        }
    }

    /// <summary>Moves every pending event into <paramref name="into"/> and returns how many there were.</summary>
    public int DrainEvents(List<SimEvent> into)
    {
        int count = _events.Count;
        into.AddRange(_events);
        _events.Clear();
        return count;
    }

    internal void Publish(SimEvent simEvent) => _events.Add(simEvent);
}
