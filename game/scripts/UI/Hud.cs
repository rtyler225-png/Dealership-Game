using System.Globalization;
using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The always-on screen overlay: date and time, open/closed, time controls, floor buttons, mode,
/// the hovered tile, toasts for alerts, and a debug overlay (F3). Built in code for now; screens
/// with real layout work (car card, deal screen) will be scenes.
/// </summary>
public partial class Hud : Control, ISessionView
{
    private const double ToastSeconds = 4.0;
    private const int MaxToasts = 5;

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    private readonly Dictionary<GameSpeed, Button> _speedButtons = [];
    private GameSession? _session;

    private Label _dateLabel = null!;
    private Label _timeLabel = null!;
    private Label _openLabel = null!;
    private Label _floorLabel = null!;
    private Button _floorUpButton = null!;
    private Button _floorDownButton = null!;
    private Button _modeButton = null!;
    private Button _heatmapButton = null!;
    private Label _hoverLabel = null!;
    private VBoxContainer _toasts = null!;
    private PanelContainer _pausedPill = null!;
    private PanelContainer _hoverPanel = null!;
    private Label _debugLabel = null!;
    private Label _cashLabel = null!;
    private Label _floorplanLabel = null!;
    private Label _previewLabel = null!;
    private BuildCatalog _catalog = null!;
    private WindowManager _windows = null!;
    private HBoxContainer _menuRow = null!;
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
        BuildBottomRight();
        BuildBottomLeft();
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
        session.VisibilityMapToggled += () => _heatmapButton.SetPressedNoSignal(session.ShowVisibilityMap);
        session.SimulationReplaced += RefreshAll;
        session.SimEventRaised += OnSimEvent;
        session.Notified += ShowToast;
        AddMenuButton("Inventory", "inventory", "Cars in stock and pricing (I)");
        AddMenuButton("Auction", "auction", "Buy cars at this week's auction (U)");
        AddMenuButton("Recon", "recon", "Cars being inspected, fixed and detailed (K)");
        AddMenuButton("Staff", "staff", "Hire and manage staff (H)");
        AddMenuButton("Finances", "finances", "Money in and out, store policies (F)");
        AddMenuButton("Menu", "menu", "Save, load, new game, settings (Esc)");
        AddMenuButton("?", "controls", "Controls (F1)");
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
        Place(checklist, LayoutPreset.TopLeft);
        checklist.OffsetTop = 64; // below the date and cash bar, clear of the build menu at the bottom

        var tray = new DealsTray();
        AddChild(tray);
        MoveChild(tray, _windows.GetIndex());
        tray.Bind(session);
        Place(tray, LayoutPreset.BottomLeft);
        tray.OffsetBottom = -64; // above the hover readout
        tray.TakeOver += session.RequestDeal;
        MoveChild(_toasts, _windows.GetIndex()); // toasts above the checklist and tray, below windows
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

        RefreshHover();
        RefreshMoney();
        RefreshPreview();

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

    private const int ScreenMargin = 12;

    private void BuildTopBar()
    {
        var panel = Panel();
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 16);
        panel.AddChild(row);

        _dateLabel = new Label();
        _timeLabel = new Label { CustomMinimumSize = new Vector2(80, 0) };
        _openLabel = new Label();
        row.AddChild(_dateLabel);
        row.AddChild(_timeLabel);
        row.AddChild(_openLabel);
        row.AddChild(new VSeparator());
        _cashLabel = new Label { TooltipText = "Cash in the bank", MouseFilter = MouseFilterEnum.Pass };
        _floorplanLabel = new Label { TooltipText = "Floorplan loan used / credit line", MouseFilter = MouseFilterEnum.Pass, Modulate = UiTheme.Muted };
        row.AddChild(_cashLabel);
        row.AddChild(_floorplanLabel);
        Place(panel, LayoutPreset.TopLeft);

        // Screens, top right next to the toasts' corner.
        var menu = Panel();
        _menuRow = new HBoxContainer();
        _menuRow.AddThemeConstantOverride("separation", 4);
        menu.AddChild(_menuRow);
        Place(menu, LayoutPreset.TopRight);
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

    private void AddMenuButton(string text, string window, string tooltip) =>
        _menuRow.AddChild(Ui.Button(text, () => _session?.RequestWindow(window), tooltip));

    private void BuildCatalogPanel()
    {
        _catalog = new BuildCatalog { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        AddChild(_catalog);
        _catalog.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterBottom, LayoutPresetMode.Minsize, 60);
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

    private void RefreshMoney()
    {
        var ledger = _session!.Sim.Ledger;
        if (ledger.Cash != _shownCash)
        {
            _shownCash = ledger.Cash;
            _cashLabel.Text = _session.Sim.State.Rules.Sandbox ? "Sandbox (unlimited)" : Money(ledger.Cash);
            _cashLabel.Modulate = ledger.Cash < 0 ? UiTheme.Negative : Colors.White;
        }

        if (ledger.FloorplanBalance != _shownFloorplan)
        {
            _shownFloorplan = ledger.FloorplanBalance;
            _floorplanLabel.Text = $"Floorplan {Money(ledger.FloorplanBalance)} / {Money(ledger.FloorplanLimit)}";
        }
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

    public static string Money(long amount) =>
        amount < 0 ? "-$" + (-amount).ToString("N0", Culture) : "$" + amount.ToString("N0", Culture);

    private void BuildBottomRight()
    {
        var panel = Panel();
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        panel.AddChild(row);

        _modeButton = SmallButton("Play", "Switch between Play and Build mode (Tab)");
        _modeButton.Pressed += () => _session?.SetMode(_session.Mode == InteractionMode.Build ? InteractionMode.Play : InteractionMode.Build);
        _modeButton.CustomMinimumSize = new Vector2(64, 0);
        row.AddChild(_modeButton);

        var heatmap = SmallButton("Heatmap", "Show how visible each spot on the lot is to customers (V)");
        heatmap.ToggleMode = true;
        heatmap.Toggled += on =>
        {
            if (_session is not null && _session.ShowVisibilityMap != on)
            {
                _session.ToggleVisibilityMap();
            }
        };
        row.AddChild(heatmap);
        _heatmapButton = heatmap;
        row.AddChild(new VSeparator());

        _floorDownButton = SmallButton("▼", "Floor down (E or Page Down)");
        _floorDownButton.Pressed += () => _session?.ChangeFloor(-1);
        _floorLabel = new Label { CustomMinimumSize = new Vector2(64, 0), HorizontalAlignment = HorizontalAlignment.Center };
        _floorUpButton = SmallButton("▲", "Floor up (Q or Page Up)");
        _floorUpButton.Pressed += () => _session?.ChangeFloor(+1);
        row.AddChild(_floorDownButton);
        row.AddChild(_floorLabel);
        row.AddChild(_floorUpButton);
        row.AddChild(new VSeparator());

        var group = new ButtonGroup();
        AddSpeedButton(row, group, GameSpeed.Paused, "II", "Pause (Space)");
        AddSpeedButton(row, group, GameSpeed.Normal, "1x", "Normal speed (1)");
        AddSpeedButton(row, group, GameSpeed.Fast, "2x", "Fast (2)");
        AddSpeedButton(row, group, GameSpeed.Fastest, "4x", "Fastest (3)");
        Place(panel, LayoutPreset.BottomRight);
    }

    private void BuildBottomLeft()
    {
        _hoverPanel = Panel();
        _hoverPanel.MouseFilter = MouseFilterEnum.Ignore;
        _hoverLabel = new Label { Text = string.Empty, CustomMinimumSize = new Vector2(220, 0) };
        _hoverPanel.AddChild(_hoverLabel);
        Place(_hoverPanel, LayoutPreset.BottomLeft);
    }

    private void BuildToasts()
    {
        _toasts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _toasts.AddThemeConstantOverride("separation", 6);
        AddChild(_toasts);
        // Top middle, between the date bar and the screen buttons, clear of the car card on the right.
        _toasts.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, ScreenMargin);
        _toasts.GrowHorizontal = GrowDirection.Both;
        _toasts.OffsetTop = 64;
        _toasts.OffsetLeft += 100; // a little right of center: the checklist sits top left
        _toasts.OffsetRight += 100;
        _toasts.Alignment = BoxContainer.AlignmentMode.Center;

        _pausedPill = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _pausedPill.AddChild(Ui.Label("PAUSED  ·  Space to resume", UiTheme.Accent));
        AddChild(_pausedPill);
        _pausedPill.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, ScreenMargin);
        _pausedPill.GrowHorizontal = GrowDirection.Both;
    }

    private void BuildDebugOverlay()
    {
        _debugLabel = new Label
        {
            Visible = false,
            Position = new Vector2(12, 56),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _debugLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _debugLabel.AddThemeConstantOverride("outline_size", 4);
        AddChild(_debugLabel);
    }

    private PanelContainer Panel()
    {
        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        AddChild(panel);
        return panel;
    }

    /// <summary>Pins a control to a screen corner and makes it grow away from that corner as its content changes.</summary>
    private static void Place(Control control, LayoutPreset corner)
    {
        control.SetAnchorsAndOffsetsPreset(corner, LayoutPresetMode.Minsize, ScreenMargin);
        bool right = corner is LayoutPreset.TopRight or LayoutPreset.BottomRight;
        bool bottom = corner is LayoutPreset.BottomLeft or LayoutPreset.BottomRight;
        control.GrowHorizontal = right ? GrowDirection.Begin : GrowDirection.End;
        control.GrowVertical = bottom ? GrowDirection.Begin : GrowDirection.End;
    }

    private static Button SmallButton(string text, string tooltip) => new()
    {
        Text = text,
        TooltipText = tooltip,
        FocusMode = FocusModeEnum.None, // keep Space and number keys for the game, not the focused button
        CustomMinimumSize = new Vector2(36, 0),
    };

    private void AddSpeedButton(HBoxContainer row, ButtonGroup group, GameSpeed speed, string text, string tooltip)
    {
        var button = SmallButton(text, tooltip);
        button.ToggleMode = true;
        button.ButtonGroup = group;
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
        _dateLabel.Text = clock.Date.ToString("ddd, MMM d, yyyy", Culture);
        _timeLabel.Text = clock.TimeOfDay.ToString("h:mm tt", Culture);

        var hours = sim.State.StoreHours;
        if (sim.IsStoreOpen)
        {
            _openLabel.Text = $"OPEN until {hours.CloseTime.ToString("h:mm tt", Culture)}";
            _openLabel.Modulate = new Color(0.55f, 0.9f, 0.55f);
        }
        else
        {
            _openLabel.Text = "CLOSED";
            _openLabel.Modulate = new Color(0.95f, 0.6f, 0.5f);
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

        // Build mode says so in its own header.
        _pausedPill.Visible = _session.Runner.Speed == GameSpeed.Paused && _session.Mode != InteractionMode.Build;
    }

    private void RefreshFloor()
    {
        if (_session is null)
        {
            return;
        }

        _floorLabel.Text = _session.CurrentFloor == 0 ? "Ground" : $"Floor {_session.CurrentFloor + 1}";
        _floorUpButton.Disabled = !_session.CanGoUp;
        _floorDownButton.Disabled = !_session.CanGoDown;
    }

    private void RefreshMode()
    {
        if (_session is null)
        {
            return;
        }

        // The button says what it does: open Build mode, or finish building.
        _modeButton.Text = _session.Mode == InteractionMode.Build ? "Done" : "Build";
        RefreshSpeed();
    }

    private void RefreshHover()
    {
        var session = _session!;
        var grid = session.CurrentFloorGrid;
        if (session.HoveredTile is not { } tile || !grid.InBounds(tile))
        {
            _hoverPanel.Visible = false;
            return;
        }

        // What's under the mouse, most specific first: a car, an object, a stall, then the room or ground.
        var sim = session.Sim;
        var parts = new List<string>();
        if (grid.StallAt(tile) is { } stall)
        {
            if (sim.FindCar(stall.CarId) is { } car)
            {
                parts.Add($"{sim.Describe(car)}  {Ui.Money(car.StickerPrice)}  ·  {car.DaysInStock(sim.Today)} days in stock");
            }
            else
            {
                parts.Add("Empty stall");
            }

            parts.Add($"seen {sim.StallVisibility(stall) * 100:0}/100");
        }
        else if (grid.ObjectAt(tile) is { } placed && session.Content.Objects.TryGet(placed.DefId, out var def))
        {
            parts.Add(def.Name);
        }

        var room = sim.RoomsOn(grid.Level).RoomAt(tile);
        if (room?.TypeId is { } roomType && session.Content.Rooms.TryGet(roomType, out var roomDef))
        {
            parts.Add(roomDef.Name);
        }
        else if (room is not null)
        {
            parts.Add("Room (no furniture yet)");
        }
        else
        {
            parts.Add(session.Content.FloorType(grid.GetFloor(tile))?.Name ?? "Ground");
        }

        if (!sim.World.LotBounds.Contains(tile))
        {
            parts.Add("not your lot");
        }

        _hoverLabel.Text = string.Join("  ·  ", parts);
        _hoverPanel.Visible = true;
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

    // ------------------------------------------------------------------ toasts

    private void OnSimEvent(SimEvent simEvent)
    {
        string? message = simEvent switch
        {
            StoreOpened => "The store is open",
            StoreClosed => "The store has closed for the day",
            DayStarted day => day.Date.ToString("dddd, MMMM d", Culture),
            CommandRejected rejected => rejected.Reason,
            CarSold sold => $"SOLD! {sold.Description} for {Ui.Money(sold.Price)} ({Ui.SignedMoney(sold.Profit)})",
            CarStolen stolen => $"STOLEN overnight: {stolen.Description}. You lost {Ui.Money(stolen.Invested)} plus the  deductible. Light poles help.",
            DealStarted started => $"Negotiating on {Describe(started.CarId)}. Take over from the deals list if you like",
            StaffHired hired => $"{hired.Name} joined the team",
            StaffLeft { Quit: true } quit => $"{quit.Name} quit: {quit.Reason.ToLowerInvariant()}",
            StaffLeft left => $"{left.Name} has left",
            StaffNeedUnmet unmet => unmet.What,
            DefectFoundOnTestDrive defect => $"Test drive found a problem: {defect.DefectName.ToLowerInvariant()} ({Describe(defect.CarId)})",
            ReconFinished recon => $"Recon done on {Describe(recon.CarId)}: {recon.DefectsFound} found, {recon.DefectsFixed} fixed",
            CandidatesPosted => "New job candidates are available (H)",
            AuctionWon won => $"Won at auction: {Describe(won.CarId)} for {Ui.Money(won.Price)}",
            AuctionLost { Price: 0 } => "No bids: the car was pulled from the sale",
            AuctionLost lost => $"Another dealer got it for {Ui.Money(lost.Price)}",
            LotInspected { Found: 0 } => "Inspection: nothing new turned up",
            LotInspected found => $"Inspection turned up {found.Found} problem{(found.Found == 1 ? string.Empty : "s")} the auction didn't announce",
            AuctionListPosted => "A new auction list is out (U)",
            StaffHadBadDay bad => $"{bad.Name} had a rough day ({bad.Why}). {bad.DaysLeft} more and they quit",
            CarNeedsStall needs => $"{Describe(needs.CarId)} needs a free stall",
            CarWholesaled sold => $"Wholesaled {sold.Description} for {Ui.Money(sold.Price)} ({Ui.SignedMoney(sold.Profit)})",
            CarAged aged => $"{Describe(aged.CarId)} has been in stock {aged.Days} days",
            CashNegative negative => $"Cash is negative! Day {negative.Days} of {negative.DaysAllowed} before the bank pulls the plug",
            WentBankrupt => "BANKRUPT. The bank has closed your floorplan line. (Sandbox mode lets you keep playing.)",
            MonthStarted month => $"{month.Previous.ToString("MMMM", Culture)} is over. See Finances (F) for the results",
            _ => null,
        };

        if (message is not null)
        {
            ShowToast(message);
        }
    }

    private string Describe(int carId) =>
        _session?.Sim.FindCar(carId) is { } car ? _session.Sim.Describe(car) : "A car";

    private void ShowToast(string message)
    {
        while (_toasts.GetChildCount() >= MaxToasts)
        {
            var oldest = _toasts.GetChild(0);
            _toasts.RemoveChild(oldest);
            oldest.QueueFree();
        }

        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        panel.AddChild(new Label
        {
            Text = message,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(420, 0),
        });
        _toasts.AddChild(panel);

        var tween = panel.CreateTween();
        tween.TweenInterval(ToastSeconds);
        tween.TweenProperty(panel, "modulate:a", 0.0, 0.5);
        tween.TweenCallback(Callable.From(panel.QueueFree));
    }
}
