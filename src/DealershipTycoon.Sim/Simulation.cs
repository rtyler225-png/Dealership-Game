using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.State;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim;

/// <summary>
/// One running game: content, saved state, the systems that update it, commands in and events out.
/// Pure C# with no engine references, so it runs the same in the game, in tests and in headless tools.
/// </summary>
public sealed partial class Simulation : ITickable
{
    private readonly List<ISimSystem> _systems;
    private readonly List<SimEvent> _events = [];

    private Simulation(ContentDatabase content, SimState state)
    {
        Content = content;
        State = state;
        Scenario = content.Scenarios.TryGet(state.ScenarioId, out var scenario) ? scenario : null;
        WorldHistory.ArchiveExistingNews(this);
        IndustryNotices.CatchUp(this);

        // Order matters: later systems see what earlier ones did this tick. The clock runs last so every
        // system in a tick sees the same time.
        Guide = new MarketGuide(content, () => State.Clock.DayIndex, state.Clock.Calendar, state.Catalog, state.Market, state.PartsMarket);
        _systems =
        [
            new CustomerSystem(),
            new PrivateSellerSystem(),
            new StaffSystem(),
            new TheftSystem(),
            new DailySystem(),
            new GoalsSystem(),
            new ClockSystem(),
        ];
    }

    public ContentDatabase Content { get; }

    internal ScenarioDef? Scenario { get; }

    /// <summary>The running diagnostic log (live only).</summary>
    public SimLog Log { get; } = new();

    internal SimTelemetry Telemetry { get; } = new();

    /// <summary>Each staff member's needs and breaks during today's shift, for the log and morale (live only).</summary>
    internal Dictionary<int, People.StaffShiftStats> StaffShifts { get; } = [];

    public SimState State { get; }

    public GameClock Clock => State.Clock;

    public SimCalendar Calendar => State.Clock.Calendar;

    public MarketState Market => State.Market;

    public PartsMarketState PartsMarket => State.PartsMarket;

    public City.CityState City => State.City;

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

        var world = new World(map.Width, map.Height, map.MaxFloors, map.LotBounds, map.VehicleEntry, map.VehicleExit);
        foreach (var fill in map.Terrain)
        {
            world.Ground.Fill(fill.Rect, content.FloorHandle(fill.Floor));
        }

        var clock = new GameClock(
            scenario.StartDateValue,
            SimTime.TicksFromMinutes(SimTime.MinuteOfDay(scenario.StartTimeValue)),
            content.Balance.Time.DaysPerMonth);

        var hours = new StoreHours(
            ScenarioDef.ParseTime(scenario.Store.OpenTime),
            ScenarioDef.ParseTime(scenario.Store.CloseTime),
            scenario.Store.OpenDays);

        var ledger = new Ledger(scenario.StartingCash, scenario.FloorplanCreditLimit)
        {
            CreditScore = BankLoans.StartingCreditScore(scenario.Id),
        };
        var catalog = WorldCatalogGenerator.Generate(content, seed, scenario.Year);
        var state = new SimState(content, scenario.Id, seed, catalog, clock, new SimRandom(seed), hours, world, ledger)
        {
            Reputation = content.Balance.Customers.StartingReputation,
        };
        foreach (var rule in state.ReconPolicies.Rules)
        {
            rule.EnableAutoCutoff = true;
            rule.AutoCutoffMaxPctOfRetail = 0.25;
        }

        var sim = new Simulation(content, state);
        MarketSystem.Initialize(sim);
        WorldHistory.ArchiveExistingNews(sim);
        PartsMarketSystem.Initialize(sim);
        state.MutableWorldHistory.Add(new WorldHistoryEntry(sim.Today, sim.Clock.Tick, "Monthly snapshots", "World market at career start", WorldHistory.Snapshot(sim)));
        AuctionSystem.PostList(sim);
        StaffPayroll.PostCandidates(sim);
        PeopleDirectory.EnsureRivalOwners(sim);
        DealershipTycoon.Sim.City.CitySystem.Initialize(sim);
        DealershipAnalytics.RecordSnapshot(sim);
        return sim;
    }

    public Ledger Ledger => State.Ledger;

    public CashOutlook GetCashOutlook() => DailySystem.EstimateCashOutlook(this);

    /// <summary>Days remaining until the next wholesale auction list posts.</summary>
    public int DaysUntilNextAuction() => Calendar.DaysUntilNextAuction(Today);

    /// <summary>True if the store can spend this much now (always true in sandbox).</summary>
    public bool CanAfford(long amount) => amount <= 0 || State.Rules.Sandbox || _freeBuilding || Ledger.Cash >= amount;

    /// <summary>While true, spending is skipped: for things the scenario hands the player, like the starter lot.</summary>
    private bool _freeBuilding;

    /// <summary>Runs commands right away without charging for them. Throws if one is refused.</summary>
    internal void RunFree(IEnumerable<ISimCommand> commands)
    {
        _freeBuilding = true;
        try
        {
            foreach (var command in commands)
            {
                var result = command.Execute(this);
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException($"{command.GetType().Name} was refused: {result.Error}");
                }
            }
        }
        finally
        {
            _freeBuilding = false;
        }
    }

    /// <summary>Spends money (positive <paramref name="cost"/>) or receives it (negative). Sandbox games don't spend.</summary>
    internal void Pay(LedgerCategory category, long cost, string memo)
    {
        if ((State.Rules.Sandbox || _freeBuilding) && cost > 0)
        {
            return;
        }

        Ledger.Post(Clock.Tick, Clock.DayIndex, category, -cost, memo);
    }

    /// <summary>Records money coming in.</summary>
    internal void Receive(LedgerCategory category, long amount, string memo) =>
        Ledger.Post(Clock.Tick, Clock.DayIndex, category, amount, memo);

    private readonly Dictionary<int, RoomMap> _roomMaps = [];

    /// <summary>Rooms on a floor, rebuilt only when the floor has changed.</summary>
    public RoomMap RoomsOn(int level)
    {
        var grid = World.Floors[level];
        if (!_roomMaps.TryGetValue(level, out var map) || map.Revision != grid.Revision)
        {
            map = RoomMap.Build(grid, Content);
            _roomMaps[level] = map;
        }

        return map;
    }

    /// <summary>Restores a saved game. Throws <see cref="SaveLoadException"/> if the save doesn't fit this content.</summary>
    public static Simulation FromSave(ContentDatabase content, SaveData save) =>
        new(content, SaveMapper.ToState(content, save));

    public SaveData CreateSave()
    {
        if (LiveAuctionBlock is { } blocked) throw new InvalidOperationException(blocked);
        return SaveMapper.FromState(State, Content);
    }

    /// <summary>Returns a failure when a career game ended in bankruptcy and Sandbox is off.</summary>
    internal CommandResult? GameOverBlock() => State.Rules.Bankrupt && !State.Rules.Sandbox
        ? CommandResult.Fail("Your dealership is bankrupt (Game Over). Load a save, start a new career, or switch to Sandbox.")
        : null;

    /// <summary>Applies queued commands now. The game calls this every frame so commands work while paused.</summary>
    public void ProcessCommands()
    {
        if (Commands.Count == 0)
        {
            return;
        }

        foreach (var command in Commands.TakeAll())
        {
            // Until the hammer or a rival's bid, the high bid commits cash, credit and a place to park the car.
            var result = command is not SetSandboxCommand && GameOverBlock() is { } gameOver
                ? gameOver
                : LiveAuction is { Finished: false, PlayerLeads: true }
                && command is not (AuctionBeatCommand or AuctionBidCommand or AuctionPassCommand)
                ? CommandResult.Fail("Your high bid is still on the block. Finish bidding before making other changes.")
                : command.Execute(this);
            Log.Write(Clock.Tick, SimLog.Categories.Command, result.Succeeded
                ? SimLogFormatter.FormatCommand(command)
                : $"{SimLogFormatter.FormatCommand(command)} REFUSED: {result.Error}");
            if (result.Succeeded && SimLogFormatter.IsPolicyCommand(command))
            {
                Telemetry.LogPolicySnapshot(this, command.GetType().Name);
            }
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

    internal void Publish(SimEvent simEvent)
    {
        _events.Add(simEvent);
        Log.Write(Clock.Tick, SimLog.Categories.Event, SimLogFormatter.FormatEvent(simEvent));
        Telemetry.OnEvent(this, simEvent);
        if (simEvent is CustomerLeft { Bought: false } departure) RecordShopperDeparture(departure);
        WorldHistory.Record(this, simEvent);
    }
}
