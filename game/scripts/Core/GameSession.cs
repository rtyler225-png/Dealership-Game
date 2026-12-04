using DealershipTycoon.Game.Building;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.Core;

public sealed record ContextOption(string Label, Action Run, string? Unavailable = null, string? Confirmation = null);
public readonly record struct MapSpot(WorldPos Position, int Floor);

/// <summary>Play mode runs the dealership; Build mode places floors, walls and objects.</summary>
public enum InteractionMode
{
    Play,
    Build,
}

public enum GameAction
{
    QuickSave,
    QuickLoad,
    NewGame,
    NewDemoGame,
    MainMenu,
    Quit,
}

/// <summary>A node that needs the running game. <see cref="GameRoot"/> calls Bind once the session exists.</summary>
public interface ISessionView
{
    void Bind(GameSession session);
}

/// <summary>
/// Presentation-side state shared by the views: the running simulation plus things only the player's
/// view cares about (which floor is shown, the current mode, the hovered tile). None of this is saved
/// in the sim; it's how the player is looking at the game, not the game itself.
/// </summary>
public sealed partial class GameSession
{
    public GameSession(ContentDatabase content, Simulation sim, FixedStepRunner runner)
    {
        Content = content;
        Sim = sim;
        Runner = runner;
    }

    public ContentDatabase Content { get; }

    public Simulation Sim { get; private set; }

    public FixedStepRunner Runner { get; }

    public WorldProjection Projection { get; } = new();

    public SimPerf Perf { get; } = new();

    /// <summary>The map's colors (data/visual_theme.json).</summary>
    public VisualTheme Theme { get; init; } = new();

    public int CurrentFloor { get; private set; }

    public IReadOnlyList<int> ParkingMoveCars { get; private set; } = [];

    public InteractionMode Mode { get; private set; } = InteractionMode.Play;

    public TileCoord? HoveredTile { get; set; }

    /// <summary>Whether Build mode draws the tile grid (it never shows in Play mode).</summary>
    public bool ShowGrid { get; private set; } = true;

    public event Action? SimulationReplaced;

    public event Action? FloorChanged;

    public event Action? ModeChanged;

    public event Action? SpeedChanged;
    public event Action<MapSpot>? MapFocusRequested;
    public int SpotlightCarId { get; private set; }
    public int SpotlightPersonId { get; private set; }
    public bool SpotlightActive => Time.GetTicksMsec() < _spotlightUntil;
    private ulong _spotlightUntil;
    private long? _skipUntil;
    private bool _autoSkipSuspended;
    private int _overnightThefts;
    public bool SkippingNight => _skipUntil.HasValue;
    public bool AutoSkipNight { get; set; }
    public string? NightSkipBlock => Mode == InteractionMode.Build ? "Return to Live mode to skip the night." : Sim.NightSkipBlock;

    public event Action? GridToggled;

    public event Action<SimEvent>? SimEventRaised;

    /// <summary>A short message for the player that didn't come from the sim (saved, loaded, errors).</summary>
    public event Action<string>? Notified;

    private GameSpeed _speedBeforePause = GameSpeed.Normal;

    /// <summary>Only floors that exist can be viewed. Building a new floor (a later build) adds one.</summary>
    public bool CanGoUp => CurrentFloor < Sim.World.Floors.Count - 1;

    public bool CanGoDown => CurrentFloor > 0;

    public FloorGrid CurrentFloorGrid => Sim.World.Floors[CurrentFloor];

    public void ReplaceSimulation(Simulation sim)
    {
        CancelParkingMove();
        _skipUntil = null;
        _autoSkipSuspended = false;
        _spotlightUntil = 0;
        _overnightSummaryPending = false;
        Sim = sim;
        CurrentFloor = Math.Min(CurrentFloor, sim.World.Floors.Count - 1);
        HoveredTile = null;
        SelectedCarId = 0;
        SelectionChanged?.Invoke();
        SimulationReplaced?.Invoke();
        FloorChanged?.Invoke();
    }

    public void ChangeFloor(int delta)
    {
        int target = Math.Clamp(CurrentFloor + delta, 0, Sim.World.Floors.Count - 1);
        if (target == CurrentFloor)
        {
            return;
        }

        CurrentFloor = target;
        FloorChanged?.Invoke();
    }

    /// <summary>
    /// The player picks a speed (a speed button or 1–4). In Build mode that also means "back to the game", so it
    /// leaves Build mode first.
    /// </summary>
    public void ChooseSpeed(GameSpeed speed)
    {
        if (Sim.LiveAuction is { Finished: false }) return;
        StopNightSkip();
        if (Mode == InteractionMode.Build)
        {
            SetMode(InteractionMode.Play);
        }

        SetSpeed(speed);
    }

    /// <summary>The player presses pause/resume (Space). In Build mode it resumes the game in Live mode.</summary>
    public void PlayerTogglePause()
    {
        if (SkippingNight)
        {
            StopNightSkip();
            SetSpeed(GameSpeed.Paused);
            return;
        }
        if (Mode == InteractionMode.Build)
        {
            SetMode(InteractionMode.Play);
            if (Runner.Speed == GameSpeed.Paused)
            {
                TogglePause();
            }

            return;
        }

        TogglePause();
    }

    public void SetMode(InteractionMode mode)
    {
        if (mode == Mode)
        {
            return;
        }

        Mode = mode;
        if (mode == InteractionMode.Build)
        {
            CancelParkingMove();
            StopNightSkip();
            // Building pauses the clock; leaving Build mode picks up at the speed the game had before.
            _speedBeforeBuild = Runner.Speed;
            SetSpeed(GameSpeed.Paused);
        }
        else
        {
            SetTool(null);
            if (Runner.Speed == GameSpeed.Paused)
            {
                SetSpeed(_speedBeforeBuild);
            }
        }

        ModeChanged?.Invoke();
    }

    private GameSpeed _speedBeforeBuild = GameSpeed.Normal;

    public void ToggleNightSkip()
    {
        if (SkippingNight) StopNightSkip();
        else if (NightSkipBlock is { } reason) Notify(reason);
        else StartNightSkip();
    }

    private void StartNightSkip()
    {
        _skipUntil = Sim.NextOpeningTick();
        _overnightThefts = 0;
    }

    private void StopNightSkip(bool suspendAutomatic = true)
    {
        if (!SkippingNight) return;
        _skipUntil = null;
        _autoSkipSuspended = suspendAutomatic;
    }

    public int AdvanceTime(double delta)
    {
        if (Sim.IsStoreOpen) _autoSkipSuspended = false;
        if (!SkippingNight && AutoSkipNight && !_autoSkipSuspended && Runner.Speed != GameSpeed.Paused && NightSkipBlock is null)
            StartNightSkip();
        if (_skipUntil is not { } opening) return Runner.Advance(delta, Sim);

        if (!Sim.IsStoreOpen) _skipUntil = opening = Sim.NextOpeningTick();

        int ticks = Sim.AdvanceClosedTime(opening, Content.Balance.Time.MaxTicksPerFrame);
        if (Sim.Clock.Tick >= opening || Sim.IsStoreOpen)
        {
            _skipUntil = null;
            _overnightSummaryPending = true;
        }
        else if (NightSkipBlock is not null)
        {
            StopNightSkip(suspendAutomatic: false);
            Notify("Overnight skip paused because the lot became active.");
        }
        return ticks;
    }

    private bool _overnightSummaryPending;

    public void FinishTimeFrame()
    {
        if (!_overnightSummaryPending) return;
        _overnightSummaryPending = false;
        string losses = _overnightThefts == 0 ? string.Empty : $" {_overnightThefts} car{(_overnightThefts == 1 ? " was" : "s were")} stolen overnight.";
        Notify($"Store opening · {Sim.Clock.DayOfWeek} {Sim.Clock.TimeOfDay:h:mm tt}.{losses}");
    }

    // ------------------------------------------------------------------ build mode

    /// <summary>The selected Build mode tool, or null.</summary>
    public BuildTool? Tool { get; private set; }

    /// <summary>Rotation for the next object or stall placed.</summary>
    public GridRotation BuildRotation { get; private set; }

    /// <summary>What the current build preview would cost or why it can't be built; shown next to the cursor.</summary>
    public string? BuildPreviewText { get; set; }

    public bool BuildPreviewOk { get; set; }

    public event Action? ToolChanged;

    public void SetTool(BuildTool? tool)
    {
        if (tool is not null && Mode != InteractionMode.Build)
        {
            SetMode(InteractionMode.Build);
        }

        Tool = tool;
        BuildPreviewText = null;
        ToolChanged?.Invoke();
    }

    /// <summary>Sets the rotation outright (picking something up keeps the way it faced).</summary>
    public void SetBuildRotation(GridRotation rotation)
    {
        BuildRotation = rotation;
        ToolChanged?.Invoke();
    }

    public void RotateBuild()
    {
        BuildRotation = BuildRotation.Clockwise();
        ToolChanged?.Invoke();
    }

    // ------------------------------------------------------------------ selection

    /// <summary>The car whose card is open, or 0.</summary>
    public int SelectedCarId { get; private set; }

    public event Action? SelectionChanged;

    public void SelectCar(int carId)
    {
        if (carId == SelectedCarId)
        {
            return;
        }

        SelectedCarId = carId;
        SelectionChanged?.Invoke();
    }

    /// <summary>Asks the HUD to open a window by name ("inventory", "auction", "staff", "finances").</summary>
    public event Action<string>? WindowRequested;

    public void RequestWindow(string name) => WindowRequested?.Invoke(name);
    public event Action<string>? WindowShowRequested;
    public void ShowWindow(string name) => WindowShowRequested?.Invoke(name);

    public event Action<string, string, int?, Action>? LinkedWindowRequested;

    public void FollowLink(string source, string destination, Action open, int? sourceRow = null)
    {
        if (LinkedWindowRequested is { } navigate) navigate(source, destination, sourceRow, open);
        else open();
    }

    public event Action<Vector2, IReadOnlyList<ContextOption>>? ContextMenuRequested;
    public void ShowContextMenu(Vector2 position, IReadOnlyList<ContextOption> options) => ContextMenuRequested?.Invoke(position, options);

    public event Action<string>? WikiPageRequested;
    public void ShowWikiPage(string address) => WikiPageRequested?.Invoke(address);

    public event Action<int>? StaffRequested;
    public void ShowStaff(int id) => StaffRequested?.Invoke(id);

    public event Action<int>? RepairsRequested;
    public void ShowRepairs(int carId) => RepairsRequested?.Invoke(carId);

    /// <summary>Asks the HUD to open the deal screen for a deal and take it over.</summary>
    public event Action<int>? DealRequested;

    public void RequestDeal(int dealId) => DealRequested?.Invoke(dealId);

    /// <summary>Game-level actions the root handles (save, load, new game, quit).</summary>
    public event Action<GameAction>? ActionRequested;

    public void RequestAction(GameAction action) => ActionRequested?.Invoke(action);

    /// <summary>Queues a command for the sim; results come back as events.</summary>
    public void Issue(ISimCommand command) => Sim.Commands.Enqueue(command);

    public void BeginParkingMove(IReadOnlyList<int> carIds)
    {
        SetMode(InteractionMode.Play);
        ParkingMoveCars = carIds;
        Notify("Click an empty parking space to move the picked cars nearby. Right-click to cancel.");
    }

    public void CancelParkingMove() => ParkingMoveCars = [];

    public void SetSpeed(GameSpeed speed)
    {
        if (speed == Runner.Speed)
        {
            return;
        }

        if (speed == GameSpeed.Paused)
        {
            _speedBeforePause = Runner.Speed;
        }

        Runner.Speed = speed;
        SpeedChanged?.Invoke();
    }

    /// <summary>Pauses, or resumes at the speed the game had before pausing.</summary>
    public void TogglePause() => SetSpeed(Runner.Speed == GameSpeed.Paused ? _speedBeforePause : GameSpeed.Paused);

    public void ToggleGrid()
    {
        ShowGrid = !ShowGrid;
        GridToggled?.Invoke();
    }


    public void RaiseSimEvent(SimEvent simEvent)
    {
        if ((SkippingNight || _overnightSummaryPending) && simEvent is CarStolen) _overnightThefts++;
        SimEventRaised?.Invoke(simEvent);
    }

    public void Notify(string message) => Notified?.Invoke(message);
}
