using System.Globalization;
using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The always-on screen overlay, kept to a few fixed places so the lot stays visible:
/// <list type="bullet">
/// <item>one bar across the top: date, time, open/closed and the speed buttons on the left; cash and floorplan in
/// the middle; Build and the screens on the right;</item>
/// <item>the next getting-started step under the bar on the left (until they're all done);</item>
/// <item>deals being negotiated, bottom left; notifications, bottom right; the build menu, bottom center;</item>
/// <item>windows in the middle, the car card on the right under the bar.</item>
/// </list>
/// </summary>
public partial class Hud : Control, ISessionView
{
    private const double ToastSeconds = 5.0;
    private const int MaxToasts = 4;
    private const int Margin = 10;

    /// <summary>Height of the top bar; panels below it start here.</summary>
    public const int TopBarHeight = 52;

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");
    private static readonly Color Good = new(0.6f, 0.95f, 0.65f);
    private static readonly Color Bad = new(1f, 0.62f, 0.55f);

    private readonly Dictionary<GameSpeed, Button> _speedButtons = [];
    private GameSession? _session;

    private Label _dateLabel = null!;
    private Label _timeLabel = null!;
    private Label _openLabel = null!;
    private Label _pausedLabel = null!;
    private Label _floorLabel = null!;
    private Label _cashLabel = null!;
    private Label _floorplanLabel = null!;
    private Button _modeButton = null!;
    private HBoxContainer _screenButtons = null!;
    private VBoxContainer _toasts = null!;
    private Label _debugLabel = null!;
    private Label _previewLabel = null!;
    private BuildCatalog _catalog = null!;
    private WindowManager _windows = null!;
    private long _shownMinute = -1;
    private long _shownCash = long.MinValue;
    private long _shownFloorplan = long.MinValue;

    public override void _Ready()
    {
        // The HUD covers the screen but lets clicks through to the world except over its panels.
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Create();
        BuildTopBar();
        BuildToasts();
        BuildDebugOverlay();
        _debugLabel.Visible = OS.GetCmdlineUserArgs().Contains("--debug");
        BuildCatalogPanel();
        _windows = new WindowManager();
        AddChild(_windows);
        BuildPreviewLabel();
    }

    public void Bind(GameSession session)
    {
        _session = session;
        session.SpeedChanged += RefreshSpeed;
        session.FloorChanged += RefreshFloor;
        session.ModeChanged += RefreshMode;
        session.SimulationReplaced += RefreshAll;
        session.SimEventRaised += OnSimEvent;
        session.Notified += message => ShowToast(message, null);

        AddScreenButton("Inventory", "inventory", "Cars in stock and pricing (I)");
        AddScreenButton("Auction", "auction", "This week's auction (U)");
        AddScreenButton("Recon", "recon", "Cars being inspected, fixed and detailed (K)");
        AddScreenButton("Staff", "staff", "Hire and manage staff (H)");
        AddScreenButton("Finances", "finances", "Money in and out, store policies (F)");
        _screenButtons.AddChild(new VSeparator());
        AddScreenButton("Menu", "menu", "Save, load, new game, settings (Esc)");
        AddScreenButton("?", "controls", "Every control (F1)");

        _catalog.Bind(session);
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--build=", StringComparison.Ordinal)) is { } buildArg
            && int.TryParse(buildArg["--build=".Length..], out int tab))
        {
            session.SetMode(InteractionMode.Build);
            _catalog.ShowCategoryAt(tab);
        }

        var checklist = new GettingStarted();
        AddChild(checklist);
        MoveChild(checklist, _windows.GetIndex());
        checklist.Bind(session);
        checklist.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft, LayoutPresetMode.Minsize, Margin);
        checklist.OffsetTop = TopBarHeight + Margin;

        var tray = new DealsTray();
        AddChild(tray);
        MoveChild(tray, _windows.GetIndex());
        tray.Bind(session);
        tray.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, Margin);
        tray.GrowVertical = GrowDirection.Begin;
        tray.TakeOver += session.RequestDeal;

        MoveChild(_toasts, _windows.GetIndex());
        _windows.Bind(session, CreateWindows(session));
        RefreshAll();
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        var clock = _session.Sim.Clock;
        if (clock.TotalMinutes != _shownMinute)
        {
            _shownMinute = clock.TotalMinutes;
            RefreshClock();
        }

        RefreshMoney();
        RefreshPreview();

        // Notifications step left of the car card, and up over the build menu, while those are open.
        var card = _windows.CarCard;
        _toasts.OffsetRight = card.Visible ? -(card.Size.X + Margin * 2) : -Margin;
        _toasts.OffsetBottom = _catalog.Visible ? -(_catalog.Size.Y + Margin * 2) : -Margin;

        if (_debugLabel.Visible)
        {
            RefreshDebug();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.ToggleDebug) && !@event.IsEcho())
        {
            _debugLabel.Visible = !_debugLabel.Visible;
            GetViewport().SetInputAsHandled();
        }
    }

    // ------------------------------------------------------------------ layout

    private void BuildTopBar()
    {
        var bar = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var style = UiTheme.Box(UiTheme.PanelColor, 14, 6);
        style.SetCornerRadiusAll(0);
        style.BorderColor = UiTheme.PanelBorder;
        style.BorderWidthBottom = 1;
        bar.AddThemeStyleboxOverride("panel", style);
        AddChild(bar);
        bar.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        bar.CustomMinimumSize = new Vector2(0, TopBarHeight);

        var row = Ui.Row(12);
        bar.AddChild(row);

        // Left: when it is, and how fast it goes.
        _dateLabel = Ui.Label();
        _timeLabel = Ui.Label(string.Empty, Colors.White, 18);
        _timeLabel.CustomMinimumSize = new Vector2(82, 0);
        _openLabel = Ui.Label(string.Empty, null, 14);
        row.AddChild(_dateLabel);
        row.AddChild(_timeLabel);
        row.AddChild(_openLabel);

        var speeds = Ui.Row(2);
        var group = new ButtonGroup();
        AddSpeedButton(speeds, group, GameSpeed.Paused, "II", "Pause (Space)");
        AddSpeedButton(speeds, group, GameSpeed.Normal, "1x", "Normal speed (1)");
        AddSpeedButton(speeds, group, GameSpeed.Fast, "2x", "Fast (2)");
        AddSpeedButton(speeds, group, GameSpeed.Fastest, "4x", "Fastest (3)");
        row.AddChild(speeds);
        _pausedLabel = Ui.Label("PAUSED", UiTheme.Accent, 14);
        row.AddChild(_pausedLabel);
        _floorLabel = Ui.Label(string.Empty, UiTheme.Muted, 14); // only shown once there's more than one floor
        row.AddChild(_floorLabel);

        // Middle: money.
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _cashLabel = Ui.Label(string.Empty, Colors.White, 18);
        _cashLabel.TooltipText = "Cash in the bank";
        _cashLabel.MouseFilter = MouseFilterEnum.Pass;
        _floorplanLabel = Ui.Label(string.Empty, UiTheme.Muted, 14);
        _floorplanLabel.TooltipText = "Floorplan: the loan that pays for your cars, used / credit line";
        _floorplanLabel.MouseFilter = MouseFilterEnum.Pass;
        row.AddChild(_cashLabel);
        row.AddChild(_floorplanLabel);
        row.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill });

        // Right: Build, then the screens.
        _modeButton = Ui.Button("Build", () => _session?.SetMode(_session.Mode == InteractionMode.Build ? InteractionMode.Play : InteractionMode.Build),
            "Build mode: floors, walls, rooms, stalls, furniture (Tab). The game pauses while you build.");
        _modeButton.CustomMinimumSize = new Vector2(74, 0);
        row.AddChild(_modeButton);
        _screenButtons = Ui.Row(4);
        row.AddChild(_screenButtons);
    }

    private static IEnumerable<(string, HudWindow)> CreateWindows(GameSession session)
    {
        var inventory = new InventoryWindow();
        inventory.Bind(session);
        yield return ("inventory", inventory);

        var auction = new AuctionWindow();
        auction.Bind(session);
        yield return ("auction", auction);

        var recon = new ReconWindow();
        recon.Bind(session);
        yield return ("recon", recon);

        var staff = new StaffWindow();
        staff.Bind(session);
        yield return ("staff", staff);

        var finances = new FinancesWindow();
        finances.Bind(session);
        yield return ("finances", finances);

        var controls = new ControlsWindow();
        controls.Bind(session);
        yield return ("controls", controls);

        var menu = new GameMenuWindow();
        menu.Bind(session);
        yield return ("menu", menu);

        var deal = new DealWindow();
        deal.Bind(session);
        yield return ("deal", deal);
    }

    private void AddScreenButton(string text, string window, string tooltip) =>
        _screenButtons.AddChild(Ui.Button(text, () => _session?.RequestWindow(window), tooltip));

    private void BuildCatalogPanel()
    {
        _catalog = new BuildCatalog { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        AddChild(_catalog);
        _catalog.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom, LayoutPresetMode.Minsize, Margin);
        _catalog.GrowHorizontal = GrowDirection.Both;
        _catalog.GrowVertical = GrowDirection.Begin;
    }

    private void BuildPreviewLabel()
    {
        _previewLabel = new Label { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _previewLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _previewLabel.AddThemeConstantOverride("outline_size", 5);
        AddChild(_previewLabel);
    }

    private void BuildToasts()
    {
        // Bottom right, newest at the bottom, growing upward.
        _toasts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.End };
        _toasts.AddThemeConstantOverride("separation", 4);
        AddChild(_toasts);
        _toasts.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, LayoutPresetMode.Minsize, Margin);
        _toasts.GrowHorizontal = GrowDirection.Begin;
        _toasts.GrowVertical = GrowDirection.Begin;
    }

    private void BuildDebugOverlay()
    {
        _debugLabel = new Label
        {
            Visible = false,
            Position = new Vector2(Margin, TopBarHeight + 60),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _debugLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _debugLabel.AddThemeConstantOverride("outline_size", 4);
        AddChild(_debugLabel);
    }

    private void AddSpeedButton(HBoxContainer row, ButtonGroup group, GameSpeed speed, string text, string tooltip)
    {
        var button = new Button
        {
            Text = text,
            TooltipText = tooltip,
            ToggleMode = true,
            ButtonGroup = group,
            FocusMode = FocusModeEnum.None, // keep Space and number keys for the game, not the focused button
            CustomMinimumSize = new Vector2(38, 0),
        };
        button.Pressed += () => _session?.SetSpeed(speed);
        _speedButtons[speed] = button;
        row.AddChild(button);
    }

    // ------------------------------------------------------------------ refresh

    private void RefreshAll()
    {
        _shownMinute = -1;
        _shownCash = long.MinValue;
        _shownFloorplan = long.MinValue;
        RefreshSpeed();
        RefreshFloor();
        RefreshMode();
    }

    private void RefreshClock()
    {
        var sim = _session!.Sim;
        var clock = sim.Clock;
        _dateLabel.Text = clock.Date.ToString("ddd MMM d, yyyy", Culture);
        _timeLabel.Text = clock.TimeOfDay.ToString("h:mm tt", Culture);

        var hours = sim.State.StoreHours;
        (_openLabel.Text, _openLabel.Modulate) = sim.IsStoreOpen
            ? ($"OPEN till {hours.CloseTime.ToString("h tt", Culture)}", Good)
            : ("CLOSED", Bad);
    }

    private void RefreshMoney()
    {
        var sim = _session!.Sim;
        var ledger = sim.Ledger;
        if (ledger.Cash != _shownCash)
        {
            _shownCash = ledger.Cash;
            _cashLabel.Text = sim.State.Rules.Sandbox ? "Sandbox" : Ui.Money(ledger.Cash);
            _cashLabel.Modulate = ledger.Cash < 0 ? Bad : Colors.White;
        }

        if (ledger.FloorplanBalance != _shownFloorplan)
        {
            _shownFloorplan = ledger.FloorplanBalance;
            _floorplanLabel.Text = $"floorplan {Ui.Money(ledger.FloorplanBalance)} of {Ui.Money(ledger.FloorplanLimit)}";
        }
    }

    private void RefreshSpeed()
    {
        if (_session is null)
        {
            return;
        }

        foreach (var (speed, button) in _speedButtons)
        {
            button.SetPressedNoSignal(speed == _session.Runner.Speed);
        }

        _pausedLabel.Visible = _session.Runner.Speed == GameSpeed.Paused;
        _pausedLabel.Text = _session.Mode == InteractionMode.Build ? "PAUSED while building" : "PAUSED";
    }

    private void RefreshFloor()
    {
        if (_session is null)
        {
            return;
        }

        _floorLabel.Visible = _session.Sim.World.Floors.Count > 1;
        _floorLabel.Text = _session.CurrentFloor == 0 ? "Ground floor" : $"Floor {_session.CurrentFloor + 1}";
    }

    private void RefreshMode()
    {
        if (_session is null)
        {
            return;
        }

        // The button says what it does: open Build mode, or finish building.
        bool building = _session.Mode == InteractionMode.Build;
        _modeButton.Text = building ? "Done" : "Build";
        _modeButton.TooltipText = building ? "Back to playing (Tab)" : "Build mode: floors, walls, rooms, stalls, furniture (Tab). The game pauses while you build.";
        RefreshSpeed();
    }

    private void RefreshPreview()
    {
        string? text = _session!.BuildPreviewText;
        _previewLabel.Visible = text is not null;
        if (text is null)
        {
            return;
        }

        _previewLabel.Text = text;
        _previewLabel.Modulate = _session.BuildPreviewOk ? Colors.White : UiTheme.Negative;
        _previewLabel.Position = GetViewport().GetMousePosition() + new Vector2(18, 14);
    }

    private void RefreshDebug()
    {
        var session = _session!;
        var perf = session.Perf;
        var sim = session.Sim;
        _debugLabel.Text =
            $"FPS {perf.FramesPerSecond:0}   ticks/s {perf.TicksPerSecond}   {perf.MsPerTick:0.000} ms/tick   worst frame sim {perf.MaxFrameSimMs:0.00} ms\n"
            + $"tick {sim.Clock.Tick}   speed {session.Runner.Speed}{(sim.ShouldFastForward ? " (fast-forward)" : string.Empty)}   "
            + $"dropped {perf.DroppedFrames}/s   map {sim.World.Width}x{sim.World.Height}   floors {sim.World.Floors.Count}/{sim.World.MaxFloors}\n"
            + $"people {sim.People.Count}   cars {sim.Cars.Count}   walk-ins/hour {sim.ExpectedArrivalsPerHour:0.0}   reputation {sim.State.Reputation:P0}";
    }

    // ------------------------------------------------------------------ notifications

    /// <summary>
    /// Only what the player can't already see: the top bar shows the day and opening hours, and the deals list
    /// shows negotiations, so those don't get notifications. Green for good news, red for trouble.
    /// </summary>
    private void OnSimEvent(SimEvent simEvent)
    {
        (string Text, bool? Good)? note = simEvent switch
        {
            CommandRejected rejected => (rejected.Reason, false),
            CarSold sold => ($"Sold {sold.Description} for {Ui.Money(sold.Price)} ({Ui.SignedMoney(sold.Profit)})", true),
            CarStolen stolen => ($"Stolen overnight: {stolen.Description}. You lost {Ui.Money(stolen.Invested)} plus the deductible. Light poles help.", false),
            StaffHired hired => ($"{hired.Name} joined the team", true),
            StaffLeft { Quit: true } quit => ($"{quit.Name} quit: {quit.Reason.ToLowerInvariant()}", false),
            StaffLeft left => ($"{left.Name} has left", null),
            StaffNeedUnmet unmet => (unmet.What, false),
            StaffHadBadDay bad => ($"{bad.Name} had a rough day ({bad.Why}). {bad.DaysLeft} more and they quit", false),
            DefectFoundOnTestDrive defect => ($"Test drive found a problem: {defect.DefectName.ToLowerInvariant()} ({Describe(defect.CarId)})", false),
            ReconFinished recon => ($"Recon done on {Describe(recon.CarId)}: {recon.DefectsFound} found, {recon.DefectsFixed} fixed", true),
            CandidatesPosted => ("New job candidates this week (H)", null),
            AuctionWon won => ($"You bought {Describe(won.CarId)} for {Ui.Money(won.Price)}", true),
            AuctionLost { Price: 0 } => ("No bids: the car was pulled from the sale", null),
            AuctionLost lost => ($"Another dealer got it for {Ui.Money(lost.Price)}", null),
            LotInspected { Found: 0 } => ("Inspection: nothing new turned up", true),
            LotInspected found => ($"Inspection turned up {found.Found} problem{(found.Found == 1 ? string.Empty : "s")} nobody announced", false),
            AuctionListPosted => ("A new auction list is out (U)", null),
            CarNeedsStall needs => ($"{Describe(needs.CarId)} needs a free stall", false),
            CarWholesaled sold => ($"Wholesaled {sold.Description} for {Ui.Money(sold.Price)} ({Ui.SignedMoney(sold.Profit)})", sold.Profit >= 0),
            CarAged aged => ($"{Describe(aged.CarId)} has sat {aged.Days} days: cut the price or wholesale it", false),
            CashNegative negative => ($"Cash is negative! Day {negative.Days} of {negative.DaysAllowed} before the bank pulls the plug", false),
            WentBankrupt => ("BANKRUPT. The bank has closed your floorplan line. (Sandbox in Finances lets you keep playing.)", false),
            MonthStarted month => ($"{month.Previous.ToString("MMMM", Culture)} is over. Finances (F) has the results", null),
            _ => null,
        };

        if (note is { } n)
        {
            ShowToast(n.Text, n.Good);
        }
    }

    private string Describe(int carId) =>
        _session?.Sim.FindCar(carId) is { } car ? _session.Sim.Describe(car) : "A car";

    private void ShowToast(string message, bool? good)
    {
        while (_toasts.GetChildCount() >= MaxToasts)
        {
            var oldest = _toasts.GetChild(0);
            _toasts.RemoveChild(oldest);
            oldest.QueueFree();
        }

        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = UiTheme.Box(UiTheme.PanelColor, 10, 6);
        style.BorderColor = good switch { true => Good, false => Bad, _ => UiTheme.PanelBorder };
        style.BorderWidthLeft = 4;
        panel.AddThemeStyleboxOverride("panel", style);
        panel.AddChild(new Label
        {
            Text = message,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(360, 0),
        });
        panel.GetChild<Label>(0).AddThemeFontSizeOverride("font_size", 14);
        _toasts.AddChild(panel);

        var tween = panel.CreateTween();
        tween.TweenInterval(ToastSeconds);
        tween.TweenProperty(panel, "modulate:a", 0.0, 0.5);
        tween.TweenCallback(Callable.From(panel.QueueFree));
    }
}
