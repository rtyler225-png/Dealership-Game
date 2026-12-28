using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// This week's auction, as a list + details screen. The list on the left is every car up for sale; the right side
/// is the picked car: what it is, what dealers usually pay, its known problems, a suggested next step, and the
/// buttons (Bid live, Inspect). Leaving a max bid and the auction's rules sit in sections that start closed.
/// Bidding live swaps the right side for the block: the price, who's winning, the other dealers' moods, the
/// auctioneer's calls, and the Bid / Jump / Drop out buttons. Keys while a car is on the block: Space or Enter bids,
/// J jumps, X drops out (the buttons' tooltips say so). The game is paused while a car is on the block.
/// Shift- or Ctrl-clicking several cars opens a panel that leaves a max bid on each of them at once.
/// </summary>
public partial class AuctionWindow : HudWindow
{
    private const double BeatSeconds = 0.25;
    private const float Width = 380;
    private const int DefaultTableWidth = 600;
    private static readonly ColumnChooser.Def[] Columns =
    [
        new("Car", 200, Wrap: true),
        new("Problems", 80, Tip: "Problems you already know about."),
        new("Dealers pay", 100, Tip: "About what a dealer pays for it, so a guide to what bidding is worth."),
        new("Status", 100),
        new("Bid cap", 96, Tip: "Batch maximum before earlier wins use budget. Hover for the projected gross or the reason a lot is skipped.", ByValue: true),
        new("Est. gross", 102, false, "Retail guide less the batch maximum and buyer fee. Excludes future costs.", true),
        new("Miles", 76, false, "Miles on the odometer.", true),
        new("Year", 50, false, "Model year.", true),
        new("Grade", 78, false, "Public auction grade out of five.", true),
        new("Buyers", 90, false, "The kind of shopper it suits."),
        new("Body", 90, false, "Body style."),
    ];
    private ColumnChooser _columns = null!;
    protected override float ExtraOpeningWidth => Math.Max(0, _columns.PreferredWidth - DefaultTableWidth);

    // Bulk bidding: the picked lots (Shift/Ctrl-click) and the panel that leaves a max bid on each.
    private MultiPick _pick = null!;
    private PanelContainer _bulk = null!;
    private Label _bulkTitle = null!, _bulkTotal = null!;
    private SpinBox _bulkPct = null!, _batchBudget = null!, _maxWins = null!, _minGross = null!;
    private SpinBox _keepCash = null!, _keepLoan = null!;
    private Button _bulkBid = null!, _bulkInspect = null!;
    private Button _reviewPicks = null!;
    private int[] _beforeReview = [];
    private bool _devPick;

    private GameSession _session = null!;
    private AuctionHouseKind _activeHouse = AuctionHouseKind.Local;
    private readonly Dictionary<AuctionHouseKind, Button> _houseTabs = [];
    private Label _houseBanner = null!;
    private Control _split = null!;
    private PanelContainer _lockedPanel = null!;
    private Label _lockedTitle = null!;
    private Label _lockedBody = null!;
    private Label _lockedProgress = null!;
    private Tree _tree = null!;
    private ScrollContainer _detailScroll = null!;
    private Label _info = null!;
    private Label _consigned = null!;
    private Label _rules = null!;

    // The picked car (no sale running).
    private VBoxContainer _details = null!;
    private Label _lotTitle = null!;
    private Label _lotSub = null!;
    private CarSideView _picture = null!;
    private Dictionary<string, Label> _lotFacts = null!;
    private Label _lotHistory = null!;
    private Label _problems = null!;
    private PanelContainer _callout = null!;
    private StyleBoxFlat _calloutStyle = null!;
    private Label _advice = null!;
    private Control _actions = null!;
    private Button _inspectButton = null!;
    private Button _liveButton = null!;
    private Button _lotWiki = null!;
    private Button _openCar = null!, _openWonCar = null!;
    private VBoxContainer _absenteeSection = null!;
    private SpinBox _absentee = null!;
    private Button _absenteeButton = null!;
    private Label _absenteeQuote = null!;
    private Label _empty = null!;

    // The block (a sale running or just finished).
    private VBoxContainer _block = null!;
    private Label _blockTitle = null!;
    private Label _price = null!;
    private Label _leader = null!;
    private Label _calls = null!;
    private VBoxContainer _rivals = null!;
    private Label _log = null!;
    private Button _bidButton = null!;
    private Button _jumpButton = null!;
    private Button _dropButton = null!;
    private Button _doneButton = null!;
    private Label _limit = null!;

    private int _selectedLotId;
    private string _signature = string.Empty;
    private LineEdit _search = null!;
    private Button _pickMatches = null!, _pickPending = null!, _buyingSettings = null!;
    private readonly HashSet<int> _shown = [];
    private int? _shownWeek;
    private bool _suppressSelect;
    private double _beatClock;
    private GameSpeed? _speedBeforeAuction;

    /// <summary>Developer flag <c>--live-auction</c>: put the first lot on the block when the window opens.</summary>
    private bool _autoStart;

    private readonly List<(Label Name, Label Mood)> _rivalRows = [];
    private AuctionRun? _rivalRowsFor;

    /// <summary>The lot whose finished sale the player already dismissed.</summary>
    private int _shownResultFor;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Auction", new Vector2(1040, 0));
        Closed += OnClosed;

        var tabButtons = new List<Control>();
        foreach (var kind in AuctionHouses.All)
        {
            var profile = AuctionHouses.Profile(kind);
            var tab = UiTheme.Tab(Ui.Button(profile.ShortName, () => ShowHouse(kind), profile.Tagline));
            tab.SetPressedNoSignal(kind == _activeHouse);
            _houseTabs[kind] = tab;
            tabButtons.Add(tab);
        }
        Body.AddChild(Ui.WrappingRow(6, tabButtons.ToArray()));

        _houseBanner = Ui.Label(string.Empty, UiTheme.Accent, 13);
        _houseBanner.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Body.AddChild(_houseBanner);

        _info = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(_info);
        _consigned = Ui.Label(string.Empty, UiTheme.Accent, 14);
        _consigned.MouseFilter = MouseFilterEnum.Pass;
        Body.AddChild(_consigned);

        _lockedTitle = Ui.Label(string.Empty, UiTheme.Accent, 18);
        _lockedBody = Ui.Text(string.Empty, 680, null, 14);
        _lockedProgress = Ui.Text(string.Empty, 680, UiTheme.Muted, 14);
        _lockedPanel = Ui.Callout(Ui.Column(8,
            _lockedTitle,
            _lockedBody,
            Ui.Label("To unlock this auction house:", UiTheme.Muted, 13),
            _lockedProgress,
            Ui.Row(8, Ui.Button("Back to Local auction", () => ShowHouse(AuctionHouseKind.Local)))), UiTheme.Accent);
        _lockedPanel.Visible = false;
        Body.AddChild(_lockedPanel);

        _tree = Ui.List(["Car"], [200], new Vector2(DefaultTableWidth, 300));
        _columns = ColumnChooser.Attach(_tree, "auction", Columns, () => { _signature = string.Empty; Refresh(); });
        _pick = new MultiPick(_tree, id => FindLot(id) is { Status: LotStatus.Open });
        Ui.OnRowContextClick(_tree, OpenLotMenu);
        _pick.Changed += () =>
        {
            _beforeReview = [];
            RefreshBulk(_session.Sim, _session.Sim.LiveAuction is { Finished: false });
        };
        _tree.ItemSelected += () =>
        {
            if (!_suppressSelect && _tree.GetSelected() is { } item)
            {
                SelectLot((int)item.GetMetadata(0).AsInt64());
            }
        };
        Ui.OnRowDoubleClick(_tree, id =>
        {
            if (FindLot(id.AsInt32()) is not { } lot) return;
            if (lot.Status == LotStatus.Won) OpenBoughtCar(lot.Id);
            else SelectLot(lot.Id);
        });
        _tree.GuiInput += input =>
        {
            if (input is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false, PhysicalKeycode: Key.Enter or Key.KpEnter }) return;
            _tree.AcceptEvent();
            if (_session.Sim.LiveAuction is { Finished: false }) Bid(1);
            else if (IsFrontmost()) StartLive();
        };

        var rules = Ui.Section("How the auction works", false, out var rulesBody, "Fees, inspections, returns, and when new cars arrive");
        _rules = Ui.Text(string.Empty, 510, UiTheme.Muted, 13);
        rulesBody.AddChild(_rules);
        var picks = Ui.Row(6,
            Ui.Label("Shift- or Ctrl-click to bid on several. Pick:", UiTheme.Muted, 13),
            SmallGhost("All", () => PickWhere(_ => true), "Pick every car shown that is still for sale"),
            SmallGhost("No known problems", () => PickWhere(c => !c.KnownDefects.Any() && c.ObservedSymptoms.Count == 0),
                "Pick the cars with no announced or noticed problems"),
            SmallGhost("None", () => PickWhere(_ => false), "Clear the picked cars"));
        _search = new LineEdit
        {
            PlaceholderText = "Find a car",
            ClearButtonEnabled = true,
            TooltipText = "Search by year, maker, model, trim, body style or buyers such as family or 4x4 (Ctrl+F).",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _search.TextChanged += _ =>
        {
            _signature = string.Empty;
            Refresh();
        };
        _search.TextSubmitted += _ => _search.ReleaseFocus();
        _pickMatches = SmallGhost("Pick matches", () => PickCriteria(false),
            "Select visible open lots that meet your buying criteria. Bid and spending limits apply separately.");
        _pickPending = SmallGhost("Pick for inspection", () => PickCriteria(true),
            "Select visible candidates needing an inspection. Review the cost before you inspect them.");
        _buyingSettings = SmallGhost("Buying criteria", () => session.FollowLink("auction", "policies", () => session.ShowPoliciesTab("Buying")),
            "Set age, mileage, grade and inspection requirements for batch bidding.");
        var left = Ui.Column(6, Ui.Row(6, _search, _pickMatches, _pickPending, _buyingSettings), picks, _tree, BuildBulk(), rules);

        BuildDetails();
        BuildBlock();
        _empty = Ui.Text("Pick a car from the list.", Width, UiTheme.Muted);
        var right = Ui.Column(0, _empty, _details, _block);
        _split = Ui.ListAndDetails(left, right, Width + 22, 540, out _detailScroll);
        Body.AddChild(_split);
        _autoStart = OS.GetCmdlineUserArgs().Contains("--live-auction");
        _devPick = OS.GetCmdlineUserArgs().Contains("--pick-cars");
        session.AuctionSearchRequested += words =>
        {
            _search.Text = words;
            _signature = string.Empty;
        };
        session.SimulationReplaced += () =>
        {
            _activeHouse = AuctionHouseKind.Local;
            _signature = string.Empty;
            _shownWeek = null;
            _beforeReview = [];
            _search.Text = string.Empty;
            _selectedLotId = _shownResultFor = 0;
            _speedBeforeAuction = null;
            _batchBudget.SetValueNoSignal(0);
            _maxWins.SetValueNoSignal(0);
            _minGross.SetValueNoSignal(0);
            _keepCash.SetValueNoSignal(0);
            _keepLoan.SetValueNoSignal(0);
            _bulkPct.SetValueNoSignal(PlaceBidsCommand.DefaultPctOfDealerPrice * 100);
            _pick.Set([]);
        };
    }

    public void ShowHouse(AuctionHouseKind house)
    {
        if (_session.Sim.LiveAuction is { Finished: false } && house != _activeHouse)
        {
            return;
        }

        _activeHouse = house;
        _beforeReview = [];
        _pick.Set([]);
        _signature = string.Empty;
        if (FindLot(_selectedLotId)?.House != house)
        {
            _selectedLotId = _session.Sim.State.Auction.Lots
                .FirstOrDefault(l => l.House == house && l.Status == LotStatus.Open)?.Id
                ?? _session.Sim.State.Auction.Lots.FirstOrDefault(l => l.House == house)?.Id
                ?? 0;
            if (FindLot(_selectedLotId) is { } lot && _session.Sim.FindAnyCar(lot.CarId) is { } car)
            {
                _absentee.SetValueNoSignal(SuggestedMaxBid(_session.Sim, car));
            }
        }

        Refresh();
    }

    private static long SuggestedMaxBid(Simulation sim, Car car) =>
        PlaceBidsCommand.MaxBidFor(sim.Guide.AuctionWholesale(car), PlaceBidsCommand.DefaultPctOfDealerPrice);

    public override Action CaptureReturn(int? sourceRow)
    {
        int lotId = sourceRow ?? _selectedLotId;
        var house = _activeHouse;
        int dismissed = _shownResultFor;
        var sim = _session.Sim;
        int week = sim.State.Auction.ListDay;
        int[] picked = PickedOpen().Select(lot => lot.Id).ToArray();
        var beforeReview = _beforeReview;
        var settings = Batch([]);
        double? bid = lotId == _selectedLotId ? _absentee.Value : null;
        float listScroll = _tree.GetScroll().Y;
        string search = _search.Text;
        int detailScroll = _detailScroll.ScrollVertical;
        return () =>
        {
            if (sim.State.Auction.ListDay != week || FindLot(lotId) is null) return;
            _activeHouse = house;
            _selectedLotId = lotId;
            _shownResultFor = dismissed;
            _bulkPct.SetValueNoSignal(settings.PctOfDealerPrice * 100);
            _batchBudget.SetValueNoSignal(settings.Budget);
            _maxWins.SetValueNoSignal(settings.MaxCars);
            _minGross.SetValueNoSignal(settings.MinimumGross);
            _keepCash.SetValueNoSignal(settings.CashReserve);
            _keepLoan.SetValueNoSignal(settings.LoanReserve);
            if (bid is { } amount) _absentee.SetValueNoSignal(amount);
            else if (FindLot(lotId) is { } lot && sim.FindAnyCar(lot.CarId) is { } car)
                _absentee.SetValueNoSignal(SuggestedMaxBid(sim, car));
            _search.Text = search;
            _signature = string.Empty;
            _pick.Set(picked);
            _beforeReview = beforeReview;
            Refresh();
            Ui.RestoreListScroll(_tree, listScroll);
            Ui.RestoreDetailScroll(_detailScroll, detailScroll);
        };
    }

    private static Button SmallGhost(string text, Action onPressed, string tooltip)
    {
        var button = UiTheme.Ghost(Ui.Button(text, onPressed, tooltip));
        button.AddThemeFontSizeOverride("font_size", 13);
        return button;
    }

    private void InspectSelection()
    {
        var lots = PickedOpen();
        if (lots.Count == 0 && _shown.Contains(_selectedLotId) && FindLot(_selectedLotId) is { Status: LotStatus.Open } lot)
            lots.Add(lot);
        Inspect(lots);
    }

    private void Inspect(List<AuctionLot> lots)
    {
        var sim = _session.Sim;
        var ids = lots.Where(l => !l.Inspected && AuctionHouses.Profile(l.House).AllowsInspection)
            .Select(l => l.Id).ToArray();
        if (ids.Length == 0 || sim.LiveAuction is { Finished: false }) return;
        long cost = ids.Length * sim.InspectionCostFor(lots[0].House);
        void Run()
        {
            if (_session.Sim != sim) return;
            _session.Issue(lots.Count == 1 ? new InspectLotCommand(ids[0]) : new InspectLotsCommand(ids));
            sim.ProcessCommands();
            Refresh();
        }
        if (cost < 1_000) { Run(); return; }
        string expiry = sim.DaysUntilNextAuction() <= 1 ? " This auction list resets tonight at midnight." : "";
        _session.RequestConfirm($"Inspect {ids.Length} cars for {Ui.Money(cost)} cash?{expiry}", Run);
    }

    /// <summary>The panel under the list that leaves max bids on eligible picked cars.</summary>
    private Control BuildBulk()
    {
        _bulkInspect = Ui.Button(string.Empty, InspectSelection);
        _bulkTitle = Ui.Label(string.Empty, UiTheme.Accent, 14);
        _bulkTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _reviewPicks = Ui.ActionsButton(ReviewPicks);
        _reviewPicks.Text = "Review picks ▾";
        _reviewPicks.TooltipText = "Narrow your picks by eligibility or skip reason. No bids or inspections are placed.";
        _bulkPct = new NumberBox { MinValue = 1, MaxValue = 10_000, Value = PlaceBidsCommand.DefaultPctOfDealerPrice * 100, Suffix = "%", SelectAllOnFocus = true, CustomMinimumSize = new Vector2(96, 0) };
        _batchBudget = Ui.MoneyBox(0, 1_000_000_000, 0, allowGreater: false);
        _maxWins = new NumberBox { MinValue = 0, MaxValue = 9999, SelectAllOnFocus = true, CustomMinimumSize = new Vector2(84, 0) };
        _minGross = Ui.MoneyBox(0, 1_000_000_000, 0, allowGreater: false);
        _keepCash = Ui.MoneyBox(0, 1_000_000_000, 0, allowGreater: false);
        _keepLoan = Ui.MoneyBox(0, 1_000_000_000, 0, allowGreater: false);
        _keepCash.Name = "AuctionCashReserve";
        _keepLoan.Name = "AuctionLoanReserve";
        _keepCash.TooltipText = "Keep this much cash after buyer fees. Inspections and manual bids are separate.";
        _keepLoan.TooltipText = "Leave this much unused on your car loan after purchases. Manual bids are separate.";
        _batchBudget.TooltipText = "Total for this batch, including buyer fees. Zero means unlimited. Inspections are separate.";
        _maxWins.TooltipText = "Stop after this many purchases. Losing bids do not count. Zero means unlimited.";
        _minGross.TooltipText = "Retail guide minus the winning bid and buyer fee. Excludes future repairs, interest and selling costs. Zero disables this limit.";
        var limits = new[] { _bulkPct, _batchBudget, _maxWins, _minGross, _keepCash, _keepLoan };
        foreach (var field in limits)
        {
            field.UpdateOnTextChanged = true;
            field.ValueChanged += _ => { _signature = string.Empty; Refresh(); };
        }
        _bulkTotal = Ui.Text(string.Empty, 500, UiTheme.Muted, 13);
        _bulkBid = UiTheme.Primary(Ui.Button(string.Empty, () =>
        {
            foreach (var field in limits)
                if (field.GetLineEdit().HasFocus()) field.Apply();
            var ids = PickedOpen().Select(l => l.Id).ToList();
            _session.Issue(Batch(ids));
            _session.Sim.ProcessCommands();
            _pick.Set([]);
            Refresh();
        }));
        var column = Ui.Column(6,
            Ui.Row(8, _bulkTitle, _reviewPicks, SmallGhost("Clear", () => PickWhere(_ => false), "Clear the picked cars")),
            Ui.WrappingRow(6, Ui.Label("Bid up to"), _bulkPct, Ui.Label("of dealer price"), Ui.Label("Max wins"), _maxWins),
            Ui.WrappingRow(6, Ui.Label("Budget with fees"), _batchBudget, Ui.Label("Min. gross per car"), _minGross),
            Ui.WrappingRow(6, Ui.Label("Keep cash"), _keepCash, Ui.Label("Keep loan room"), _keepLoan),
            _bulkTotal,
            Ui.Row(6, _bulkBid, _bulkInspect));
        _bulk = Ui.Callout(column, UiTheme.Accent);
        _bulk.Visible = false;
        return _bulk;
    }

    private void ReviewPicks(Vector2 position)
    {
        var sim = _session.Sim;
        var lots = PickedOpen();
        var batch = Batch([]);
        var groups = lots.GroupBy(lot => sim.FindAnyCar(lot.CarId) is { } car
            ? batch.Quote(sim, lot, car).Block : "Car no longer available.").ToList();
        var options = new List<ContextOption>();
        var original = _beforeReview.Length > 0 ? _beforeReview : lots.Select(l => l.Id).ToArray();
        int week = sim.State.Auction.ListDay;
        void Choose(int[] ids, bool restore)
        {
            if (sim != _session.Sim || week != sim.State.Auction.ListDay) return;
            var available = ids.Where(id => _shown.Contains(id) && FindLot(id) is { Status: LotStatus.Open }).ToArray();
            if (available.Length == 0) return;
            _pick.Set(available);
            _beforeReview = restore ? [] : original;
            int first = PickedOpen().First().Id;
            _signature = string.Empty;
            SelectLot(first);
            Ui.RevealListRow(_tree, first);
        }
        if (_beforeReview.Length > 0)
            options.Add(new("Restore original picks", () => Choose(original, true)));
        foreach (var group in groups.OrderBy(g => g.Key is not null).ThenByDescending(g => g.Count()))
        {
            var ids = group.Select(l => l.Id).ToArray();
            string label = group.Key is null ? $"Keep eligible ({ids.Length})" : $"Pick {ids.Length} · {group.Key}";
            options.Add(new(label, () => Choose(ids, false)));
        }
        if (options.Count > 0) _session.ShowContextMenu(position, options);
    }

    /// <summary>Picks exactly the cars still for sale that match.</summary>
    private void PickWhere(Func<Car, bool> match)
    {
        var sim = _session.Sim;
        _pick.Set(sim.State.Auction.Lots
            .Where(l => l.House == _activeHouse && l.Status == LotStatus.Open && _shown.Contains(l.Id) && sim.FindAnyCar(l.CarId) is { } car && match(car))
            .Select(l => l.Id));
    }

    private IEnumerable<int> CriteriaLots(bool pending)
    {
        var sim = _session.Sim;
        var rule = sim.State.Rules.AuctionBuying;
        foreach (var lot in sim.State.Auction.Lots)
        {
            if (lot.House != _activeHouse || lot.Status != LotStatus.Open || !_shown.Contains(lot.Id) || sim.FindAnyCar(lot.CarId) is not { } car) continue;
            if (pending != (rule.RequireInspection && !lot.Inspected)) continue;
            if (rule.Block(lot, car, sim.Clock.CurrentDate.Year, beforeInspection: true) is null) yield return lot.Id;
        }
    }

    private void PickCriteria(bool pending)
    {
        var ids = CriteriaLots(pending).ToArray();
        _pick.Set(ids);
        if (ids.Length == 0) return;
        int first = PickedOpen().First().Id;
        SelectLot(first);
        Ui.RevealListRow(_tree, first);
    }

    /// <summary>Why the store can't bid on anything right now, or null.</summary>
    private static string? CantBid(DealershipTycoon.Sim.Simulation sim) =>
        sim.State.Rules.Bankrupt ? "The bank has stopped lending you money for cars."
        : sim.ParkingRoom == 0 ? DealershipTycoon.Sim.Simulation.NoParkingRoom
        : null;

    private List<AuctionLot> PickedOpen() => _pick.InListOrder(_session.Sim.State.Auction.Lots
        .Where(l => l.House == _activeHouse && l.Status == LotStatus.Open && _pick.Picked.Contains(l.Id)), l => l.Id);

    private PlaceBidsCommand Batch(IReadOnlyList<int> ids) =>
        new(ids, _bulkPct.Value / 100.0, (long)_batchBudget.Value, (int)_maxWins.Value, (long)_minGross.Value,
            (long)_keepCash.Value, (long)_keepLoan.Value);

    private void RefreshBulk(DealershipTycoon.Sim.Simulation sim, bool liveRunning)
    {
        var lots = PickedOpen();
        _pick.Picked.IntersectWith(lots.Select(l => l.Id));
        if (lots.Count == 0) _beforeReview = [];
        if (_inspectButton is not null && FindLot(_selectedLotId) is { } focus)
            RefreshInspectionButton(lots, focus);
        _bulk.Visible = lots.Count >= 2 || lots.Count == 1 && (sim.State.Rules.AuctionBuying.Enabled || _beforeReview.Length > 0);
        if (!_bulk.Visible)
        {
            return;
        }

        var batch = Batch(lots.Select(l => l.Id).ToArray());
        var (eligible, potential, ceiling) = batch.Preview(sim);
        var (cash, loan) = batch.Spendable(sim);
        _keepCash.Editable = _keepLoan.Editable = !sim.State.Rules.Sandbox;
        _bulkTitle.Text = $"{lots.Count} picked · {eligible} eligible · {lots.Count - eligible} skipped";
        _reviewPicks.Disabled = liveRunning;
        _bulkTotal.Text = $"Up to {potential} {(potential == 1 ? "win" : "wins")} and {Ui.Money(ceiling)} including fees. Bids follow table order. "
            + (sim.State.Rules.Sandbox ? "Sandbox ignores cash and loan reserves."
                : $"After reserves · {Ui.Money(loan)} loan and {Ui.Money(cash)} cash for fees. Inspections are separate.");
        var uninspected = lots.Count(l => !l.Inspected && AuctionHouses.Profile(l.House).AllowsInspection);
        long inspectCost = sim.InspectionCostFor(_activeHouse);
        _bulkInspect.Visible = uninspected > 0 && inspectCost > 0;
        _bulkInspect.Text = $"Inspect {uninspected}: {Ui.Money(inspectCost * uninspected)}";
        Ui.Allow(_bulkInspect, liveRunning ? "Finish the car on the block first."
            : !sim.CanAfford(inspectCost * uninspected) ? "Not enough cash for all picked inspections." : null,
            $"A mechanic looks each one over before the sale ({Ui.Money(inspectCost)} a car) and finds most problems the auction didn't announce. "
            + "The other dealers don't see your reports.");
        _bulkBid.Text = "Bid on eligible cars";
        Ui.Allow(_bulkBid,
            liveRunning ? "Finish the car on the block first." : CantBid(sim) ??
                (eligible == 0 ? "No bids meet the limits. Hover over a bid cap for details."
                : potential == 0 ? "The opening bids exceed your available loan or cash for fees." : null),
            "Bid in table order until you reach your limits. Only wins use the budget. Skipped lots stay open.");
    }

    private void BuildDetails()
    {
        _lotTitle = Ui.Text(string.Empty, 120, UiTheme.Accent, 18);
        _lotTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _lotWiki = Ui.Button("Wiki", () =>
        {
            if (FindLot(_selectedLotId) is { } lot)
                _session.FollowLink("auction", "catalog", () => _session.ShowWikiPage("car:" + lot.CarId), lot.Id);
        }, "View this car's history & specs in the World Wiki");
        _lotSub = Ui.Text(string.Empty, Width, UiTheme.Muted, 14);
        _picture = new CarSideView { CustomMinimumSize = new Vector2(0, 84) };
        Ui.OnDoubleClick(_picture, _ => { if (FindLot(_selectedLotId) is { } lot) _session.LocateCar(lot.CarId); });
        var facts = Ui.Facts(out _lotFacts, "VIN", "Suits", "Prior owners", "Dealers usually pay", "Guide price", "Est. spread", "Bidding opens at");
        foreach (var value in _lotFacts.Values)
        {
            value.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            value.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }
        _lotHistory = Ui.Text(string.Empty, Width, UiTheme.Muted, 12);
        _problems = Ui.Text(string.Empty, Width, null, 13);

        _advice = Ui.Text(string.Empty, Width - 30, null, 14);
        _callout = Ui.Callout(_advice, UiTheme.Accent);
        _calloutStyle = (StyleBoxFlat)_callout.GetThemeStylebox("panel");

        _liveButton = UiTheme.Primary(Ui.Button("Bid live", StartLive));
        _openCar = Ui.Button("Open bought car", () => OpenBoughtCar(_selectedLotId));
        _inspectButton = Ui.Button("Inspect", InspectSelection);
        _actions = Ui.WrappingRow(8, _liveButton, _inspectButton);
        foreach (var button in new[] { _liveButton, _inspectButton })
        {
            button.CustomMinimumSize = new Vector2(0, 36);
        }

        _absentee = Ui.MoneyBox(1, 1_000_000_000, 1000);
        _absenteeQuote = Ui.Text("", Width - 10, UiTheme.Muted, 13);
        _absentee.UpdateOnTextChanged = true;
        _absentee.ValueChanged += _ => RefreshMaxBidQuote();
        _absentee.GetLineEdit().TextSubmitted += _ => LeaveMaxBid();
        _absenteeButton = Ui.Button("Leave max bid", LeaveMaxBid);
        var absenteeSection = Ui.Section("Leave a max bid", false, out var absenteeBody,
            "The auctioneer bids for you, up to your limit");
        absenteeBody.AddChild(Ui.Text("The auctioneer bids for you, up to your limit. If your limit beats every other dealer, "
            + "you win it for one step over the next-best bid. You find out right away.", Width - 10, UiTheme.Muted, 13));
        absenteeBody.AddChild(Ui.WrappingRow(8, Ui.Label("Up to"), _absentee, _absenteeButton));
        absenteeBody.AddChild(_absenteeQuote);
        _absenteeSection = Ui.Column(6, new HSeparator(), absenteeSection);

        _details = Ui.Column(6,
            Ui.Row(8, _lotTitle, _lotWiki), _lotSub, _picture, facts, _lotHistory,
            Ui.Label("Known problems", UiTheme.Muted, 13), _problems,
            _callout, _actions, _openCar, _absenteeSection);
    }

    private void BuildBlock()
    {
        _blockTitle = Ui.Text(string.Empty, 160, UiTheme.Accent, 18);
        _price = Ui.Label(string.Empty, Colors.White, 32);
        _calls = Ui.Label(string.Empty, UiTheme.Accent, 18);
        _calls.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _leader = Ui.Text(string.Empty, 160, null, 17);

        _bidButton = UiTheme.Primary(Ui.Button("Bid", () => Bid(1), "Raise the bid one step. Shortcut: Space"));
        _jumpButton = Ui.Button("Jump", () => Bid(AuctionBidCommand.JumpSteps), "Raise three steps at once: nervous dealers may fold. Shortcut: J");
        _dropButton = Ui.Button("Drop out", Drop, "Stop bidding on this car and let the room settle it. Shortcut: X");
        _doneButton = UiTheme.Primary(Ui.Button("Done", () =>
        {
            _shownResultFor = _session.Sim.LiveAuction?.LotId ?? 0;
            Refresh();
        }, "Back to the car's details"));
        _openWonCar = Ui.Button("Open bought car", () => OpenBoughtCar(_session.Sim.LiveAuction?.LotId ?? 0));
        foreach (var button in new[] { _bidButton, _jumpButton, _dropButton, _doneButton })
        {
            button.CustomMinimumSize = new Vector2(0, 40);
        }

        _limit = Ui.Text(string.Empty, Width, UiTheme.Muted, 13);
        _rivals = Ui.Column(3);
        _log = Ui.Text(string.Empty, Width, UiTheme.Muted, 13);

        _block = Ui.Column(8,
            _blockTitle,
            Ui.WrappingRow(16, _price, _calls),
            _leader,
            Ui.WrappingRow(8, _bidButton, _jumpButton, _dropButton, _doneButton, _openWonCar),
            _limit,
            new HSeparator(),
            Ui.Label("In the room", UiTheme.Muted, 13), _rivals,
            new HSeparator(),
            Ui.Label("Auctioneer", UiTheme.Muted, 13), _log);
        _block.Visible = false;
    }

    private AuctionLot? FindLot(int id) => _session.Sim.FindLot(id);

    private void OpenBoughtCar(int lotId)
    {
        if (FindLot(lotId) is not { Status: LotStatus.Won } lot || _session.Sim.FindCar(lot.CarId) is null) return;
        CarActions.OpenInCars(_session, lot.CarId, "auction", lotId);
        RestoreSpeed();
    }

    private void OpenLotMenu(int id, Vector2 position)
    {
        var sim = _session.Sim;
        if (sim.LiveAuction is { Finished: false } || FindLot(id) is not { } clicked) return;

        var options = new List<ContextOption> { new("View lot", () => SelectLot(id)) };
        if (sim.FindAnyCar(clicked.CarId) is { } car)
        {
            options.Add(new("View car in Wiki", () =>
                _session.FollowLink("auction", "catalog", () => _session.ShowWikiPage("car:" + clicked.CarId), id)));
            if (sim.State.Catalog.FindSpec(car.ModelYearSpecId) is { } spec)
                options.Add(new("View factory specs in Wiki", () =>
                    _session.FollowLink("auction", "catalog", () => _session.ShowWikiPage("spec:" + spec.Id), id)));
        }
        if (clicked.Status == LotStatus.Lost && !string.IsNullOrEmpty(clicked.SoldTo)
            && sim.State.RivalDealers.FirstOrDefault(r => r.Name == clicked.SoldTo) is { } rival)
        {
            options.Add(new($"View {rival.Name} in Wiki", () =>
                _session.FollowLink("auction", "catalog", () => _session.ShowWikiPage("rival:" + rival.Id), id)));
        }
        if (clicked.Status == LotStatus.Won && sim.FindCar(clicked.CarId) is not null)
        {
            options.Add(new("Open bought car", () => OpenBoughtCar(id)));
            options.Add(new("Show on lot", () => _session.LocateCar(clicked.CarId)));
        }
        if (clicked.Status == LotStatus.Open)
        {
            var picked = _pick.Picked.Contains(id) ? PickedOpen() : [clicked];
            bool group = picked.Count > 1;
            var targets = picked.Where(lot => !lot.Inspected && AuctionHouses.Profile(lot.House).AllowsInspection).Select(lot => lot.Id).ToList();
            if (targets.Count > 0)
            {
                long cost = sim.InspectionCostFor(clicked.House) * targets.Count;
                string inspect = group ? $"Inspect {targets.Count} for {Ui.Money(cost)}" : $"Inspect for {Ui.Money(cost)}";
                options.Add(new(inspect, () =>
                {
                    SelectLot(id);
                    Inspect(picked);
                }, sim.CanAfford(cost) ? null : "You don't have enough cash for the inspections."));
            }

            options.Add(new(group ? "Bid live on this car" : "Bid live", () =>
            {
                SelectLot(id);
                StartLive();
            }, CantBid(sim)));
        }

        _session.ShowContextMenu(position, options);
    }

    private void SelectLot(int lotId)
    {
        _selectedLotId = lotId;

        // Picking another car after a sale has finished means "back to the list": otherwise the finished sale stays
        // on screen and hides the new car's details (and its Inspect button).
        if (_session.Sim.LiveAuction is { Finished: true } finished)
        {
            _shownResultFor = finished.LotId;
        }

        if (FindLot(lotId) is { } lot && _session.Sim.FindAnyCar(lot.CarId) is { } car)
        {
            _absentee.Value = SuggestedMaxBid(_session.Sim, car);
        }

        Refresh();
    }

    private void StartLive()
    {
        if ((_search.Text.Length > 0 && !_shown.Contains(_selectedLotId)) ||
            FindLot(_selectedLotId) is not { Status: LotStatus.Open })
        {
            return;
        }

        _session.Issue(new StartAuctionCommand(_selectedLotId));
        _session.Sim.ProcessCommands();
        if (_session.Sim.LiveAuction is { Finished: false })
        {
            _speedBeforeAuction ??= _session.Runner.Speed;
            _session.SetSpeed(GameSpeed.Paused);
            _beatClock = 0;
        }

        Refresh();
    }

    private void Bid(int steps)
    {
        _session.Issue(new AuctionBidCommand(steps));
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void LeaveMaxBid()
    {
        if (!_shown.Contains(_selectedLotId)) return;
        _absentee.Apply();
        if (FindLot(_selectedLotId) is { Status: LotStatus.Open } lot && _absentee.Value >= lot.OpeningBid)
            _session.Issue(new PlaceBidCommand(lot.Id, (long)_absentee.Value));
    }

    private void Drop()
    {
        _session.Issue(new AuctionPassCommand());
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void OnClosed()
    {
        // Walking out of the sale is dropping out of it.
        if (_session.Sim.LiveAuction is { Finished: false })
        {
            _session.Issue(new AuctionPassCommand());
            _session.Sim.ProcessCommands(); // settled now, so the clock can run again
        }

        if (_session.Sim.LiveAuction is { } last)
        {
            _shownResultFor = last.LotId; // don't greet the player with an old result next time
        }

        RestoreSpeed();
    }

    private void RestoreSpeed()
    {
        if (_speedBeforeAuction is { } speed)
        {
            _session.SetSpeed(speed);
            _speedBeforeAuction = null;
        }
    }

    public override void _Process(double delta)
    {
        // Rolled up, the sale waits for you.
        if (Visible && !Minimized && _session.Sim.LiveAuction is { Finished: false })
        {
            _beatClock += delta;
            while (_beatClock >= BeatSeconds)
            {
                _beatClock -= BeatSeconds;
                _session.Issue(new AuctionBeatCommand());
            }
        }

        base._Process(delta);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (Visible && !Minimized && IsFrontmost() && @event is InputEventKey { Pressed: true, Echo: false, CtrlPressed: true, PhysicalKeycode: Key.F })
        {
            _search.GrabFocus();
            _search.SelectAll();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (Visible && !Minimized && IsFrontmost() && @event is InputEventKey { Pressed: true, Echo: false, CtrlPressed: true, PhysicalKeycode: Key.A })
        {
            PickWhere(_ => true);
            GetViewport().SetInputAsHandled();
            return;
        }

        // Other windows can be used while the auction runs. Bid shortcuts belong to the front window.
        if (!Visible || Minimized || !IsFrontmost()
            || @event is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false } key)
        {
            return;
        }

        var run = _session.Sim.LiveAuction;
        bool running = run is { Finished: false };
        switch (key.PhysicalKeycode)
        {
            case Key.Space or Key.Enter or Key.KpEnter when running:
                Bid(1);
                break;
            case Key.J when running:
                Bid(AuctionBidCommand.JumpSteps);
                break;
            case Key.X when running:
                Drop();
                break;
            case Key.Enter or Key.KpEnter when !running:
                StartLive();
                break;
            case Key.Key1 or Key.Key2 or Key.Key3 or Key.Key4 when running:
                break; // the clock stays stopped while a car is on the block
            default:
                return;
        }

        GetViewport().SetInputAsHandled();
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (_autoStart)
        {
            sim.ProcessCommands(); // let the demo's queued bids land first, so we pick a car that's still for sale
        }

        if (_autoStart && sim.State.Auction.Lots.FirstOrDefault(l => l.House == _activeHouse && l.Status == LotStatus.Open) is { } first)
        {
            _autoStart = false;
            _selectedLotId = first.Id;
            StartLive();
            return;
        }

        var run = sim.LiveAuction;
        bool liveRunning = run is { Finished: false };
        foreach (var kind in AuctionHouses.All)
        {
            var profile = AuctionHouses.Profile(kind);
            bool unlocked = sim.IsAuctionHouseUnlocked(kind);
            var tab = _houseTabs[kind];
            tab.Text = unlocked ? profile.ShortName : $"{profile.ShortName} [Locked]";
            tab.SetPressedNoSignal(kind == _activeHouse);
            tab.Disabled = liveRunning && kind != _activeHouse;
            tab.TooltipText = unlocked ? profile.Tagline : $"{profile.Name} (Locked) — {sim.GetAuctionHouseStatus(kind).Summary}";
        }

        var activeProfile = AuctionHouses.Profile(_activeHouse);
        var houseStatus = sim.GetAuctionHouseStatus(_activeHouse);
        var feePct = (int)Math.Round(activeProfile.BuyerFeeMultiplier * 100);
        string feeText = feePct == 100 ? "Standard buyer fees" : $"{feePct}% buyer fees";
        string gradeText = activeProfile.HasGrade ? "Graded" : "Ungraded (as-is)";
        string inspectText = activeProfile.AllowsInspection ? $"Inspection {Ui.Money(sim.InspectionCostFor(_activeHouse))}" : "No inspections";
        string arbText = activeProfile.AllowsArbitration ? $"{_session.Content.Balance.Auction.ArbitrationDays}-day arbitration" : "No arbitration (as-is)";
        _houseBanner.Text = $"{activeProfile.Name}: {gradeText} · {inspectText} · {arbText} · {feeText}";

        var house = sim.State.Auction;
        var balance = _session.Content.Balance.Auction;
        int daysToAuction = sim.DaysUntilNextAuction();
        var houseLots = house.Lots.Where(l => l.House == _activeHouse).ToList();
        int open = houseLots.Count(l => l.Status == LotStatus.Open);
        _info.Text = !houseStatus.Unlocked
            ? $"{activeProfile.Name} is locked. {houseStatus.Summary}"
            : $"{open} car{(open == 1 ? string.Empty : "s")} for sale. "
              + (sim.ParkingRoom == 0 ? "No parking space left, so you can't bid. "
                  : $"Room to park {sim.ParkingRoom} more. ")
              + $"You can spend {Ui.Money(sim.Ledger.FloorplanAvailable)} with your car loan. "
              + (daysToAuction <= 1 ? "New cars arrive tonight at midnight." : $"New cars in {daysToAuction} days.");

        _lockedPanel.Visible = !houseStatus.Unlocked;
        _split.Visible = houseStatus.Unlocked;
        if (!houseStatus.Unlocked)
        {
            _lockedTitle.Text = $"{activeProfile.Name} (Locked)";
            _lockedBody.Text = activeProfile.Tagline;
            _lockedProgress.Text = string.Join('\n', houseStatus.ProgressLines);
            _consigned.Visible = false;
            return;
        }

        string inspectRule = activeProfile.AllowsInspection
            ? $"An inspection costs {Ui.Money(sim.InspectionCostFor(_activeHouse))}. The other dealers don't see your report."
            : "This house sells cars as-is with no pre-sale inspections.";
        string arbRule = activeProfile.AllowsArbitration
            ? $"Bought a car with a serious problem the auction didn't mention? You can return it within {balance.ArbitrationDays} days from its details in the Cars window."
            : "All sales at this house are final with no arbitration rights.";
        _rules.Text = "You can only bid while you have a parking space for the car.\n"
                      + "Set a batch limit to zero to turn it off. Review picks groups cars by the first limit they fail before any wins.\n"
                      + $"You pay an auction fee on every car you win: {Ui.Money(sim.BuyerFeeFor(500, _activeHouse))} on a cheap car, "
                      + $"up to {Ui.Money(sim.BuyerFeeFor(50_000, _activeHouse))} on an expensive one.\n"
                      + $"{inspectRule}\n"
                      + $"{arbRule}\n"
                      + $"A new list comes twice a month: {sim.AuctionLotsFor(_activeHouse)} cars here for a store your size.\n"
                      + "To sell your own car at the local auction, right-click it in Cars and choose the auction action.";

        var mine = sim.Cars.Values.Where(c => c.Status == CarStatus.Consigned).OrderBy(c => c.Id).ToList();
        _consigned.Visible = mine.Count > 0;
        _consigned.Text = mine.Count == 1 ? "1 of your cars is in the next sale." : $"{mine.Count} of your cars are in the next sale.";
        _consigned.TooltipText = string.Join("\n", mine.Select(c =>
            $"{sim.Describe(c)}: {(c.AuctionReserve > 0 ? $"minimum {Ui.Money(c.AuctionReserve)}" : "no minimum")}"))
            + "\nTo take one back, open it in Cars.";

        if ((FindLot(_selectedLotId) is not { } selected || selected.House != _activeHouse)
            && houseLots.FirstOrDefault(l => l.Status == LotStatus.Open) is { } firstOpen)
        {
            SelectLot(firstOpen.Id);
            return;
        }

        var buying = sim.State.Rules.AuctionBuying;
        string signature = $"{_activeHouse}|{house.ListDay}|{sim.Today}|{buying}|{sim.Ledger.Cash}|{sim.Ledger.FloorplanAvailable}|{sim.State.Rules.Sandbox}|{_columns.Signature}|" + string.Join(';', houseLots.Select(l => $"{l.Id}{l.Status}{l.Inspected}"));
        if (signature != _signature)
        {
            var position = _shownWeek == house.ListDay ? Ui.CaptureListPosition(_tree) : default;
            _shownWeek = house.ListDay;
            _signature = signature;
            RebuildList(sim, house);
            Ui.RestoreListPosition(_tree, position);

            // A search that hides the car on the right moves on to the first one it shows.
            if (_search.Text.Length > 0 && !_shown.Contains(_selectedLotId) && _tree.GetRoot()?.GetFirstChild() is { } top)
            {
                SelectLot((int)top.GetMetadata(0).AsInt64());
            }
        }
        SelectListRow();

        if (_devPick && open > 0)
        {
            _devPick = false;
            PickWhere(_ => true);
        }
        _buyingSettings.Text = buying.Enabled ? "Criteria on" : "Buying criteria";
        _pickMatches.Visible = buying.Enabled;
        _pickPending.Visible = buying.Enabled && buying.RequireInspection && activeProfile.AllowsInspection;
        if (buying.Enabled)
        {
            int matches = CriteriaLots(false).Count();
            int pending = buying.RequireInspection ? CriteriaLots(true).Count() : 0;
            _pickMatches.Text = $"Pick matches ({matches})";
            _pickMatches.Disabled = matches == 0;
            _pickPending.Text = $"Pick for inspection ({pending})";
            _pickPending.Disabled = pending == 0;
        }

        RefreshBulk(sim, liveRunning);
        bool showBlock = run is not null && (!run.Finished || _shownResultFor != run.LotId) && house.Lots.Any(l => l.Id == run.LotId && l.House == _activeHouse);
        _block.Visible = showBlock;
        _tree.MouseFilter = run is { Finished: false } ? MouseFilterEnum.Ignore : MouseFilterEnum.Stop;
        if (showBlock)
        {
            _details.Visible = false;
            _empty.Visible = false;
            RefreshBlock(run!);
        }
        else
        {
            RefreshDetails();
        }
    }

    private void RefreshDetails()
    {
        var sim = _session.Sim;
        var lot = _shown.Contains(_selectedLotId) ? FindLot(_selectedLotId) : null;
        var car = lot is not null ? sim.FindAnyCar(lot.CarId) : null;
        _details.Visible = car is not null;
        _empty.Visible = car is null;
        if (lot is null || car is null)
        {
            _empty.Text = sim.State.Auction.Lots.Count == 0
                ? "No cars for sale right now. A new list comes twice a month."
                : _shown.Count == 0 ? "No lots match your search. Clear the search to see all lots."
                : "Pick a car from the list.";
            return;
        }

        var content = _session.Content;
        var profile = AuctionHouses.Profile(lot.House);
        var model = sim.GetModelInfo(car.ModelId);
        string paint = content.PaintColors.TryGet(car.PaintId, out var p) ? p.Name : car.PaintId;
        string body = content.BodyTypes.TryGet(model.BodyType, out var b) ? b.Name : model.BodyType;
        string gradeLabel = lot.HasGrade ? $"grade {lot.Grade.ToString("0.0", Ui.Culture)} of 5" : "ungraded (as-is)";
        _lotTitle.Text = sim.Describe(car);
        _lotSub.Text = $"{paint} {body.ToLowerInvariant()}  ·  {Ui.Miles(car.DisplayedMileage)}  ·  {gradeLabel}  ·  "
                       + $"{lot.Rivals.Count} other dealer{(lot.Rivals.Count == 1 ? string.Empty : "s")} interested";
        _lotSub.TooltipText = Glossary.Explain("Grade");
        _lotSub.MouseFilter = MouseFilterEnum.Pass;
        _picture.Show(model.BodyType, p is not null ? Color.FromHtml(p.Hex) : Colors.Gray);

        long wholesale = sim.Guide.AuctionWholesale(car);
        long retail = sim.Guide.Retail(car);
        long spread = retail - wholesale - sim.BuyerFeeFor(wholesale, lot.House);
        int owners = Math.Max(1, car.TitleHistory.Count > 0 ? car.TitleHistory.Count : car.OwnerHistory.Count);
        string buyers = sim.Guide.SegmentIdFor(car);
        _lotFacts["VIN"].Text = string.IsNullOrEmpty(car.Vin) ? "—" : car.Vin;
        _lotFacts["Suits"].Text = content.Segments.TryGet(buyers, out var demographic) ? $"{demographic.Name} buyers" : buyers;
        _lotFacts["Prior owners"].Text = (owners == 1 ? "1 prior owner" : $"{owners} prior owners") + $" · {car.TitleBrand}";
        _lotFacts["Prior owners"].Modulate = car.TitleBrand is "Rebuilt" or "Flood history" or "Salvage"
            ? UiTheme.Negative
            : car.TitleBrand != "Clean" ? UiTheme.Accent : Colors.White;
        _lotHistory.Visible = car.TitleHistory.Count > 0;
        if (_lotHistory.Visible)
        {
            _lotHistory.Text = "Owner log: " + string.Join(" | ", car.TitleHistory.Select(t =>
            {
                string m = t.MilesDriven > 0 ? $"+{Ui.Miles(t.MilesDriven)}" : $"{t.FromYear}";
                return $"{t.OwnerName} ({m}): {(string.IsNullOrEmpty(t.IncidentSummary) ? t.Event : t.IncidentSummary)}";
            }));
        }
        _lotFacts["Dealers usually pay"].Text = Ui.Money(wholesale);
        _lotFacts["Guide price"].Text = Ui.Money(retail);
        _lotFacts["Est. spread"].Text = $"{Ui.SignedMoney(spread)} (before repairs)";
        _lotFacts["Est. spread"].Modulate = spread >= 300 ? UiTheme.Positive : spread >= 0 ? UiTheme.Accent : UiTheme.Negative;
        _lotFacts["Bidding opens at"].Text = Ui.Money(lot.OpeningBid);
        _lotWiki.Visible = true;

        var lines = car.KnownDefects
            .Select(d => content.Defects.TryGet(d.DefectId, out var def) ? $"• {def.Name} (about {Ui.Money(def.RepairCost)} to fix)" : $"• {d.DefectId}")
            .Concat(car.ObservedSymptoms.Select(s => $"• {(content.Symptoms.TryGet(s, out var sym) ? sym.Name : s)} (noticed, cause unknown)"))
            .ToList();
        _problems.Text = (lines.Count == 0 ? "None announced." : string.Join("\n", lines))
                         + (lot.Inspected ? "\nInspected by your mechanic."
                             : !profile.AllowsInspection ? "\nSold as-is: no pre-sale inspection or arbitration."
                             : "\nNot inspected: there may be problems nobody has announced.")
                         + (!profile.AllowsArbitration && profile.AllowsInspection ? "\nSold with no arbitration rights." : string.Empty);

        long inspectCost = sim.InspectionCostFor(lot.House);
        (string advice, Color color) = lot.Status switch
        {
            LotStatus.Won => ($"You bought it for {Ui.Money(lot.SoldFor)}. It's on its way to your lot: find it in Cars.", UiTheme.Positive),
            LotStatus.Lost when lot.SoldFor > 0 => ($"Sold to {lot.SoldTo ?? "another dealer"} for {Ui.Money(lot.SoldFor)}.", UiTheme.Muted),
            LotStatus.Lost => ("Nobody bid, so it was pulled from the sale.", UiTheme.Muted),
            _ when !profile.AllowsInspection => ("Sold as-is with no inspection or arbitration. Budget for hidden mechanical work before bidding.", UiTheme.Accent),
            _ when !lot.Inspected => ($"Nobody has inspected it. For {Ui.Money(inspectCost)} your mechanic looks it over first "
                                      + "and finds most problems the auction didn't announce.", UiTheme.Accent),
            _ => ($"Dealers usually pay about {Ui.Money(wholesale)}. Win it near that and you can sell it for around the "
                  + $"guide price ({Ui.Money(retail)}), less any repairs.", UiTheme.Positive),
        };
        _advice.Text = advice;
        _calloutStyle.BorderColor = color;

        bool isOpen = lot.Status == LotStatus.Open;
        _actions.Visible = isOpen;
        _openCar.Visible = lot.Status == LotStatus.Won && sim.FindCar(lot.CarId) is not null;
        _absenteeSection.Visible = isOpen;
        RefreshInspectionButton(PickedOpen(), lot);
        string? cantBid = CantBid(sim);
        Ui.Allow(_liveButton, cantBid, "Put the car on the block and bid against the other dealers. Shortcut: Enter");
        RefreshMaxBidQuote();
    }

    private void RefreshInspectionButton(List<AuctionLot> lots, AuctionLot focus)
    {
        if (lots.Count == 0) lots.Add(focus);
        int count = lots.Count(l => !l.Inspected && AuctionHouses.Profile(l.House).AllowsInspection);
        long cost = count * _session.Sim.InspectionCostFor(focus.House);
        _inspectButton.Visible = count > 0;
        _inspectButton.Text = lots.Count > 1 || lots[0].Id != focus.Id
            ? $"Inspect selected ({count}) · {Ui.Money(cost)}" : $"Inspect: {Ui.Money(cost)}";
        Ui.Allow(_inspectButton, _session.Sim.CanAfford(cost) ? null : "Not enough cash for inspections.",
            "Inspect selected cars for undisclosed problems. Already inspected cars are skipped.");
    }

    private static string PurchaseCostText(Simulation sim, long hammer, AuctionHouseKind house) =>
        $"{Ui.Money(hammer)} on the car loan + {Ui.Money(sim.BuyerFeeFor(hammer, house))} cash fee";

    private static string GuideMarginText(Simulation sim, long hammer, long retail, AuctionHouseKind house) =>
        $"At guide, that leaves {Ui.SignedMoney(retail - hammer - sim.BuyerFeeFor(hammer, house))} before repairs and other costs.";

    private void RefreshMaxBidQuote()
    {
        if (FindLot(_selectedLotId) is not { Status: LotStatus.Open } lot || _session.Sim.FindAnyCar(lot.CarId) is not { } car)
            return;
        var sim = _session.Sim;
        long max = (long)_absentee.Value;
        string? why = CantBid(sim) ?? (max < lot.OpeningBid ? $"Bidding opens at {Ui.Money(lot.OpeningBid)}." : null);
        _absenteeQuote.Text = why ?? $"At your max: {PurchaseCostText(sim, max, lot.House)}. {GuideMarginText(sim, max, sim.Guide.Retail(car), lot.House)}";
        if (why is null && sim.AuctionPurchaseBlock(max, lot.House) is { } budget)
            _absenteeQuote.Text += $"\nAt this price: {budget} You may win for less.";
        Ui.Allow(_absenteeButton, why, "The auctioneer bids for you up to this amount.");
    }

    private void RefreshBlock(AuctionRun run)
    {
        var sim = _session.Sim;
        var lot = sim.FindLot(run.LotId);
        var car = lot is not null ? sim.FindAnyCar(lot.CarId) : null;
        _blockTitle.Text = (car is not null ? sim.Describe(car) : "Car") + (lot is { Inspected: true } ? "  (inspected)" : string.Empty);
        _price.Text = Ui.Money(run.Price);
        (_leader.Text, _leader.Modulate) = run switch
        {
            { Finished: true, PlayerLeads: true } => ("You bought it!", UiTheme.Positive),
            { Finished: true, HasBid: true } => ($"Sold to {run.LeaderName}", UiTheme.Muted),
            { Finished: true } => ("No sale", UiTheme.Muted),
            { PlayerLeads: true } => ("You have the high bid", UiTheme.Positive),
            { HasBid: true } => ($"{run.LeaderName} has the high bid", UiTheme.Negative),
            _ => ("Nobody has bid yet", UiTheme.Muted),
        };
        _calls.Text = run.Finished ? "SOLD" : run.Calls switch
        {
            1 => "Going once...",
            2 => "Going twice...",
            _ => run.HasBid ? "Bidding" : "Opening",
        };

        if (_rivalRowsFor != run)
        {
            foreach (var child in _rivals.GetChildren())
            {
                child.QueueFree();
            }

            _rivalRows.Clear();
            foreach (var bidder in run.Bidders)
            {
                var nameLabel = Ui.Text(bidder.Rival.Name, 125);
                nameLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                var moodLabel = Ui.Text("", 110);
                _rivals.AddChild(Ui.Row(8, nameLabel, moodLabel));
                _rivalRows.Add((nameLabel, moodLabel));
            }

            _rivalRowsFor = run;
        }

        for (int i = 0; i < run.Bidders.Count; i++)
        {
            var bidder = run.Bidders[i];
            var (word, color) = bidder.Mood switch
            {
                RivalMood.Leading => ("high bid", UiTheme.Accent),
                RivalMood.Eager => ("eager", UiTheme.Positive),
                RivalMood.Thinking => ("thinking...", new Color(0.95f, 0.85f, 0.45f)),
                RivalMood.Hesitating => ("hesitating", new Color(1f, 0.6f, 0.3f)),
                _ => ("out", UiTheme.Muted with { A = 0.6f }),
            };
            var (nameLabel, moodLabel) = _rivalRows[i];
            nameLabel.Modulate = bidder.Mood == RivalMood.Out ? UiTheme.Muted with { A = 0.6f } : Colors.White;
            moodLabel.Text = word;
            moodLabel.Modulate = color;
        }

        _log.Text = string.Join('\n', run.Log.TakeLast(5));

        long next = run.PriceForBid(1);
        long jump = run.PriceForBid(AuctionBidCommand.JumpSteps);

        _bidButton.Text = $"Bid {Ui.Money(next)}";
        _jumpButton.Text = $"Jump to {Ui.Money(jump)}";
        string? whyNot = run.Finished ? "The sale is over."
            : run.PlayerOut ? "You dropped out of this one."
            : run.PlayerLeads ? "You already have the high bid. Wait for someone to outbid you."
            : null;
        string? bidBlock = whyNot ?? (lot is not null ? sim.AuctionPurchaseBlock(next, lot.House) : null);
        Ui.Allow(_bidButton, bidBlock, "Raise the bid one step. Shortcut: Space");
        Ui.Allow(_jumpButton, whyNot ?? (lot is not null ? sim.AuctionPurchaseBlock(jump, lot.House) : null), "Raise three steps at once: nervous dealers may fold. Shortcut: J");
        _bidButton.Visible = _jumpButton.Visible = !run.Finished;
        _dropButton.Visible = !run.Finished;
        _dropButton.Disabled = run.PlayerOut;
        _dropButton.Text = run.PlayerLeads ? "Let the sale finish" : "Drop out";
        _dropButton.TooltipText = run.PlayerLeads ? "Your bid still stands. Let the other dealers answer now. Shortcut: X"
            : "Stop bidding on this car and let the room settle it. Shortcut: X";
        _doneButton.Visible = run.Finished;
        _openWonCar.Visible = run.Finished && lot is { Status: LotStatus.Won } && sim.FindCar(lot.CarId) is not null;
        _limit.Text = "";
        if (!run.Finished && car is not null && lot is not null)
        {
            long retail = sim.Guide.Retail(car);
            _limit.Text = run.PlayerLeads
                ? $"If you win: {PurchaseCostText(sim, run.Price, lot.House)}. {GuideMarginText(sim, run.Price, retail, lot.House)}"
                    + "\nYour bid stands if you leave. Finish the sale before making changes elsewhere."
                : $"Next bid: {PurchaseCostText(sim, next, lot.House)}. {GuideMarginText(sim, next, retail, lot.House)}\n"
                    + $"Jump bid: {PurchaseCostText(sim, jump, lot.House)}. {GuideMarginText(sim, jump, retail, lot.House)}"
                    + (bidBlock is null ? "" : $"\n{bidBlock}");
        }
    }

    private void RebuildList(DealershipTycoon.Sim.Simulation sim, AuctionHouse house)
    {
        _suppressSelect = true;
        _tree.Clear();
        var root = _tree.CreateItem();
        string[] terms = _search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _shown.Clear();
        var batch = Batch([]);
        foreach (var lot in house.Lots.Where(l => l.House == _activeHouse))
        {
            var car = sim.FindAnyCar(lot.CarId);
            if (car is null || !CarActions.Matches(_session, car, terms))
            {
                continue;
            }

            _shown.Add(lot.Id);

            var item = _tree.CreateItem(root);
            var name = sim.Describe(car);
            _columns.Set(item, "Car", Ui.ShortCarName(name, car.Year), tip: name);
            item.SetMetadata(0, lot.Id);
            int known = car.KnownDefects.Count() + car.ObservedSymptoms.Count;
            _columns.Set(item, "Problems", known == 0 ? "-" : $"{known} known", known == 0 ? UiTheme.Muted : UiTheme.Accent);
            _columns.Set(item, "Dealers pay", Ui.Money(sim.Guide.AuctionWholesale(car)));
            _columns.Set(item, "Miles", car.DisplayedMileage.ToString("N0", Ui.Culture), null, null, car.DisplayedMileage);
            _columns.Set(item, "Year", car.Year.ToString(), null, null, car.Year);
            _columns.Set(item, "Grade", lot.HasGrade ? lot.Grade.ToString("0.0", Ui.Culture) : "As-is", sortValue: lot.Grade);
            _columns.Set(item, "Buyers", _session.Content.Segments.TryGet(sim.Guide.SegmentIdFor(car), out var segment) ? segment.Name : "-");
            _columns.Set(item, "Body", _session.Content.BodyTypes.TryGet(sim.GetModelInfo(car.ModelId).BodyType, out var body) ? body.Name : "-");
            (string status, Color color) = lot.Status switch
            {
                LotStatus.Won => ($"Won {Ui.Money(lot.SoldFor)}", UiTheme.Positive),
                LotStatus.Lost => (lot.SoldFor > 0 ? $"Sold {Ui.Money(lot.SoldFor)}" : "No sale", UiTheme.Muted),
                _ when lot.Inspected => ("Inspected", UiTheme.TextPrimary),
                _ => ("For sale", UiTheme.TextPrimary),
            };
            _columns.Set(item, "Status", status, color);
            if (lot.Status == LotStatus.Open)
            {
                var quote = batch.Quote(sim, lot, car);
                long gross = sim.Guide.Retail(car) - quote.Bid - sim.BuyerFeeFor(quote.Bid, lot.House);
                string tip = quote.Block ?? $"At this batch cap, estimated gross is {Ui.SignedMoney(gross)} after buyer fees. Earlier wins may reduce the cap.";
                _columns.Set(item, "Bid cap", quote.Block is null ? Ui.Money(quote.Bid) : "Skip", tip: tip, sortValue: quote.Bid);
                _columns.Set(item, "Est. gross", quote.Block is null ? Ui.SignedMoney(gross) : "—", tip: tip, sortValue: quote.Block is null ? gross : long.MinValue);
            }
            if (lot.Status != LotStatus.Open && _columns.Slot("Car") is >= 0 and int carSlot)
            {
                item.SetCustomColor(carSlot, UiTheme.Muted);
            }

            if (lot.Id == _selectedLotId)
            {
                item.Select(0);
            }
        }

        _suppressSelect = false;
        _pick.Picked.IntersectWith(_shown); // a bulk bid never reaches a car the search has hidden
        _pick.Paint();
    }

    private void SelectListRow()
    {
        if (_tree.GetSelected()?.GetMetadata(0).AsInt32() == _selectedLotId) return;

        _suppressSelect = true;
        for (var item = _tree.GetRoot()?.GetFirstChild(); item is not null; item = item.GetNext())
        {
            if (item.GetMetadata(0).AsInt32() != _selectedLotId) continue;
            item.Select(0);
            break;
        }
        _suppressSelect = false;
    }
}
