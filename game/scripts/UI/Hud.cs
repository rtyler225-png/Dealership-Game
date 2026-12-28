using System.Globalization;
using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The screen overlay, laid out like Software Inc, The Sims and RimWorld:
/// <list type="bullet">
/// <item>a dock along the bottom: the LIVE / BUILD switch on the left; in Live mode the management tabs, in Build
/// mode the build tray above it; the clock and speed buttons on the right;</item>
/// <item>money, top left; Menu and help, top right; alerts and deals that need you, down the right edge;</item>
/// <item>one panel at a time (a screen or the selected car) opens above the dock on the left;</item>
/// <item>the next getting-started tip, top center, until they're all done.</item>
/// </list>
/// </summary>
public partial class Hud : Control, ISessionView
{
    private const double ToastSeconds = 6.0;
    private const int MaxToasts = 5;
    private const int Margin = 10;

    /// <summary>Height of the bottom dock; panels open above it.</summary>
    public const int DockHeight = 68;

    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    private static readonly (string Window, string Text, string Key, string Tip)[] Screens =
    [
        ("inventory", "Cars", "I", "Every car you own, its price and what you'd make"),
        ("auction", "Auction", "U", "Buy cars from the auction"),
        ("staff", "Staff", "H", "Hire and manage staff"),
        ("recon", "Repairs", "K", "Inspections, repairs and detailing"),
        ("finances", "Money", "F", "Are you making money? Profit, costs and loans"),
        ("analytics", "Analytics", "Y", "Charts, spreadsheets, conversion funnel and staff ROI"),
        ("policies", "Policies", "P", "Rules for the whole store: trade-ins, loans, new arrivals and default repairs"),
        ("catalog", "Wiki", "C", "Explore makers, models, rival dealers and known problems"),
        ("market", "Market", "M", "Which kinds of cars are in demand, parts prices and the news"),
    ];

    private readonly Dictionary<GameSpeed, Button> _speedButtons = [];
    private readonly Dictionary<string, Button> _screenTabs = [];
    private GameSession? _session;

    private Button _liveButton = null!;
    private Button _buildButton = null!;
    private HBoxContainer _liveTabs = null!;
    private Label _buildHint = null!;
    private Label _dateLabel = null!;
    private Label _timeLabel = null!;
    private Label _openLabel = null!;
    private Label _floorLabel = null!;
    private Label _cashLabel = null!;
    private Button _cashWarning = null!;
    private Label _floorplanLabel = null!;
    private Label _repLabel = null!;
    private Button _creditButton = null!;
    private Button _cityButton = null!;
    private Button _tickerButton = null!;
    private string _shownHeadline = string.Empty;
    private string _shownCityText = string.Empty;
    private VBoxContainer _toasts = null!;
    private Control _bankruptModal = null!;
    private Label _bankruptStats = null!;

    /// <summary>Inside a bulk action: per-car alerts are folded into one summary (wholesale totals add up here).</summary>
    private bool _inBulk;
    private long _bulkPrice, _bulkProfit;
    private int _bulkNoSpace;
    private int _bulkHeld;
    private int _bulkWon, _bulkFlagged;
    private Label _debugLabel = null!;
    private Label _previewLabel = null!;
    private BuildCatalog _catalog = null!;
    private WindowManager _windows = null!;
    private DeskWindow _desk = null!;
    private FinancesWindow _finances = null!;
    private ContextMenu _contextMenu = null!;
    private long _shownMinute = -1;
    private long _shownCash = long.MinValue;
    private long _shownFloorplan = long.MinValue;
    private long _shownFloorplanLimit = long.MinValue;
    private int _shownCredit = -1;
    private int _shownDeskAlerts = -1;
    private double _cashWarningRefresh;

    public override void _Ready()
    {
        // The HUD covers the screen but lets clicks through to the world except over its panels.
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Create();
        BuildMoney();
        BuildCorner();
        BuildToasts();
        BuildCatalogPanel();
        BuildDock();
        BuildDebugOverlay();
        _debugLabel.Visible = OS.GetCmdlineUserArgs().Contains("--debug");
        _windows = new WindowManager();
        AddChild(_windows);
        BuildBankruptOverlay();
        _contextMenu = new ContextMenu { Name = "ContextMenu" };
        AddChild(_contextMenu);
        BuildPreviewLabel();
    }

    public void Bind(GameSession session)
    {
        _session = session;
        _contextMenu.Bind(session);
        session.SpeedChanged += RefreshSpeed;
        session.FloorChanged += RefreshFloor;
        session.ModeChanged += RefreshMode;
        session.ToolChanged += RefreshBuildHint;
        session.SimulationReplaced += RefreshAll;
        session.SimEventRaised += OnSimEvent;
        session.Notified += message => ShowToast(message, null);

        _catalog.Bind(session);
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--build=", StringComparison.Ordinal)) is { } buildArg
            && int.TryParse(buildArg["--build=".Length..], out int tab))
        {
            session.SetMode(InteractionMode.Build);
            _catalog.ShowCategoryAt(tab);
        }

        var goals = new GoalsPanel();
        AddChild(goals);
        MoveChild(goals, _windows.GetIndex());
        goals.Bind(session);
        goals.OpenBuildLot = () =>
        {
            session.SetMode(InteractionMode.Build);
            _catalog.ShowCategoryAt(0); // Lot
        };
        goals.OpenBuildRooms = () =>
        {
            session.SetMode(InteractionMode.Build);
            _catalog.ShowCategoryAt(1); // Rooms
        };
        goals.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop, LayoutPresetMode.Minsize, Margin);
        goals.GrowHorizontal = GrowDirection.Both;

        // One-time introductions to deeper systems, in the middle of the screen.
        var intro = new IntroCards();
        AddChild(intro);
        MoveChild(intro, _windows.GetIndex());
        intro.Bind(session);
        intro.SetAnchorsAndOffsetsPreset(LayoutPreset.Center, LayoutPresetMode.Minsize);
        intro.GrowHorizontal = GrowDirection.Both;
        intro.GrowVertical = GrowDirection.Both;

        // Deals that need you: bottom of the right-hand column, just above the clock.
        var tray = new DealsTray();
        AddChild(tray);
        MoveChild(tray, _windows.GetIndex());
        tray.Bind(session);
        tray.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight, LayoutPresetMode.Minsize, Margin);
        tray.OffsetBottom = -(DockHeight + Margin);
        tray.GrowHorizontal = GrowDirection.Begin;
        tray.GrowVertical = GrowDirection.Begin;
        tray.TakeOver += session.RequestDeal;
        tray.OpenPrivateOffer += session.RequestPrivateOffer;

        MoveChild(_toasts, _windows.GetIndex());
        _windows.Bind(session, CreateWindows(session));
        _windows.OpenChanged += RefreshTabs;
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
            bool market = IntroCards.MarketOpen(_session.Sim);
            _screenTabs["market"].Visible = market;
            _tickerButton.Visible = market;
        }

        RefreshMoney(delta);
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

    /// <summary>The dock: mode switch, screen tabs (Live) or a build hint (Build), and the clock with speed.</summary>
    private void BuildDock()
    {
        var dock = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        var style = UiTheme.Box(UiTheme.PanelColor, 6, 8);
        style.SetCornerRadiusAll(0);
        style.BorderColor = UiTheme.PanelBorder;
        style.BorderWidthTop = 1;
        dock.AddThemeStyleboxOverride("panel", style);
        AddChild(dock);
        dock.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        dock.OffsetTop = -DockHeight;
        dock.CustomMinimumSize = new Vector2(0, DockHeight);

        var row = Ui.Row(3);
        dock.AddChild(row);

        // Live / Build, like The Sims and Software Inc.
        var group = new ButtonGroup();
        _liveButton = UiTheme.Mode(new Button { Text = "LIVE", ButtonGroup = group, TooltipText = "Run the store (Tab switches)" });
        _buildButton = UiTheme.Mode(new Button { Text = "BUILD", ButtonGroup = group, TooltipText = "Build: floors, walls, rooms, parking spaces, furniture. The game pauses. (Tab switches)" });
        _liveButton.CustomMinimumSize = new Vector2(72, 0);
        _buildButton.CustomMinimumSize = new Vector2(72, 0);
        _liveButton.Pressed += () => _session?.SetMode(InteractionMode.Play);
        _buildButton.Pressed += () => _session?.SetMode(InteractionMode.Build);
        row.AddChild(Ui.Row(2, _liveButton, _buildButton));
        row.AddChild(Spacer(4));

        row.AddChild(ScreenTab("desk", "Dealership Desk", "See what needs attention and review recent trading days (O)"));

        // The other management screens are tucked away while building.
        _liveTabs = Ui.Row(2);
        foreach (var (window, text, key, tip) in Screens)
        {
            _liveTabs.AddChild(ScreenTab(window, text, $"{tip} ({key})"));
        }

        row.AddChild(_liveTabs);

        // Build: a reminder of the keys (the tray above has everything else).
        _buildHint = Ui.Label(BuildHint, UiTheme.Muted, 14);
        _buildHint.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _buildHint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _buildHint.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        row.AddChild(_buildHint);

        var liveSpacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(liveSpacer);
        _liveTabs.VisibilityChanged += () => liveSpacer.Visible = _liveTabs.Visible;

        // The clock, then speed.
        _dateLabel = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _openLabel = Ui.Label(string.Empty, null, 13);
        _timeLabel = Ui.Label(string.Empty, UiTheme.TextPrimary, 20);
        _floorLabel = Ui.Label(string.Empty, UiTheme.Muted, 13);
        var clock = Ui.Column(-2, Ui.Row(8, _dateLabel, _floorLabel), Ui.Row(10, _timeLabel, _openLabel));
        clock.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(clock);
        row.AddChild(Spacer(4));

        var speeds = Ui.Row(2);
        var speedGroup = new ButtonGroup();
        AddSpeedButton(speeds, speedGroup, GameSpeed.Paused, "II", "Pause (Space)");
        AddSpeedButton(speeds, speedGroup, GameSpeed.Normal, "1×", "Normal speed (1)");
        AddSpeedButton(speeds, speedGroup, GameSpeed.Fast, "2×", "Double speed (2)");
        AddSpeedButton(speeds, speedGroup, GameSpeed.Fastest, "4×", "Quadruple speed (3)");
        AddSpeedButton(speeds, speedGroup, GameSpeed.VeryFast, "8×", "Eight times normal speed (4)");
        speeds.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(speeds);
    }

    private Button ScreenTab(string window, string text, string tooltip)
    {
        var tab = UiTheme.Tab(new Button { Text = text, TooltipText = tooltip }, padX: 6);
        tab.Pressed += () =>
        {
            _session?.RequestWindow(window);
            tab.SetPressedNoSignal(_windows.IsOpen(window));
        };
        _screenTabs[window] = tab;
        return tab;
    }

    /// <summary>Money, top left: cash big, then the floorplan line and reputation.</summary>
    private void BuildMoney()
    {
        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Pass };
        panel.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.PanelColor with { A = 0.85f }, 12, 8));
        AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.TopLeft, LayoutPresetMode.Minsize, Margin);

        _cashLabel = Ui.Label(string.Empty, UiTheme.TextPrimary, 22);
        _cashWarning = UiTheme.Ghost(Ui.Button("", () =>
        {
            if (_session?.Sim.Ledger.Cash < 0) _session.ShowCredit();
            else _session?.RequestWindow("finances");
        }, "Open Money to see cash, bank loan options and the next seven days of bills"));
        _cashWarning.Alignment = HorizontalAlignment.Left;
        _cashWarning.Modulate = UiTheme.Accent;
        _cashWarning.Hide();
        _floorplanLabel = Ui.Label(string.Empty, UiTheme.Muted, 13);
        Ui.Explain(_floorplanLabel, Glossary.Explain("Car loan")!);
        _repLabel = Ui.Label(string.Empty, UiTheme.Muted, 13);
        Ui.Explain(_repLabel, Glossary.Explain("Reputation")!);
        _creditButton = UiTheme.Ghost(Ui.Button("", () => _session?.ShowCredit(),
            "Business credit score (300–850). Scales your car loan limit, bank loan eligibility, and APR."));
        _creditButton.AddThemeFontSizeOverride("font_size", 13);
        _cityButton = UiTheme.Ghost(Ui.Button("", () => _session?.ShowAnalyticsTab(4),
            "Live metro population, road traffic/hr, and local marketing campaigns (City & Demographics)."));
        _cityButton.AddThemeFontSizeOverride("font_size", 12);
        _cityButton.Alignment = HorizontalAlignment.Left;
        _tickerButton = UiTheme.Ghost(Ui.Button("Market steady", () => _session?.RequestWindow("market"), "What's happening in the car market (M)"));
        _tickerButton.Alignment = HorizontalAlignment.Left;
        _tickerButton.AddThemeFontSizeOverride("font_size", 12);
        _tickerButton.CustomMinimumSize = new Vector2(260, 0);
        _tickerButton.ClipText = true;
        _tickerButton.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        panel.AddChild(Ui.Column(0, _cashLabel, _cashWarning, _floorplanLabel, Ui.Row(10, _repLabel, _creditButton), _cityButton, _tickerButton));
    }

    /// <summary>Menu and help, top right.</summary>
    private void BuildCorner()
    {
        var row = Ui.Row(4,
            UiTheme.Ghost(Ui.Button("?", () => _session?.RequestWindow("controls"), "Every control (F1)")),
            UiTheme.Ghost(Ui.Button("Menu", () => _session?.RequestWindow("menu"), "Save, load, new game, settings (Esc)")));
        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop };
        panel.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.PanelColor with { A = 0.85f }, 4, 4));
        panel.AddChild(row);
        AddChild(panel);
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight, LayoutPresetMode.Minsize, Margin);
        panel.GrowHorizontal = GrowDirection.Begin;
    }

    private static Control Spacer(float width) => new() { CustomMinimumSize = new Vector2(width, 0) };

    private IEnumerable<(string, HudWindow)> CreateWindows(GameSession session)
    {
        _desk = new DeskWindow();
        _desk.Bind(session);
        yield return ("desk", _desk);

        var inventory = new InventoryWindow();
        inventory.Bind(session);
        yield return ("inventory", inventory);

        var auction = new AuctionWindow();
        auction.Bind(session);
        session.AuctionHouseRequested += house => { session.ShowWindow("auction"); auction.ShowHouse(house); };
        yield return ("auction", auction);

        var recon = new ReconWindow();
        recon.Bind(session);
        yield return ("recon", recon);

        var staff = new StaffWindow();
        staff.Bind(session);
        yield return ("staff", staff);

        var catalog = new WikiWindow();
        catalog.Bind(session);
        yield return ("catalog", catalog);

        var market = new MarketWindow();
        market.Bind(session);
        session.MarketTabRequested += parts => { session.ShowWindow("market"); market.ShowTab(parts); };
        yield return ("market", market);

        var finances = new FinancesWindow();
        _finances = finances;
        finances.Bind(session);
        session.LoanShowRequested += id => { session.ShowWindow("finances"); finances.ShowLoans(id); };
        session.ComebacksRequested += () => { session.ShowWindow("finances"); finances.ShowComebacks(); };
        session.CreditRequested += () => { session.ShowWindow("finances"); finances.ShowCredit(); };
        yield return ("finances", finances);

        var analytics = new AnalyticsWindow();
        analytics.Bind(session);
        session.AnalyticsTabRequested += tab => { session.ShowWindow("analytics"); analytics.ShowTab(tab); };
        yield return ("analytics", analytics);

        ColumnChooser.OpenMenu = session.ShowContextMenu;
        var policies = new PoliciesWindow();
        policies.Bind(session, () => finances.ShowLoans());
        session.PoliciesTabRequested += tab => { session.ShowWindow("policies"); policies.ShowTab(tab); };
        yield return ("policies", policies);

        var factory = new FactoryStockWindow(); factory.Bind(session); yield return ("factory", factory);
        var settings = new SettingsWindow(); settings.Bind(GetTree().Root, session); yield return ("settings", settings);
        var save = new SaveWindow(); save.Bind(session); yield return ("save", save);
        var controls = new ControlsWindow();
        controls.Bind(session);
        yield return ("controls", controls);

        var menu = new GameMenuWindow();
        menu.Bind(session);
        yield return ("menu", menu);

        var deal = new DealWindow();
        deal.Bind(session);
        yield return ("deal", deal);

        var privateOffer = new PrivateOfferWindow();
        privateOffer.Bind(session);
        yield return ("private_offer", privateOffer);
    }

    /// <summary>The build tray sits right on top of the dock, full width, like the Sims' build mode.</summary>
    private void BuildCatalogPanel()
    {
        _catalog = new BuildCatalog { MouseFilter = MouseFilterEnum.Stop, Visible = false };
        AddChild(_catalog);
        _catalog.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _catalog.OffsetBottom = -DockHeight;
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
        // Down the right edge under Menu, newest at the top, like RimWorld's letters.
        _toasts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _toasts.AddThemeConstantOverride("separation", 4);
        AddChild(_toasts);
        _toasts.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight, LayoutPresetMode.Minsize, Margin);
        _toasts.OffsetTop = 56;
        _toasts.GrowHorizontal = GrowDirection.Begin;
    }

    private void BuildDebugOverlay()
    {
        _debugLabel = new Label
        {
            Visible = false,
            Position = new Vector2(Margin, 110),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _debugLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _debugLabel.AddThemeConstantOverride("outline_size", 4);
        AddChild(_debugLabel);
    }

    private void AddSpeedButton(HBoxContainer row, ButtonGroup group, GameSpeed speed, string text, string tooltip)
    {
        var button = UiTheme.Tab(new Button { Text = text, TooltipText = tooltip, ButtonGroup = group }, padX: 6);
        button.CustomMinimumSize = new Vector2(30, 0);
        button.Pressed += () => _session?.ChooseSpeed(speed); // in Build mode this also goes back to Live
        _speedButtons[speed] = button;
        row.AddChild(button);
    }

    // ------------------------------------------------------------------ refresh

    private void RefreshAll()
    {
        foreach (var toast in _toasts.GetChildren())
        {
            _toasts.RemoveChild(toast);
            toast.QueueFree();
        }
        _shownMinute = -1;
        _shownCash = long.MinValue;
        _shownFloorplan = long.MinValue;
        _shownFloorplanLimit = long.MinValue;
        _shownCredit = -1;
        _shownDeskAlerts = -1;
        _cashWarningRefresh = 0;
        RefreshSpeed();
        RefreshFloor();
        RefreshMode();
        RefreshTabs();
    }

    private void RefreshTabs()
    {
        foreach (var (window, tab) in _screenTabs)
        {
            tab.SetPressedNoSignal(_windows.IsOpen(window));
        }
    }

    private void RefreshClock()
    {
        var sim = _session!.Sim;
        var clock = sim.Clock;
        string weekday = clock.DayOfWeek.ToString()[..3];
        _dateLabel.Text = $"{weekday} · {clock.CurrentDate.FormatCompact(clock.DaysPerMonth)}";
        _timeLabel.Text = clock.TimeOfDay.ToString("h:mm tt", Culture);
        var hours = sim.State.StoreHours;
        (_openLabel.Text, _openLabel.Modulate) = sim.IsStoreOpen
            ? ($"open till {hours.CloseTime.ToString("h tt", Culture)}", UiTheme.Positive)
            : ("closed", UiTheme.Negative);
    }

    private void RefreshMoney(double delta)
    {
        var sim = _session!.Sim;
        var ledger = sim.Ledger;
        if (ledger.Cash != _shownCash)
        {
            _shownCash = ledger.Cash;
            _cashLabel.Text = sim.State.Rules.Sandbox ? "Sandbox" : Ui.Money(ledger.Cash);
            _cashLabel.Modulate = ledger.Cash < 0 ? UiTheme.Negative : Colors.White;
        }

        _cashWarningRefresh -= delta;
        if (_cashWarningRefresh <= 0)
        {
            _cashWarningRefresh = 0.25;
            var outlook = sim.GetCashOutlook();
            bool bankrupt = sim.State.Rules.Bankrupt;
            _cashWarning.Visible = !sim.State.Rules.Sandbox
                && (bankrupt || ledger.Cash < 0 || outlook.CashAfterBills < 0);
            if (_cashWarning.Visible)
            {
                if (bankrupt)
                {
                    _cashWarning.Text = "BANKRUPT — GAME OVER";
                    _cashWarning.Modulate = UiTheme.Negative;
                }
                else if (ledger.Cash < 0)
                {
                    int daysLeft = Math.Max(1, sim.Content.Balance.Career.BankruptcyDaysNegativeCash - ledger.DaysNegativeCash);
                    _cashWarning.Text = $"In the red · {daysLeft}d to bankruptcy";
                    _cashWarning.Modulate = UiTheme.Negative;
                }
                else
                {
                    _cashWarning.Text = $"Bills ahead · short {Ui.Money(-outlook.CashAfterBills)}";
                    _cashWarning.Modulate = UiTheme.Accent;
                }
            }

            int urgent = CountUrgentDeskItems(sim);
            if (urgent != _shownDeskAlerts && _screenTabs.TryGetValue("desk", out var deskTab))
            {
                _shownDeskAlerts = urgent;
                deskTab.Text = urgent > 0 ? $"Dealership Desk ({urgent})" : "Dealership Desk";
            }
        }

        if (ledger.FloorplanBalance != _shownFloorplan || ledger.FloorplanLimit != _shownFloorplanLimit)
        {
            _shownFloorplan = ledger.FloorplanBalance;
            _shownFloorplanLimit = ledger.FloorplanLimit;
            _floorplanLabel.Text = $"Car loan {Ui.Money(ledger.FloorplanBalance)}  ·  can borrow {Ui.Money(Math.Max(0, ledger.FloorplanLimit - ledger.FloorplanBalance))} more";
        }

        if (ledger.CreditScore != _shownCredit)
        {
            _shownCredit = ledger.CreditScore;
            double ratio = Math.Clamp((ledger.CreditScore - Ledger.MinCreditScore) / (double)(Ledger.MaxCreditScore - Ledger.MinCreditScore), 0, 1);
            _creditButton.Text = $"Credit {ledger.CreditScore} · {BankLoans.CreditRating(ledger.CreditScore)}";
            _creditButton.Modulate = UiTheme.Rate(ratio);
        }

        if (_bankruptModal is not null)
        {
            bool showGameOver = sim.State.Rules.Bankrupt && !sim.State.Rules.Sandbox;
            if (showGameOver && !_bankruptModal.Visible)
            {
                int sold = ledger.Disposals.Count(d => d.Kind == DealershipTycoon.Sim.Economy.DisposalKind.Retail);
                _bankruptStats.Text =
                    $"Days operated: {sim.Today + 1}\n"
                    + $"Retail cars sold: {sold}\n"
                    + $"Final cash: {Ui.Money(ledger.Cash)}\n"
                    + $"Final business credit: {ledger.CreditScore} / 850";
            }
            _bankruptModal.Visible = showGameOver;
        }

        _repLabel.Text = $"Reputation {sim.State.Reputation * 100:0}";
        int cityPop = sim.City.TotalPopulation;
        double trafficHr = DealershipTycoon.Sim.City.CitySystem.CurrentRoadTrafficPerHour(sim);
        int activeAds = sim.City.Campaigns.Count(c => c.Active);
        string cityText = $"City {cityPop / 1000.0:0.0}k · {trafficHr:0}/hr road" + (activeAds > 0 ? $" · {activeAds} ad{(activeAds == 1 ? "" : "s")}" : "");
        if (cityText != _shownCityText)
        {
            _shownCityText = cityText;
            _cityButton.Text = cityText;
        }
        string latestNews = sim.Market.News.Count > 0 ? sim.Market.News[0].Headline : "Market calm";
        string tickerText = $"News: {latestNews}";
        if (tickerText != _shownHeadline)
        {
            _shownHeadline = tickerText;
            _tickerButton.Text = tickerText;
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
    }

    private void RefreshFloor()
    {
        if (_session is null)
        {
            return;
        }

        _floorLabel.Visible = _session.Sim.World.Floors.Count > 1;
        _floorLabel.Text = _session.CurrentFloor == 0 ? "· ground floor" : $"· floor {_session.CurrentFloor + 1}";
    }

    private const string BuildHint = "Click a thing to move it  ·  hold Ctrl to demolish  ·  R rotate  ·  right-click cancel";

    private void RefreshBuildHint() => _buildHint.Text = _session?.Tool?.Kind switch
    {
        Building.BuildToolKind.Demolish => "Demolishing: click a thing, or drag a box  ·  right-click to stop",
        Building.BuildToolKind.Land => "Buying land: click an outlined strip  ·  right-click to stop",
        _ => BuildHint,
    };

    private void RefreshMode()
    {
        if (_session is null)
        {
            return;
        }

        bool building = _session.Mode == InteractionMode.Build;
        _liveButton.SetPressedNoSignal(!building);
        _buildButton.SetPressedNoSignal(building);
        _liveTabs.Visible = !building;
        _buildHint.Visible = building;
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

    // ------------------------------------------------------------------ alerts

    /// <summary>
    /// Only what the player can't already see: the clock shows the day and opening hours, and the deals list shows
    /// negotiations. Green edge for good news, red for trouble.
    /// </summary>
    private void OnSimEvent(SimEvent simEvent)
    {
        switch (simEvent)
        {
            case BulkActionStarted:
                _inBulk = true;
                _bulkPrice = _bulkProfit = 0;
                _bulkWon = _bulkFlagged = _bulkNoSpace = _bulkHeld = 0;
                return;
            case BulkActionFinished finished:
                _inBulk = false;
                ShowToast(BulkSummary(finished), finished.Done == 0 ? false : finished.Skipped.Count == 0 ? true : null);
                return;
            case CarWholesaled sale when _inBulk:
                _bulkPrice += sale.Price;
                _bulkProfit += sale.Profit;
                return;
            case AuctionWon won when _inBulk:
                _bulkWon++;
                _bulkPrice += won.Price + _session!.Sim.BuyerFeeFor(won.Price);
                return;
            case LotInspected inspected when _inBulk:
                _bulkFlagged += inspected.Found + inspected.SymptomsFound > 0 ? 1 : 0;
                return;
            case NoSpaceToMoveTo when _inBulk:
                _bulkNoSpace++;
                return;
            case ArrivalHeldOffSale when _inBulk:
                _bulkHeld++;
                return;
            case not CommandRejected when _inBulk:
                return;
        }

        (string Text, bool? Good)? note = simEvent switch
        {
            CommandRejected rejected => (rejected.Reason, false),
            CarSold { LoanId: > 0 } lent when _session?.Sim.Loans.FirstOrDefault(l => l.Id == lent.LoanId) is { } loan =>
                ($"Sold {lent.Description} to {loan.BuyerName} on a store loan: {Ui.Money(loan.DownPayment)} down, "
                    + $"{Ui.Money(loan.Financed)} more in {loan.PaymentsDue} payments", true),
            CarSold sold => ($"Sold {sold.Description} for {Ui.Money(sold.Price)} ({Ui.SignedMoney(sold.Profit)})", true),
            LoanPaymentMissed missed => ($"{missed.BuyerName} missed a payment on the {missed.Description}", false),
            LoanPaidOff paid => ($"{paid.BuyerName} paid off the {paid.Description}", true),
            CarTowDispatched tow => ($"Sent a tow company for the {tow.Description} from {tow.BuyerName} ({Ui.Money(tow.Fee)}). It arrives in {DealershipTycoon.Sim.Systems.StoreLoans.HiredTowDays} days if it can be found", null),
            CarRepossessed repo => ($"Repossessed the {repo.Description} from {repo.BuyerName}. It's back in stock and needs the shop", null),
            LoanCarLost gone => ($"{gone.BuyerName} and the {gone.Description} can't be found. You wrote off {Ui.Money(gone.Unpaid)}", false),
            CarStolen stolen => ($"Stolen overnight: {stolen.Description}. You lost {Ui.Money(stolen.Invested)} plus the deductible. Light poles help.", false),
            StaffHired hired => ($"{hired.Name} joined the team", true),
            StaffSkillImproved up => ($"{up.Name} improved their skills to {up.NewSkill}/100", true),
            StaffLeft { Quit: true } quit => ($"{quit.Name} quit: {quit.Reason.ToLowerInvariant()}", false),
            StaffLeft left => ($"{left.Name} has left", null),
            StaffNeedUnmet unmet => (unmet.What, false),
            StaffHadBadDay bad => ($"{bad.Name} had a rough day ({bad.Why}). {bad.DaysLeft} more and they quit", false),
            DefectFoundOnTestDrive defect => (
                $"Test drive found a problem: {defect.DefectName.ToLowerInvariant()} ({Describe(defect.CarId)})"
                + (_session?.Sim.FindCar(defect.CarId) is { } dCar && _session.Sim.Guide.IsPricedHigh(dCar)
                    ? $" — asking price is now above guide ({Ui.Money(_session.Sim.Guide.Retail(dCar))}); click to reprice or repair."
                    : string.Empty), false),
            ReconQueued queued => ($"Queued {Describe(queued.CarId)} for {(queued.FullInspection ? "full inspection" : "inspection and repairs")}. "
                + (_session?.Runner.Speed == GameSpeed.Paused ? "Time is paused: press Play to start work." : _session?.Sim.IsStoreOpen == false ? "Your mechanic starts when the store opens." : "Open Repairs to follow progress."), true),
            ReconFinished recon => (ShopFinishedText(recon), true),
            CandidatesPosted => ("New job candidates this week (H)", null),
            AuctionWon won => ($"You bought {Describe(won.CarId)} for {Ui.Money(won.Price)}", true),
            AuctionLost { Price: 0 } => ("No bids: the car was pulled from the sale", null),
            AuctionLost lost => ($"Another dealer got it for {Ui.Money(lost.Price)}", null),
            LotInspected { Found: 0, SymptomsFound: 0 } => ("Inspection: nothing new turned up", true),
            LotInspected { Found: 0 } symOnly => ($"Inspection noted {symOnly.SymptomsFound} symptom{(symOnly.SymptomsFound == 1 ? string.Empty : "s")}", null),
            LotInspected found => ($"Inspection turned up {found.Found} problem{(found.Found == 1 ? string.Empty : "s")} nobody announced", false),
            CarCameBack { Concealed: true } hid => ($"Comeback: the buyer of the {hid.Description} found the {hid.Problem.ToLowerInvariant()} "
                + $"you kept quiet about. You paid {Ui.Money(hid.Cost)} for the repair and their costs, and word gets around.", false),
            ConcealedProblemSpotted spotted => ($"A customer found the {spotted.Problem.ToLowerInvariant()} you didn't mention on the "
                + $"{Describe(spotted.CarId)} during a test drive. They'll pay less, and your reputation took a small hit.", false),
            ComplaintFiled complaint => ($"The buyer of the {complaint.Description} complained to the state: a {Ui.Money(complaint.Fine)} fine. "
                + $"{complaint.ComplaintsThisYear} of {DealershipTycoon.Sim.Systems.Comebacks.ComplaintsForSuspension} complaints this year before a licence suspension.", false),
            LicenceSuspended => ($"The state suspended your dealer licence for {DealershipTycoon.Sim.Systems.Comebacks.SuspensionDays} days: "
                + "no customers until it ends. Tell buyers about known problems to stay clear of this.", false),
            CarCameBack back => ($"Comeback: the buyer of the {back.Description} is back with {back.Problem.ToLowerInvariant()}. "
                + (back.Guide == DealershipTycoon.Sim.Inventory.BuyersGuide.Warranty30 ? $"Under warranty: you paid {Ui.Money(back.Cost)}."
                    : back.StorePaid ? $"Sold As Is; you paid {Ui.Money(back.Cost)} as goodwill."
                    : $"Sold As Is and the {Ui.Money(back.Cost)} repair is over your goodwill limit, so you said no. Your reputation took a hit."),
                back.StorePaid ? null : false),
            CarJumpStarted jumped => ($"Jump-started {Describe(jumped.CarId)}", true),
            ReconApprovalNeeded { RepairAdvantage: long gain, MinimumAdvantage: long minimum } app =>
                ($"{Describe(app.CarId)} needs approval. Repair advantage {Ui.SignedMoney(gain)} is below your {Ui.Money(minimum)} minimum.", false),
            ReconApprovalNeeded app => ($"Your mechanic estimates {Ui.Money(app.EstimatedCost)} to fix {Describe(app.CarId)}. Its retail value is {Ui.Money(app.RetailValue)}.", false),
            KnownIssueDiscovered issue => ($"Your mechanics learned a common problem: {issue.Name}. They'll spot it more easily now", true),
            AuctionListPosted => ("A new auction list is out (U)", null),
            CarNeedsStall needs => ($"No parking space for {Describe(needs.CarId)}: build more spaces", false),
            ArrivalHeldOffSale held => ($"{Describe(held.CarId)} is below your standard for new arrivals, so it's off sale (Cars, I)", null),
            NoSpaceToMoveTo { ForSale: true } stuck => ($"No free For sale space for {Describe(stuck.CarId)}. Nobody can buy it until you move it to one.", false),
            NoSpaceToMoveTo stuck => ($"No free Off sale space for {Describe(stuck.CarId)}, so it stays where it is. It's off sale all the same.", null),
            CarWholesaled sold => ($"Sold {sold.Description} to a dealer for {Ui.Money(sold.Price)} ({Ui.SignedMoney(sold.Profit)})", sold.Profit >= 0),
            StockMarkedDown cut => ($"Automatic markdowns on {cut.Count} used {(cut.Count == 1 ? "car" : "cars")}. Total price reduction {Ui.Money(cut.Reduction)}.", false),
            CarAged aged => ($"{Describe(aged.CarId)} has sat {aged.Days} days: drop the price or sell it to a dealer", false),
            CashNegative negative => ($"Cash is negative! Day {negative.Days} of {negative.DaysAllowed} before bankruptcy Game Over (check Bank loans or sell stock).", false),
            WentBankrupt => ("BANKRUPT — GAME OVER. Operations have shut down and creditors locked the doors.", false),
            BankLoanTaken taken => ($"Bank loan funded: {Ui.Money(taken.Principal)} at {taken.Apr:P1} APR ({Ui.Money(taken.PaymentAmount)}/mo).", true),
            BankLoanPaidOff paid => ($"Bank loan of {Ui.Money(paid.Principal)} paid in full! Business credit improved.", true),
            BankLoanPaymentMissed missed => ($"Missed bank loan payment of {Ui.Money(missed.PaymentAmount)} (missed {missed.MissedCount} of {DealershipTycoon.Sim.Systems.BankLoans.MissesBeforeDefault}).", false),
            BankLoanDefaulted def => ($"BANK LOAN DEFAULTED ({Ui.Money(def.RemainingBalance)}). Business credit dropped sharply.", false),
            MonthStarted month => ($"{new GameDate(month.PreviousYear, month.PreviousMonth, 1).FullMonthName} is over. Money (F) has the results", null),
            IndustryNoticePublished notice => ($"News: {notice.Headline} (C)", null),
            MarketNewsPublished news => ($"News: {news.Headline} (M)", null),
            MarketBookUpdated updated => ($"New price guide for {new GameDate(updated.Year, updated.Month, 1).FormatMonthYear()}: guide prices changed (M)", null),
            PartsShockStarted shock => ($"Parts shortage: {shock.Headline}. Repairs cost more for a while (M)", false),
            PartsShockEnded ended => ($"Parts shortage over: {ended.Headline}", true),
            PartsStockOrderPlaced order => ($"{(order.Automatic ? "Automatically stocked" : "Stocked")} {order.Units} part kit{(order.Units == 1 ? "" : "s")} for {Ui.Money(order.Cost)}.", true),
            CarWaitingForParts wait => ($"Waiting on a part for {Describe(wait.CarId)} ({wait.PartName}), arrives day {wait.ReadyDay + 1}", null),
            CarPartsArrived arrived => ($"Parts arrived for {Describe(arrived.CarId)}: back to the shop", true),
            CarSubletStarted sub => ($"{Describe(sub.CarId)} sent to the {sub.ShopType.Replace('_', ' ')} ({Ui.Money(sub.Cost)})", null),
            CarSubletReturned ret => ($"{Describe(ret.CarId)} is back from the specialist ({ret.PartsFixed} fixed){PriceRose(ret.OldPrice, ret.NewPrice)}", true),
            CarConsigned consigned => ($"{Describe(consigned.CarId)} goes to the auction: sells in {Math.Max(1, consigned.SaleDay - (_session?.Sim.Today ?? consigned.SaleDay - 1))}d"
                                       + (consigned.Reserve > 0 ? $", minimum {Ui.Money(consigned.Reserve)}" : ", no minimum"), null),
            CarSoldAtAuction sold => ($"Sold {sold.Description} at auction to {sold.Buyer} for {Ui.Money(sold.Hammer)} "
                                      + $"(auction fee {Ui.Money(sold.SellerFee)}, {Ui.SignedMoney(sold.Profit)})", sold.Profit >= 0),
            CarNoSaleAtAuction noSale => ($"No sale: {noSale.Description} topped out at {Ui.Money(noSale.TopBid)}, under your "
                                          + $"{Ui.Money(noSale.Reserve)} minimum. It's back on the lot ({Ui.Money(noSale.Fee)} fee)", false),
            CarReturnedByArbitration arb => ($"Returned {arb.Description} to the auction ({arb.DefectName}). "
                                             + $"Refunded {Ui.Money(arb.Refund)}, out {Ui.Money(arb.Lost)}", true),
            PrivateSellerArrived seller => ($"Walk-in seller: {seller.SellerName} wants to sell "
                                            + $"{(_session?.Sim.FindAnyCar(seller.CarId) is { } sc ? _session.Sim.Describe(sc) : "a car")} "
                                            + $"(asking {Ui.Money(seller.AskingPrice)})", true),
            PrivateOfferAppraised app => ($"Appraisal complete ({app.DefectsFound} problem{(app.DefectsFound == 1 ? "" : "s")}, "
                                            + $"{app.SymptomsFound} symptom{(app.SymptomsFound == 1 ? "" : "s")} found)", null),
            PrivateSellerBought bought => ($"Bought {bought.Description} from {bought.SellerName} for {Ui.Money(bought.Price)}", true),
            TowTruckUnavailable towDown => ($"Tow truck couldn't roll ({towDown.Reason}). Hired a tow company for {Ui.Money(DealershipTycoon.Sim.Systems.StoreLoans.RepossessionFee)}.", false),
            _ => null,
        };

        if (note is { } n)
        {
            ShowToast(n.Text, n.Good, ToastAction(simEvent));
        }
    }

    private (string Label, Action Run)? ToastAction(SimEvent simEvent) => simEvent switch
    {
        CarStolen stolen => ("Review theft", () => _desk.ShowTradingDay((int)(stolen.Tick / SimTime.TicksPerDay))),
        PrivateSellerArrived seller => (_session!.Sim.State.Rules.AutoBuyPrivateCars ? "Take over" : "Meet seller", () => _session!.RequestPrivateOffer(seller.OfferId)),
        PrivateSellerBought bought when bought.Plan != DealershipTycoon.Sim.Deals.TradeInPlan.Wholesale => OpenCar(bought.CarId),
        ReconApprovalNeeded approval => ("Review repairs", () =>
        {
            if (_session!.Sim.FindCar(approval.CarId)?.ActiveReconPlan is { AwaitingApproval: true }) _session.ShowRepairs(approval.CarId);
            else _session.Notify("Those repairs no longer need approval.");
        }),
        CarNeedsStall waiting => OpenCar(waiting.CarId),
        ReconFinished finished => OpenCar(finished.CarId),
        CarRepossessed repo => OpenCar(repo.CarId),
        CarAged aged => OpenCar(aged.CarId),
        StockMarkedDown => ("Review pricing", () => _session!.ShowPoliciesTab("Selling")),
        ArrivalHeldOffSale held => OpenCar(held.CarId),
        NoSpaceToMoveTo stuck => OpenCar(stuck.CarId),
        CarNoSaleAtAuction noSale => OpenCar(noSale.CarId),
        DefectFoundOnTestDrive defect => OpenCar(defect.CarId),
        CarCameBack or ComplaintFiled or LicenceSuspended => ("View comebacks", () =>
        {
            _session!.ShowWindow("finances");
            _finances.ShowComebacks();
        }),
        CashNegative => ("Credit & loans", () => _session!.ShowCredit()),
        WentBankrupt => ("Open Money", () => _session!.ShowWindow("finances")),
        LoanPaymentMissed missed => ("Open loan", () => _session!.ShowLoan(missed.LoanId)),
        LoanCarLost lost => ("Open loan", () => _session!.ShowLoan(lost.LoanId)),
        CarTowDispatched tow => ("Open loan", () => _session!.ShowLoan(tow.LoanId)),
        TowTruckUnavailable towDown => OpenCar(towDown.TruckCarId),
        CarSold { LoanId: > 0 } lent => ("Open loan", () => _session!.ShowLoan(lent.LoanId)),
        LoanPaidOff paid => ("Open loan", () => _session!.ShowLoan(paid.LoanId)),
        ReconQueued queued => ("Open Repairs", () => _session!.ShowRepairs(queued.CarId)),
        CarWaitingForParts wait => OpenCar(wait.CarId),
        CarPartsArrived arrived => OpenCar(arrived.CarId),
        CarSubletReturned ret => OpenCar(ret.CarId),
        CandidatesPosted => ("View candidates", () => _session!.ShowStaffCandidates()),
        AuctionListPosted => ("Open Auction", () => _session!.ShowWindow("auction")),
        StaffHadBadDay or StaffNeedUnmet or StaffLeft => ("Open Staff", () => _session!.ShowWindow("staff")),
        StaffSkillImproved up => ("Open Staff", () => _session!.ShowStaff(up.StaffId)),
        MonthStarted => ("Open Money", () => _session!.ShowWindow("finances")),
        BankLoanTaken or BankLoanPaidOff or BankLoanPaymentMissed or BankLoanDefaulted => ("Open Bank loans", () =>
        {
            _session!.ShowWindow("finances");
            _finances.ShowCredit();
        }),
        PartsShockStarted when IntroCards.MarketOpen(_session!.Sim) => ("Open parts stock", () => _session!.ShowMarketTab(parts: true)),
        MarketBookUpdated when IntroCards.MarketOpen(_session!.Sim) => ("Open Market", () => _session!.ShowMarketTab(parts: false)),
        IndustryNoticePublished => ("Open Wiki", () => _session!.ShowWindow("catalog")),
        _ => null,
    };

    private (string Label, Action Run) OpenCar(int carId) => ("Open car", () => CarActions.OpenInCars(_session!, carId));

    /// <summary>One line for a bulk action: what happened, then the cars it skipped grouped by reason.</summary>
    private string BulkSummary(BulkActionFinished done)
    {
        string cars = $"{done.Done} car{(done.Done == 1 ? string.Empty : "s")}";
        string text = done.Done == 0 ? "Nothing changed." : done.Action switch
        {
            DealershipTycoon.Sim.Commands.BulkAction.Recon => $"Queued {cars} for inspection and repairs. Off sale until done.",
            DealershipTycoon.Sim.Commands.BulkAction.FullInspection => $"Queued {cars} for a full inspection. Off sale until done.",
            DealershipTycoon.Sim.Commands.BulkAction.ApproveRepairs => $"Approved repairs on {cars}.",
            DealershipTycoon.Sim.Commands.BulkAction.PriceAtGuide => $"Repriced {cars}.",
            DealershipTycoon.Sim.Commands.BulkAction.Wholesale => $"Sold {cars} to dealers for {Ui.Money(_bulkPrice)} ({Ui.SignedMoney(_bulkProfit)}).",
            DealershipTycoon.Sim.Commands.BulkAction.AutoWholesale => $"Automatic dealer sales · {cars} for {Ui.Money(_bulkPrice)}. Gross {Ui.SignedMoney(_bulkProfit)}.",
            DealershipTycoon.Sim.Commands.BulkAction.Auction => $"Sent {cars} to the next auction.",
            DealershipTycoon.Sim.Commands.BulkAction.Bid => _bulkWon == 0
                ? $"Left max bids on {cars}: other dealers outbid you on all of them."
                : $"Left max bids on {cars}: you won {_bulkWon} for {Ui.Money(_bulkPrice)} including fees"
                  + (done.Done > _bulkWon ? $", other dealers outbid you on {done.Done - _bulkWon}." : "."),
            DealershipTycoon.Sim.Commands.BulkAction.Inspect => $"Inspected {cars}: "
                + (_bulkFlagged == 0 ? "nothing new turned up." : $"{_bulkFlagged} turned up problems nobody announced. Check them before you bid."),
            DealershipTycoon.Sim.Commands.BulkAction.JumpStart => $"Jump-started {cars}.",
            DealershipTycoon.Sim.Commands.BulkAction.TakeBack => $"Took {cars} back from the auction.",
            DealershipTycoon.Sim.Commands.BulkAction.FactoryOrder => $"Ordered {done.Done} new car{(done.Done == 1 ? string.Empty : "s")} from the factory.",
            DealershipTycoon.Sim.Commands.BulkAction.Warranty => $"Put {cars} on the 30-day warranty.",
            DealershipTycoon.Sim.Commands.BulkAction.AsIs => $"Set {cars} to As Is.",
            DealershipTycoon.Sim.Commands.BulkAction.Move => $"Assigned new parking spaces to {cars}.",
            DealershipTycoon.Sim.Commands.BulkAction.LeaveRepairLine => $"Took {cars} out of the repair line.",
            DealershipTycoon.Sim.Commands.BulkAction.SkipRepairs => $"Skipped repairs on {cars}.",
            DealershipTycoon.Sim.Commands.BulkAction.TakeOffSale => $"Took {cars} off sale."
                + (_bulkNoSpace > 0 ? $" {_bulkNoSpace} had no free Off sale space and stayed put." : string.Empty),
            DealershipTycoon.Sim.Commands.BulkAction.PutOnSale => $"Put {cars} on sale."
                + (_bulkNoSpace > 0 ? $" {_bulkNoSpace} had no free For sale space: nobody can buy those until you move them." : string.Empty),
            _ => $"Done for {cars}.",
        };
        if (_bulkHeld > 0)
        {
            text += $" {_bulkHeld} below your standard for new arrivals, so held off sale.";
        }

        if (done.Done > 0 && done.Action is DealershipTycoon.Sim.Commands.BulkAction.Recon or DealershipTycoon.Sim.Commands.BulkAction.FullInspection
            && _session?.Runner.Speed == GameSpeed.Paused)
        {
            text += " Time is paused: press Play to start work.";
        }

        if (done.Skipped.Count > 0)
        {
            // "Skipped 11" already counts them, so a reason only carries its own count when there are several.
            var reasons = done.Skipped.GroupBy(s => s.Reason).ToList();
            text += $" Skipped {done.Skipped.Count}: " + string.Join(" ", reasons
                .Select(g => reasons.Count == 1 || g.Count() == 1 ? g.Key : $"{g.Key.TrimEnd('.')} ({g.Count()} cars)."));
        }

        return text;
    }

    private string ShopFinishedText(ReconFinished report)
    {
        string work = report.DefectsFixed == 0 ? "No repairs made" : $"{report.DefectsFixed} repair{(report.DefectsFixed == 1 ? "" : "s")} completed";
        if (report.Cleaned) work += ". Car cleaned";
        if (report.DefectsFound > 0) work += $". {report.DefectsFound} problem{(report.DefectsFound == 1 ? "" : "s")} noted";
        return $"{Describe(report.CarId)} is back from the shop. {work}{PriceRose(report.OldPrice, report.NewPrice)}.";
    }

    private static string PriceRose(long old, long now) =>
        now > old ? $". Price up from {Ui.Money(old)} to {Ui.Money(now)}" : string.Empty;

    private string Describe(int carId) =>
        _session?.Sim.FindCar(carId) is { } car ? _session.Sim.Describe(car) : "A car";

    private void ShowToast(string message, bool? good, (string Label, Action Run)? action = null)
    {
        while (_toasts.GetChildCount() >= MaxToasts)
        {
            var oldest = _toasts.GetChild(_toasts.GetChildCount() - 1);
            _toasts.RemoveChild(oldest);
            oldest.QueueFree();
        }

        var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var style = UiTheme.Box(UiTheme.PanelColor, 10, 6);
        style.BorderColor = good switch { true => UiTheme.Positive, false => UiTheme.Negative, _ => UiTheme.Muted };
        style.BorderWidthLeft = 3;
        panel.AddThemeStyleboxOverride("panel", style);
        var label = new Label
        {
            Text = message,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(300, 0),
        };
        label.AddThemeFontSizeOverride("font_size", 14);
        if (action is { } link)
        {
            var button = UiTheme.Ghost(Ui.Button(link.Label, link.Run));
            button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            panel.AddChild(Ui.Column(3, label, button));
        }
        else panel.AddChild(label);
        _toasts.AddChild(panel);
        _toasts.MoveChild(panel, 0); // newest on top

        var tween = panel.CreateTween();
        tween.TweenInterval(ToastSeconds);
        tween.TweenProperty(panel, "modulate:a", 0.0, 0.6);
        tween.TweenCallback(Callable.From(panel.QueueFree));
    }

    private void BuildBankruptOverlay()
    {
        var backdrop = new ColorRect
        {
            Visible = false,
            Color = new Color(0.05f, 0.04f, 0.05f, 0.78f),
            MouseFilter = MouseFilterEnum.Stop,
        };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var card = new PanelContainer();
        var style = UiTheme.Box(UiTheme.PanelColor, 26, 22);
        style.BorderColor = UiTheme.Negative;
        style.SetBorderWidthAll(2);
        card.AddThemeStyleboxOverride("panel", style);
        card.SetAnchorsAndOffsetsPreset(LayoutPreset.Center);
        card.GrowHorizontal = GrowDirection.Both;
        card.GrowVertical = GrowDirection.Both;

        var title = Ui.Label("BANKRUPT — GAME OVER", UiTheme.Negative, 26);
        var desc = Ui.Text("Your dealership stayed insolvent past the bank's grace period. Creditors shut the lot down, payroll and sales have halted.", 460, null, 15);
        _bankruptStats = Ui.Text("", 460, UiTheme.Muted, 14);

        var loadBtn = UiTheme.Primary(Ui.Button("Load a save", () => _session?.RequestAction(GameAction.LoadMenu)));
        var quickBtn = Ui.Button("Quickload (F9)", () => _session?.RequestAction(GameAction.QuickLoad));
        var menuBtn = Ui.Button("Main menu", () => _session?.RequestAction(GameAction.MainMenu));
        var sandboxBtn = UiTheme.Ghost(Ui.Button("Continue in Sandbox", () => _session?.Issue(new DealershipTycoon.Sim.Commands.SetSandboxCommand(true))));
        card.AddChild(Ui.Column(12, title, desc, _bankruptStats, new HSeparator(), Ui.Row(8, loadBtn, quickBtn, menuBtn, sandboxBtn)));
        backdrop.AddChild(card);
        AddChild(backdrop);
        _bankruptModal = backdrop;
    }

    private static int CountUrgentDeskItems(DealershipTycoon.Sim.Simulation sim)
    {
        int count = sim.OpenDeals.Count(d => d.PlayerControlled);
        if (sim.State.Rules.Bankrupt || sim.Ledger.Cash < 0) count++;
        if (sim.State.LicenceSuspendedUntilDay > sim.Today) count++;
        if (sim.State.BankLoans.Any(l => l.Status == BankLoanStatus.Active && l.PaymentsMissed > 0)) count++;
        count += sim.Loans.Count(l => l.Status == LoanStatus.Towing || (l.Status == LoanStatus.Open && l.PaymentsMissed > 0));
        foreach (var car in sim.Cars.Values)
        {
            if (car.IsServiceVehicle)
            {
                if (!sim.CanDispatchTowTruck(out _) && car.Status is CarStatus.OnStall or CarStatus.AwaitingStall) count++;
                continue;
            }
            if (car.ActiveReconPlan is { AwaitingApproval: true }) count++;
            if (sim.ArbitrableDefect(car) is not null) count++;
            if (sim.IsForSale(car) && car.BatteryFlat) count++;
        }
        return count;
    }
}
