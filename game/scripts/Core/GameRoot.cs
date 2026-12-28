using System.Diagnostics;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Save;
using Godot;

namespace DealershipTycoon.Game.Core;

/// <summary>
/// Owns the running game. Loads content, starts the sim, drives it with fixed ticks every frame,
/// forwards sim events to the views, and handles game-wide keys (time, floors, mode, saves).
/// Views find their data through the <see cref="GameSession"/> they are bound to.
/// </summary>
public partial class GameRoot : Node
{
    private readonly List<SimEvent> _eventBuffer = [];
    private readonly Stopwatch _tickTimer = new();
    private GameSession? _session;
    private ConfirmationDialog? _leaveDialog;

    /// <summary>Scenario started when the game launches. Becomes a menu choice later.</summary>
    [Export]
    public string ScenarioId { get; set; } = "used_lot_1985";

    /// <summary>0 picks a random seed. Set a value to replay the same game.</summary>
    [Export]
    public long Seed { get; set; }

    public override void _EnterTree()
    {
        InputActions.Register();
    }

    public override void _Ready()
    {
        var launch = GameLaunch.Take();
        var args = OS.GetCmdlineUserArgs();
        GameSettings.Apply(GetTree().Root);
        if (launch is not null) ScenarioId = launch.ScenarioId;
        if (args.FirstOrDefault(a => a.StartsWith("--scenario="))?.Split('=', 2)[1] is { } requestedScenario) ScenarioId = requestedScenario;
        ContentDatabase content;
        try
        {
            content = ContentDatabase.Load(new GodotContentSource("res://data"));
        }
        catch (ContentLoadException ex)
        {
            ShowFatalError("The game data has errors", ex.Message);
            return;
        }

        if (!content.Scenarios.Contains(ScenarioId))
        {
            ShowFatalError("Unknown scenario", $"No scenario with id '{ScenarioId}' in res://data/scenarios.");
            return;
        }

        ulong seed = Seed != 0 ? (ulong)Seed : (ulong)System.Random.Shared.NextInt64(1, long.MaxValue);
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--seed=", StringComparison.Ordinal)) is { } seedArg
            && ulong.TryParse(seedArg["--seed=".Length..], out ulong fixedSeed) && fixedSeed != 0)
        {
            seed = fixedSeed; // dev: replay the same game for screenshots
        }
        if (launch is not null) seed = launch.Seed;
        Simulation sim;
        try
        {
            sim = launch?.SaveName is { } saveName ? SaveFiles.Load(content, saveName) : Simulation.NewGame(content, ScenarioId, seed);
            ScenarioId = sim.State.ScenarioId;
        }
        catch (Exception ex) when (ex is SaveLoadException or IOException)
        { ShowFatalError("Could not load game", ex.Message); return; }
        _session = new GameSession(content, sim, new FixedStepRunner(content.Balance.Time)) { Theme = VisualTheme.Load() };

        // Developer launch options, passed after "--" on the command line.
        if (launch?.SaveName is not null) { /* Saved buildings, stock and staff are already restored. */ }
        else if (args.Contains("--demo"))
        {
            DemoSetup.Build(sim);
            sim.ProcessCommands();
        }
        else if (!args.Contains("--empty-lot"))
        {
            PlayableScenarios.Build(sim);
        }

        if (launch is { SaveName: null, EnableTutorial: false })
        {
            sim.SkipTutorial();
        }

        AddChild(new GameLogWriter { Name = "GameLog" }.For(_session));

        if (args.Contains("--fast"))
        {
            _session.SetSpeed(GameSpeed.Fastest);
        }

        _session.ActionRequested += OnAction;
        _session.SimEventRaised += e =>
        {
            if (e is MonthStarted && _session.Sim.LiveAuctionBlock is null && DisplayServer.GetName() != "headless")
            {
                try
                {
                    SaveFiles.Save(_session.Sim, SaveFiles.AutoSaveName);
                    _session.LogDiagnostic("save", $"AutoSave ok slot={SaveFiles.AutoSaveName} day={_session.Sim.Today} cash={_session.Sim.Ledger.Cash}");
                    _session.Notify("Autosaved");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    GD.PushWarning($"Could not write autosave: {ex.Message}");
                }
            }
        };
        if (args.Contains("--take-first-deal") || args.Contains("--take-trade-deal"))
        {
            bool taken = false;
            bool tradesOnly = args.Contains("--take-trade-deal");
            _session.SimEventRaised += e =>
            {
                if (!taken && e is DealStarted started
                    && (!tradesOnly || _session.Sim.FindDeal(started.DealId) is { HasTradeIn: true }))
                {
                    taken = true;
                    _session.SetSpeed(GameSpeed.Paused);
                    _session.RequestDeal(started.DealId);
                }
            };
        }
        // Dev-only: reach real populated UI states without recording thousands of warm-up frames.
        string? preview = args.FirstOrDefault(a => a.StartsWith("--preview="))?.Split('=', 2)[1];
        int previewDealId = 0;
        if (args.Contains("--demo") && preview is "shop" or "deal" or "trade")
        {
            sim.ProcessCommands();
            if (preview == "shop")
            {
                // Auction purchases first drive onto their spaces; only parked cars can enter the shop.
                for (int tick = 0; tick < SimTime.TicksPerHour && sim.Cars.Values.Count(c => c.Status == DealershipTycoon.Sim.Inventory.CarStatus.OnStall) < 3; tick++)
                {
                    sim.Tick(); sim.DrainEvents(_eventBuffer); _eventBuffer.Clear();
                }
                foreach (var band in Enum.GetValues<DealershipTycoon.Sim.Vehicles.ReconPolicyBand>())
                    sim.Commands.Enqueue(new DealershipTycoon.Sim.Commands.SetReconPolicyCommand(band, DealershipTycoon.Sim.Vehicles.ReconPreset.StandardRetail, true, .05));
                foreach (var car in sim.Cars.Values.Where(c => c.Status == DealershipTycoon.Sim.Inventory.CarStatus.OnStall).OrderBy(c => c.Condition).Take(3))
                    sim.Commands.Enqueue(new DealershipTycoon.Sim.Commands.SendToReconCommand(car.Id));
                sim.ProcessCommands();
            }
            for (int tick = 0; tick < SimTime.TicksPerDay * 3; tick++)
            {
                sim.Tick();
                sim.DrainEvents(_eventBuffer); _eventBuffer.Clear();
                if (preview == "shop" && (args.Contains("--shop-batch")
                    ? sim.Cars.Values.Count(c => c.ActiveReconPlan?.AwaitingApproval == true) >= 2
                    : sim.Cars.Values.Any(c => c.ActiveReconPlan is not null))) break;
                if (preview != "shop" && sim.OpenDeals.FirstOrDefault(d => preview == "trade" ? d.HasTradeIn : !d.HasTradeIn) is { } deal)
                {
                    previewDealId = deal.Id; break;
                }
            }
            if (preview == "shop" && args.Contains("--shop-batch"))
            {
                // Keep unstarted jobs alongside pending plans for queue controls in the shop audit.
                if (sim.State.Candidates.FirstOrDefault(c => c.Role == "recon_tech") is { } mechanic)
                {
                    sim.Commands.Enqueue(new DealershipTycoon.Sim.Commands.HireCommand(mechanic.Id));
                    sim.ProcessCommands();
                }
                foreach (var car in sim.Cars.Values.Where(c => c.Status == DealershipTycoon.Sim.Inventory.CarStatus.OnStall))
                {
                    if (sim.WaitingRepairIds().Count() >= 2) break;
                    sim.Commands.Enqueue(new DealershipTycoon.Sim.Commands.SendToReconCommand(car.Id));
                    sim.ProcessCommands();
                }
            }
            _session.SetSpeed(GameSpeed.Paused);
        }
        // A week of lending, so the Store loans page has loans to show.
        if (preview == "loans")
        {
            sim.Commands.Enqueue(new DealershipTycoon.Sim.Commands.SetLendingPolicyCommand(true, DealershipTycoon.Sim.Economy.CreditGrade.Bad, 10));
            sim.ProcessCommands();
            for (int tick = 0; tick < SimTime.TicksPerDay * 7; tick++)
            {
                sim.Tick(); sim.DrainEvents(_eventBuffer); _eventBuffer.Clear();
            }
            GD.Print($"Preview: {sim.Loans.Count} store loans, {sim.Loans.Count(l => l.PaymentsMissed > 0)} behind.");
            _session.SetSpeed(GameSpeed.Paused);
        }
        BindViews(this, _session);
        if (previewDealId != 0) _session.RequestDeal(previewDealId);
        if (preview == "shop") _session.RequestWindow("recon");

        foreach (string arg in args.Where(a => a.StartsWith("--window=", StringComparison.Ordinal)))
        {
            _session.RequestWindow(arg["--window=".Length..]);
        }

        // With --preview=loans, show the first loan's details in Money.
        if (preview == "loans" && sim.Loans.Count > 0) { _session.ShowLoan(sim.Loans[0].Id); GD.Print("Preview loan:\n" + UI.LoanDetails.Describe(sim, sim.Loans[0])); }

        if (args.Contains("--build"))
        {
            _session.SetMode(InteractionMode.Build);
        }

        if (args.Contains("--select-car"))
        {
            sim.ProcessCommands();
            if (sim.Cars.Keys.Order().FirstOrDefault() is int carId and not 0)
            {
                _session.SelectCar(carId);
            }
        }

        var scenario = content.Scenarios.Get(ScenarioId);
        GD.Print(
            $"Dealership Tycoon: started '{scenario.Name}' (seed {sim.State.CareerSeed}). Catalog: {sim.State.Catalog.Manufacturers.Count} makers, "
            + $"{sim.State.Catalog.Models.Count} models; content: {content.Objects.Count} objects, {content.FloorTypes.Count} floor types, {content.Rooms.Count} room types.");
    }

    public override void _Process(double delta)
    {
        if (_session?.Sim.LiveAuction is { Finished: false })
        {
            _auctionRunningAt = Time.GetTicksMsec();
        }

        if (_session is null)
        {
            return;
        }

        var sim = _session.Sim;
        sim.ProcessCommands();

        _tickTimer.Restart();
        int ticks = _session.AdvanceTime(delta);
        _tickTimer.Stop();
        _session.Perf.Record(ticks, _tickTimer.Elapsed.TotalMilliseconds, delta, _session.Runner.FellBehind);

        if (sim.PendingEventCount > 0)
        {
            _eventBuffer.Clear();
            sim.DrainEvents(_eventBuffer);
            foreach (var simEvent in _eventBuffer)
            {
                _session.RaiseSimEvent(simEvent);
            }
        }
        _session.FinishTimeFrame();
    }

    /// <summary>Space just after the hammer falls is a late bid, not a request to unpause.</summary>
    private const ulong AuctionSpaceGraceMs = 1500;

    private ulong _auctionRunningAt;

    /// <summary>
    /// Space pauses from anywhere, including with a window open: a list or button that has keyboard focus would
    /// otherwise swallow it. A text box with something typed in it keeps it, and so does a car on the block,
    /// where it bids.
    /// </summary>
    private bool PauseKey(InputEvent @event)
    {
        if (!@event.IsActionPressed(InputActions.TogglePause))
        {
            return false;
        }

        var focus = GetViewport().GuiGetFocusOwner();
        bool typing = focus is TextEdit || focus is LineEdit { Text.Length: > 0 } && focus.GetParent() is not SpinBox;
        if (typing || _session!.Sim.LiveAuction is { Finished: false })
        {
            return false;
        }

        focus?.ReleaseFocus();
        if (_auctionRunningAt == 0 || Time.GetTicksMsec() - _auctionRunningAt > AuctionSpaceGraceMs)
        {
            _session.PlayerTogglePause();
        }

        GetViewport().SetInputAsHandled();
        return true;
    }

    /// <summary>
    /// A text box keeps the keyboard only until you click somewhere else, a blank part of its own window
    /// included. Godot alone would leave the cursor there, and Space and the other game keys with it.
    /// </summary>
    private void LeaveTextBox(Vector2 click)
    {
        var focus = GetViewport().GuiGetFocusOwner();
        if (focus is LineEdit or TextEdit && !(focus.GetParent() as SpinBox ?? focus).GetGlobalRect().HasPoint(click))
        {
            focus.ReleaseFocus();
        }
    }

    /// <summary>
    /// Build mode is toggled before the UI sees the key: Godot's GUI would otherwise use Tab to move
    /// focus between controls. Typing in a text or number box still gets the key.
    /// </summary>
    public override void _Input(InputEvent @event)
    {
        if (_session is not null && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right } click)
        {
            LeaveTextBox(click.Position);
        }

        if (_session is null || @event.IsEcho() || PauseKey(@event) || !@event.IsActionPressed(InputActions.ToggleBuildMode))
        {
            return;
        }

        var focus = GetViewport().GuiGetFocusOwner();
        if (focus is LineEdit or TextEdit)
        {
            return;
        }

        focus?.ReleaseFocus();
        _session.SetMode(_session.Mode == InteractionMode.Build ? InteractionMode.Play : InteractionMode.Build);
        GetViewport().SetInputAsHandled();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_session is null || @event.IsEcho())
        {
            return;
        }

        // Clicking the map takes keyboard focus away from any text box, so game keys work again.
        if (@event is InputEventMouseButton { Pressed: true })
        {
            GetViewport().GuiReleaseFocus();
        }

        if (@event.IsActionPressed(InputActions.SpeedNormal))
        {
            _session.ChooseSpeed(GameSpeed.Normal);
        }
        else if (@event.IsActionPressed(InputActions.SpeedFast))
        {
            _session.ChooseSpeed(GameSpeed.Fast);
        }
        else if (@event.IsActionPressed(InputActions.SpeedFastest))
        {
            _session.ChooseSpeed(GameSpeed.Fastest);
        }
        else if (@event.IsActionPressed(InputActions.SpeedVeryFast))
        {
            _session.ChooseSpeed(GameSpeed.VeryFast);
        }
        else if (@event.IsActionPressed(InputActions.FloorUp))
        {
            _session.ChangeFloor(+1);
        }
        else if (@event.IsActionPressed(InputActions.FloorDown))
        {
            _session.ChangeFloor(-1);
        }
        else if (@event.IsActionPressed(InputActions.ToggleGrid))
        {
            _session.ToggleGrid();
        }
        else if (@event.IsActionPressed(InputActions.QuickSave))
        {
            QuickSave();
        }
        else if (@event.IsActionPressed(InputActions.QuickLoad))
        {
            QuickLoad();
        }
        else
        {
            return;
        }

        GetViewport().SetInputAsHandled();
    }

    private void OnAction(GameAction action)
    {
        switch (action)
        {
            case GameAction.QuickSave:
                QuickSave();
                break;
            case GameAction.QuickLoad:
                QuickLoad();
                break;
            case GameAction.LoadMenu:
                ConfirmLeave("Load another game", "Save & load", "Load without saving", () =>
                {
                    UI.FrontEnd.InitialPage = "load";
                    GetTree().ChangeSceneToFile("res://scenes/FrontEnd.tscn");
                });
                break;
            case GameAction.NewGame:
            case GameAction.NewDemoGame:
                StartNewGame(action == GameAction.NewDemoGame);
                break;
            case GameAction.MainMenu:
                ConfirmLeave("Return to main menu", "Save & main menu", "Main menu without saving", () =>
                    GetTree().ChangeSceneToFile("res://scenes/FrontEnd.tscn"));
                break;
            case GameAction.Quit:
                ConfirmLeave("Quit to desktop", "Save & quit", "Quit without saving", () => GetTree().Quit());
                break;
        }
    }

    private void ConfirmLeave(string title, string saveAndLeaveText, string leaveWithoutSavingText, Action leave)
    {
        if (_session is null) return;
        if (_leaveDialog is not null && GodotObject.IsInstanceValid(_leaveDialog)) return;
        if (_session.Sim.State.Rules.Bankrupt)
        {
            leave();
            return;
        }
        var speed = _session.Runner.Speed;
        _session.SetSpeed(GameSpeed.Paused);
        string? saveBlocked = _session.Sim.LiveAuctionBlock;
        var dialog = new ConfirmationDialog
        {
            Title = title,
            CancelButtonText = "Cancel",
            Theme = UI.UiTheme.Create(),
        };
        if (saveBlocked is null)
        {
            dialog.DialogText = "Save to Autosave before leaving, or leave without saving? (Continue on the main menu loads your latest save.)";
            dialog.OkButtonText = saveAndLeaveText;
            dialog.AddButton(leaveWithoutSavingText, right: false, action: "leave_without_saving");
            dialog.Confirmed += () =>
            {
                _leaveDialog = null;
                dialog.QueueFree();
                if (TrySaveToAutoSave())
                {
                    leave();
                }
                else
                {
                    _session.SetSpeed(speed);
                }
            };
            dialog.CustomAction += action =>
            {
                if (action.ToString() != "leave_without_saving") return;
                _leaveDialog = null;
                dialog.Hide();
                dialog.QueueFree();
                leave();
            };
        }
        else
        {
            dialog.DialogText = $"Cannot save right now ({saveBlocked}). You can still leave without saving, or cancel and finish first.";
            dialog.OkButtonText = leaveWithoutSavingText;
            dialog.Confirmed += () => { _leaveDialog = null; dialog.QueueFree(); leave(); };
        }
        dialog.Canceled += () => { _leaveDialog = null; _session.SetSpeed(speed); dialog.QueueFree(); };
        _leaveDialog = dialog;
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(540, 185));
    }

    private bool TrySaveToAutoSave()
    {
        if (_session is null) return false;
        try
        {
            _session.Sim.ProcessCommands();
            if (_session.Sim.LiveAuctionBlock is { } blocked)
            {
                _session.Notify(blocked);
                return false;
            }
            SaveFiles.Save(_session.Sim, SaveFiles.AutoSaveName);
            _session.LogDiagnostic("save", $"ExitSave ok slot={SaveFiles.AutoSaveName} day={_session.Sim.Today} cash={_session.Sim.Ledger.Cash}");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushError(ex.Message);
            _session.LogDiagnostic("save", $"ExitSave FAILED err={ex.Message}");
            _session.Notify("Save failed: " + ex.Message);
            return false;
        }
    }

    private void StartNewGame(bool demo)
    {
        if (_session is null)
        {
            return;
        }

        var sim = Simulation.NewGame(_session.Content, ScenarioId, (ulong)System.Random.Shared.NextInt64(1, long.MaxValue));
        if (demo)
        {
            DemoSetup.Build(sim);
        }
        else
        {
            PlayableScenarios.Build(sim);
        }

        _session.ReplaceSimulation(sim);
        // A premade lot opens stocked; the new career opens with a few empty spaces.
        int offSale = sim.World.Floors.Sum(floor => floor.Stalls.Count(s => s.Role == StallRole.OffSale));
        _session.Notify(demo ? "New game with a demo store"
            : sim.Cars.Count == 0
                ? $"New game: an office trailer, {sim.SaleSpaces} spaces for sale and {offSale} off sale. Buy some cars at auction (U) and sell them"
                : $"New game: {sim.Cars.Count} cars in stock. The Dealership Desk (O) shows what needs you");
    }

    public void QuickSave()
    {
        if (_session is null)
        {
            return;
        }

        try
        {
            _session.Sim.ProcessCommands();
            if (_session.Sim.LiveAuctionBlock is { } blocked)
            {
                _session.Notify(blocked);
                return;
            }
            SaveFiles.Save(_session.Sim, SaveFiles.QuickSaveName);
            _session.LogDiagnostic("save", $"QuickSave ok slot={SaveFiles.QuickSaveName} day={_session.Sim.Today} cash={_session.Sim.Ledger.Cash}");
            _session.Notify("Game saved");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushError(ex.Message);
            _session.LogDiagnostic("save", $"QuickSave FAILED err={ex.Message}");
            _session.Notify("Save failed: " + ex.Message);
        }
    }

    public void QuickLoad()
    {
        if (_session is null)
        {
            return;
        }

        if (!SaveFiles.Exists(SaveFiles.QuickSaveName))
        {
            _session.LogDiagnostic("save", "QuickLoad skipped (no quicksave file)");
            _session.Notify("No quicksave yet (F5 to save)");
            return;
        }

        try
        {
            var sim = SaveFiles.Load(_session.Content, SaveFiles.QuickSaveName);
            _session.ReplaceSimulation(sim);
            _session.LogDiagnostic("save", $"QuickLoad ok slot={SaveFiles.QuickSaveName} day={sim.Today} cash={sim.Ledger.Cash}");
            _session.Notify("Game loaded");
        }
        catch (SaveLoadException ex)
        {
            GD.PushError(ex.Message);
            _session.LogDiagnostic("save", $"QuickLoad FAILED err={ex.Message}");
            _session.Notify("Load failed: " + ex.Message);
        }
    }

    private static void BindViews(Node node, GameSession session)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is ISessionView view)
            {
                view.Bind(session);
            }

            BindViews(child, session);
        }
    }

    private void ShowFatalError(string title, string details)
    {
        GD.PushError($"{title}: {details}");

        var layer = new CanvasLayer { Layer = 100 };
        var panel = new PanelContainer();
        panel.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var label = new Label
        {
            Text = $"{title}\n\n{details}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        panel.AddChild(UI.Ui.Column(12, label, UI.Ui.Button("Main menu", () => GetTree().ChangeSceneToFile("res://scenes/FrontEnd.tscn"))));
        layer.AddChild(panel);
        AddChild(layer);
    }
}
