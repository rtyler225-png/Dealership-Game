using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Your cars: a short list on the left (name, asking price, profit, and the next thing each car needs), and the
/// picked car's full details and buttons on the right. Cars that need you sort to the top. Clicking a car on the lot
/// while this is open shows it here. Shift- or Ctrl-click several cars to act on them all at once.
/// </summary>
public partial class InventoryWindow : HudWindow
{
    /// <summary>Every column the list can show. Right-click a title to choose; Shift-click titles to sort by several.</summary>
    private static readonly ColumnChooser.Def[] Columns =
    [
        new("Car", 200, Wrap: true),
        new("Asking", 76, Tip: "The price on the windshield."),
        new("Profit", 76, Tip: "Asking price minus everything you have put into the car."),
        new("Condition", 84, Tip: "Overall shape, 0 to 100. Hidden problems are not counted until found."),
        new("Next step", 130, ByValue: true, Tip: "What the car needs from you next. Sorted most urgent first."),
        new("Miles", 76, false, "Miles on the odometer.", true),
        new("Days", 56, false, "Days on the lot.", true),
        new("Protection", 128, false, "Which automatic actions this car skips."),
        new("Price cut", 98, false, "Next midnight's projected reduction if automatic price cuts are enabled.", true),
        new("Dealer offer", 112, false, "What a dealer would pay today.", true),
        new("Dealer gross", 116, false, "Dealer offer less total invested today.", true),
        new("Cash released", 125, false, "Dealer offer less outstanding car loan today.", true),
        new("7d interest", 105, false, "Interest over the next seven days at today's rates if you keep the car.", true),
        new("Principal due", 118, false, "Early car-loan payment in the next seven days.", true),
        new("Due date", 106, false, "Next scheduled principal payment within seven days.", true),
        new("Cost", 76, false, "Everything you have put into the car: purchase, repairs and interest."),
        new("Worth", 76, false, "What the price guide says it is worth on a lot today."),
        new("Buyers", 90, false, "The kind of shopper it suits."),
        new("Body", 90, false, "Body style."),
        new("VIN", 142, false, "Vehicle Identification Number."),
        new("Title", 86, false, "Title status: Clean, Rebuilt, Salvage, Lemon, or Flood."),
        new("Dealer check", 150, false, "Next midnight at current offers. Hover for the dealer sale decision.", Wrap: true),
        new("Cut check", 150, false, "Next midnight at current prices. Hover for the price cut decision.", Wrap: true),
        new("Staff minimum", 134, false, "Lowest price staff can negotiate before trade allowance. Excludes store financing.", true),
    ];
    private static readonly int DefaultTableWidth = Ui.ListWidth(Columns.Where(d => d.Default).Select(d => d.Width));

    private static readonly string[] Filters = ["All stock", "Needs attention", "On sale", "In the shop", "Waiting for parking", "Away from the lot", "Long time in stock", "Off sale", "Service vehicles", "Dealer sale preview", "Price cut preview", "Protected stock", "Principal due in 7d", "Needs repair OK", "Waiting for parts"];
    private enum StockFilter { All, Attention, Display, Shop, Parking, Away, Aging, OffSale, Service, DealerReview, MarkdownReview, Protected, Paydowns, Approval, Parts }
    private IReadOnlyDictionary<int, long> _cuts = new Dictionary<int, long>();
    private HashSet<int> _dealerIds = [];
    private IReadOnlyDictionary<int, StockReview>? _stockReviews;

    private GameSession _session = null!;
    private Tree _tree = null!;
    private LineEdit _search = null!;
    private OptionButton _filter = null!;
    private ScrollContainer _detailScroll = null!;
    private Label _summary = null!;
    private Control _fleetPricing = null!;
    private CarDetails _details = null!;
    private Label _empty = null!;
    private SpinBox _markup = null!;
    private Label _arrivalsNote = null!;
    private Button _changePolicy = null!;
    private ColumnChooser _columns = null!;
    protected override float ExtraOpeningWidth => Math.Max(0, _columns.PreferredWidth - DefaultTableWidth);
    private bool _suppressSelect;
    private string _signature = string.Empty;
    private HashSet<int> _visibleIds = [];

    // Bulk actions: the picked cars (Shift/Ctrl-click), and the buttons that act on all of them.
    private MultiPick _pick = null!;
    private bool _devPicked;
    private PanelContainer _bulk = null!;
    private Label _bulkTitle = null!;
    private Button _bulkFix = null!, _bulkMove = null!, _bulkOff = null!, _bulkOn = null!;
    private Button _protect = null!;
    private Control _comparison = null!;
    private Label _comparisonText = null!;
    private Button _reviewSale = null!;
    private DealershipTycoon.Sim.Economy.DealerComparison? _shownSale;
    private SpinBox _bulkMarkup = null!;

    /// <summary>The car shown when nothing on the lot is selected: the top of the list.</summary>
    private int _fallbackId;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Your cars", new Vector2(1020, 0));

        _summary = Ui.Label(string.Empty, UiTheme.Muted);
        var factory = Ui.Button("Factory & franchises", () => _session.FollowLink("inventory", "factory", () => _session.ShowWindow("factory")));
        Body.AddChild(Ui.Row(12, _summary, factory));

        _search = new LineEdit
        {
            PlaceholderText = "Find a car (name, VIN, title…)",
            ClearButtonEnabled = true,
            TooltipText = "Search by year, maker, model, trim, body style, buyers, VIN or title status (Ctrl+F).",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _search.TextChanged += _ => ApplyFilters();
        _search.TextSubmitted += _ => _search.ReleaseFocus();
        _filter = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (string name in Filters) _filter.AddItem(name);
        _filter.Select((int)StockFilter.All);
        _filter.ItemSelected += _ => ApplyFilters();

        _tree = Ui.List(["Car"], [200], new Vector2(DefaultTableWidth, 300));
        _columns = ColumnChooser.Attach(_tree, "cars", Columns, () => { _signature = string.Empty; Refresh(); });
        _tree.ItemSelected += OnItemSelected;
        _pick = new MultiPick(_tree, id => _session.Sim.FindCar(id) is not null);
        Ui.OnRowContextClick(_tree, (id, position) =>
            CarActions.OpenMenu(_session, position, id, _pick.Picked.Contains(id) ? PickedIds() : [id], Close, source: "inventory"));
        _pick.Changed += () =>
        {
            RefreshBulk(_session.Sim);
        };

        var picks = Ui.Row(6,
            Ui.Label("Shift- or Ctrl-click to pick several cars. Pick:", UiTheme.Muted, 13),
            SmallGhost("All shown", () => PickWhere(_ => true), "Pick the cars in the current results"),
            SmallGhost("Not fixed up", () => PickWhere(NotFixedUp),
                "Pick the cars your mechanic hasn't been over yet"),
            SmallGhost("None", () => PickWhere(_ => false), "Clear the picked cars"));

        _markup = new NumberBox { MinValue = -99, MaxValue = 10_000, AllowGreater = true, Value = 8, Suffix = "%", SelectAllOnFocus = true, CustomMinimumSize = new Vector2(96, 0) };
        var pricing = Ui.Section("Price all your cars at once", false, out var pricingBody,
            "Set every asking price to the guide price plus a markup");
        _fleetPricing = pricing;
        pricingBody.AddChild(Ui.Row(8,
            Ui.Label("Guide price +"),
            _markup,
            Ui.Button("Apply to every car", () => { _markup.Apply(); CarActions.PriceEveryCar(_session, _markup.Value / 100.0); },
                "Set every asking price to the guide price plus this much. Around +8% leaves room for haggling.")));
        var midnight = Ui.Button("Midnight review", OpenMidnight,
            "Compare dealer sales and price cuts for the cars shown, including skipped cars.");
        var left = Ui.Column(6, Ui.Row(6, _search, _filter, midnight), picks, _tree, BuildBulk(), pricing, BuildArrivals());

        _details = new CarDetails();
        _details.Bind(session, showName: true);
        _empty = Ui.Text(string.Empty, CarDetails.Width, UiTheme.Muted);
        _comparisonText = Ui.Text("", 270, null, 13);
        _reviewSale = Ui.Button("Review dealer sale…", OpenDealerBreakdown);
        _comparison = Ui.Callout(Ui.Column(5, Ui.Label("Hold or sell · 7 days", UiTheme.Accent, 15),
            _comparisonText, _reviewSale), UiTheme.Accent);
        var right = Ui.Column(0, _comparison, _empty, _details);

        _stockSplit = Ui.ListAndDetails(left, right, CarDetails.Width + 22, 540, out _detailScroll);
        Body.AddChild(_stockSplit);
        Body.AddChild(BuildDealerBreakdown());
        Body.AddChild(BuildMidnight());
        session.SimulationReplaced += () =>
        {
            HideDealerBreakdown();
            HideMidnight();
            _signature = string.Empty;
            _fallbackId = 0;
            _visibleIds.Clear();
            ResetFilters();
            _pick.Set([]);
        };
        session.WindowShowRequested += name =>
        {
            if (name == "inventory")
            {
                HideDealerBreakdown();
                HideMidnight();
                RevealSelectedCar();
            }
        };
        void Review(StockFilter filter)
        {
            session.ShowWindow("inventory");
            _search.Text = "";
            _filter.Select((int)filter);
            _pick.Set([]);
            ApplyFilters();
        }
        session.DealerReviewRequested += () => Review(StockFilter.DealerReview);
        session.MarkdownReviewRequested += () => Review(StockFilter.MarkdownReview);
        session.PaydownReviewRequested += () => Review(StockFilter.Paydowns);
        session.SelectionChanged += () =>
        {
            if (Visible && _stockSplit.Visible && !Minimized && !_suppressSelect && !_visibleIds.Contains(session.SelectedCarId)) RevealSelectedCar();
        };
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        int carId = sourceRow ?? ShownCarId;
        bool reviewing = _midnight.Visible;
        var reviewPicks = Ui.TableSelection(_checks).Picked.ToHashSet();
        var reviewPosition = reviewing ? Ui.PreserveTableState(_checks) : null;
        var sort = ListSorter.Capture(_tree);
        string search = _search.Text;
        int filter = _filter.Selected;
        int[] picked = PickedIds().ToArray();
        float listScroll = _tree.GetScroll().Y;
        int detailScroll = _detailScroll.ScrollVertical;
        return () =>
        {
            if (reviewing) HideMidnight();
            ListSorter.Restore(_tree, sort);
            _search.Text = search;
            _filter.Select(filter);
            _suppressSelect = true;
            _session.SelectCar(_session.Sim.FindCar(carId) is not null ? carId : 0);
            _suppressSelect = false;
            _fallbackId = _session.SelectedCarId;
            Refresh();
            _pick.Set(picked.Where(_visibleIds.Contains));
            Ui.RestoreListScroll(_tree, listScroll);
            Ui.RestoreDetailScroll(_detailScroll, detailScroll);
            if (reviewing)
            {
                OpenMidnight();
                Ui.TableSelection(_checks).Set(_checkRows.Select(r => r.Id.ToString()).Where(reviewPicks.Contains));
                reviewPosition?.Invoke();
            }
        };
    }

    private bool NotFixedUp(Car car)
    {
        string tag = CarDetails.Advise(_session.Sim, _session.Content, car).Tag;
        return tag == "Fix it up" || tag == "Below standard" && !car.ReconInspected && CarActions.CanQueueRepairs(_session.Sim, car);
    }

    private Control BuildArrivals()
    {
        _arrivalsNote = Ui.Text("", 380, UiTheme.Muted, 13);
        _changePolicy = Ui.Button("Change in Policies", () =>
        {
            string tab = RepairFilter ? "Repairs" : SellingFilter ? "Selling" : "Buying";
            _session.FollowLink("inventory", "policies", () => _session.ShowPoliciesTab(tab));
        });
        return Ui.Row(8, _arrivalsNote, _changePolicy);
    }

    private bool SellingFilter => (StockFilter)_filter.Selected is StockFilter.DealerReview or StockFilter.MarkdownReview or StockFilter.Protected or StockFilter.Aging;
    private bool RepairFilter => (StockFilter)_filter.Selected is StockFilter.Shop or StockFilter.Approval or StockFilter.Parts;

    private void RefreshArrivals(Simulation sim)
    {
        _changePolicy.Visible = (StockFilter)_filter.Selected != StockFilter.Paydowns;
        if (!_changePolicy.Visible)
        {
            _arrivalsNote.Text = "Next step shows the payment date and principal. Interest drops after the payment posts.";
            return;
        }
        if (RepairFilter)
        {
            _arrivalsNote.Text = "Repair jobs skip automatic price cuts and dealer sales. Specialist returns skip the midnight they arrive.";
            _changePolicy.TooltipText = "Set repair methods and approval thresholds in Repairs";
            return;
        }
        bool dealerReview = (StockFilter)_filter.Selected == StockFilter.DealerReview;
        _changePolicy.TooltipText = SellingFilter ? "Automatic sales and price cuts are in Selling" : "New arrivals are set in Store policies (P)";
        if (SellingFilter && !dealerReview)
        {
            _arrivalsNote.Text = "Pick multiple used cars to change their automatic sale and price protections.";
            return;
        }
        if (dealerReview)
        {
            _arrivalsNote.Text = "Excluding a car can move the next eligible car into the preview.";
            return;
        }
        int min = sim.State.Rules.MinSaleCondition;
        string bar = min <= 0 ? "Every arrival goes on sale" : $"Arrivals below condition {min} are held off sale";
        _arrivalsNote.Text = bar + (sim.State.Rules.HoldKnownProblems ? ", and so are cars with known problems." : ".");
    }

    private static Button SmallGhost(string text, Action onPressed, string tooltip)
    {
        var button = UiTheme.Ghost(Ui.Button(text, onPressed, tooltip));
        button.AddThemeFontSizeOverride("font_size", 13);
        return button;
    }

    /// <summary>The panel under the list that acts on every picked car. Hidden until two or more are picked.</summary>
    private Control BuildBulk()
    {
        _bulkTitle = Ui.Label(string.Empty, UiTheme.Accent, 14);
        _bulkTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var clear = SmallGhost("Clear", () => PickWhere(_ => false), "Clear the picked cars");

        _bulkFix = UiTheme.Primary(Ui.Button(string.Empty, () => IssueBulk(ids => new SendCarsToReconCommand(ids))));
        _bulkMarkup = new NumberBox { MinValue = -99, MaxValue = 10_000, AllowGreater = true, Value = 8, Suffix = "%", SelectAllOnFocus = true, CustomMinimumSize = new Vector2(96, 0) };
        var bulkPrice = Ui.Button("Set prices", () => { _bulkMarkup.Apply(); IssueBulk(ids => new PriceCarsAtGuideCommand(ids, _bulkMarkup.Value / 100.0)); },
            "Set the picked cars' asking prices to the guide price plus this much. Around +8% leaves room for haggling.");

        _bulkMove = Ui.Button("Move cars", BeginParkingMove);
        _bulkOff = Ui.Button("Take off sale", () => IssueBulk(ids => new TakeCarsOffSaleCommand(ids)),
            "Nobody can buy them until you put them back. Porters move them to Off sale spaces where there's room.");
        _bulkOn = Ui.Button("Put on sale", () => IssueBulk(ids => new PutCarsOnSaleCommand(ids)),
            "Shoppers can buy them again. Porters move them to For sale spaces where there's room.");
        var actions = Ui.ActionsButton(position =>
        {
            var ids = PickedIds();
            if (ids.Count >= 2)
                CarActions.OpenMenu(_session, position, ids[0], ids, Close, showDetailsLink: false, source: "inventory");
        });

        _protect = Ui.Button("Protections ▾", OpenProtections);
        var column = Ui.Column(6,
            Ui.Row(8, _bulkTitle, _protect, actions, clear),
            Ui.Row(6, _bulkFix, _bulkMove),
            Ui.Row(6, _bulkOff, _bulkOn),
            Ui.Row(6, Ui.Label("Guide price +"), _bulkMarkup, bulkPrice));
        _bulk = Ui.Callout(column, UiTheme.Accent);
        _bulk.Visible = false;
        return _bulk;
    }

    /// <summary>Picks the matching cars in the current results.</summary>
    private void PickWhere(Func<Car, bool> match) => _pick.Set(_session.Sim.Cars.Values.Where(c => _visibleIds.Contains(c.Id) && match(c)).Select(c => c.Id));

    private List<int> PickedIds() => _pick.InListOrder(
        _pick.Picked.Where(id => _visibleIds.Contains(id) && _session.Sim.FindCar(id) is not null).Order(), id => id);

    private void BeginParkingMove()
    {
        var ids = PickedIds();
        if (MoveCarsCommand.CountMovable(_session.Sim, ids) == 0) return;

        _session.BeginParkingMove(ids);
        Close();
    }

    private void IssueBulk(Func<IReadOnlyList<int>, ISimCommand> make)
    {
        var ids = PickedIds();
        if (ids.Count == 0)
        {
            return;
        }

        _session.Issue(make(ids));
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void RefreshBulk(Simulation sim)
    {
        _pick.Picked.RemoveWhere(id => !_visibleIds.Contains(id) || sim.FindCar(id) is null);
        var cars = PickedIds().Select(id => sim.FindCar(id)!).ToList();
        _bulk.Visible = cars.Count >= 2;
        _comparison.Visible = _bulk.Visible;
        if (!_comparison.Visible) _shownSale = null;
        if (cars.Count < 2)
        {
            return;
        }

        static string Count(int n) => $"{n} car{(n == 1 ? string.Empty : "s")}";
        _bulkTitle.Text = $"{Count(cars.Count)} picked";
        var sale = sim.CompareDealerSale(cars.Select(c => c.Id));
        _shownSale = sale;
        _reviewSale.Visible = sale.Quotes.Count > 0;
        _comparisonText.Text = _reviewSale.Visible
            ? $"{Count(sale.Quotes.Count)} · Dealer offers {Ui.Money(sale.Proceeds)} · Gross {Ui.SignedMoney(sale.Gross)}\n"
              + $"Cash now {Ui.SignedMoney(sale.CashNow)} after {Ui.Money(sale.Payoff)} loan payoff.\n"
              + $"Hold for 7 days · {Ui.Money(sale.HoldingInterest)} interest and {Ui.Money(sale.ScheduledPrincipal)} principal due.\n"
              + $"Store cash after bills · Hold {Ui.Money(sale.CashIfHeld)} · Sell {Ui.Money(sale.CashIfSold)}."
              + (sale.Underwater > 0 ? $"\n{sale.Underwater} below loan balance." : "")
              + (sale.Excluded > 0 ? $"\n{sale.Excluded} excluded (unavailable or service vehicles)." : "")
            : "No eligible cars. Moving cars, shoppers' cars, off-site cars and service vehicles are excluded.";
        _comparisonText.TooltipText = "Assumes current rates and no other sales or purchases. Principal changes cash, not gross profit. Automatic sale protections do not block manual sales.";
        _protect.Visible = cars.Any(c => !c.IsFactoryNew && !c.IsServiceVehicle);

        int movable = MoveCarsCommand.CountMovable(sim, cars.Select(c => c.Id));
        int canOff = cars.Count(sim.CanTakeOffSale), canOn = cars.Count(sim.CanPutOnSale);
        _bulkOff.Visible = canOff > 0;
        _bulkOff.Text = $"Take {Count(canOff)} off sale";
        _bulkOn.Visible = canOn > 0;
        _bulkOn.Text = $"Put {Count(canOn)} on sale";
        _bulkMove.Text = $"Move {Count(movable)}";
        Ui.Allow(_bulkMove, movable == 0 ? "Wait until at least one of these cars is parked." : null,
            "Choose the first empty parking space on the lot. The cars use nearby empty spaces on that floor.");
        int canFix = cars.Count(c => CarActions.CanQueueRepairs(sim, c));
        string? noShop = !sim.CanRecon ? "You need a repair shop (a lift and a toolbox) and a mechanic." : null;
        string? noneFixable = canFix == 0 ? "None of these need the shop now: already done, already in it, moving, or waiting on parts or your OK." : null;
        _bulkFix.Text = $"Fix up {canFix}";
        Ui.Allow(_bulkFix, noShop ?? noneFixable,
            "Inspection, repairs under your shop policy, and a detail, one car after another. Cars already in the shop or with nothing left to do are skipped. "
            + "Cars are off sale while they wait and go back on sale when the work is done.");
    }

    private void OnItemSelected()
    {
        if (!_suppressSelect && _tree.GetSelected() is { } item)
        {
            int id = (int)item.GetMetadata(0).AsInt64();
            _fallbackId = id;
            _session.SelectCar(id);
        }
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!Visible || Minimized || !IsFrontmost() || input is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: true } chord) return;
        if (_midnight.Visible)
        {
            if (chord.PhysicalKeycode != Key.A) return;
            Ui.TableSelection(_checks).Set(_checkRows.Select(r => r.Id.ToString()));
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_dealerPage.Visible)
        {
            if (chord.PhysicalKeycode != Key.A) return;
            PickOffers(_ => true);
            GetViewport().SetInputAsHandled();
            return;
        }
        if (chord.PhysicalKeycode == Key.A)
        {
            PickWhere(_ => true);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (chord.PhysicalKeycode != Key.F) return;
        _search.GrabFocus();
        _search.SelectAll();
        GetViewport().SetInputAsHandled();
    }

    private void OpenProtections()
    {
        var sim = _session.Sim;
        var used = PickedIds().Select(sim.FindCar).OfType<Car>().Where(c => !c.IsFactoryNew && !c.IsServiceVehicle).ToArray();
        if (used.Length == 0) return;
        var menu = new List<ContextOption>();
        void Add(string action, bool? cuts, bool? sales)
        {
            var ids = used.Where(c => (cuts.HasValue && c.SkipMarkdowns != cuts) || (sales.HasValue && c.SkipAutoWholesale != sales))
                .Select(c => c.Id).ToArray();
            if (ids.Length == 0) return;
            string label = $"{action} · {ids.Length}";
            menu.Add(new(label, () =>
            {
                if (_session.Sim != sim) return;
                _session.Issue(new SetStockProtectionCommand(ids, cuts, sales));
                sim.ProcessCommands();
                Refresh();
            }, Confirmation: cuts == false || sales == false
                ? $"{action} for {ids.Length} used cars? Enabled policies may act at the next midnight." : null));
        }
        Add("Skip automatic price cuts", true, null);
        Add("Exclude from automatic dealer sales", null, true);
        Add("Protect from both", true, true);
        Add("Allow automatic price cuts", false, null);
        Add("Allow automatic dealer sales", null, false);
        Add("Remove both protections", false, false);
        _session.ShowContextMenu(_protect.GetGlobalRect().Position + new Vector2(0, _protect.Size.Y), menu);
    }

    private void ApplyFilters()
    {
        _signature = string.Empty;
        Refresh();
    }

    private void ResetFilters()
    {
        _search.Text = string.Empty;
        _filter.Select((int)StockFilter.All);
    }

    private void RevealSelectedCar()
    {
        var sim = _session.Sim;
        if (sim.FindCar(_session.SelectedCarId) is not { } car) return;
        if (!Matches(sim, car, CarDetails.Advise(sim, _session.Content, car).Color, SearchTerms())) ResetFilters();
        Refresh();
        Ui.RevealListRow(_tree, car.Id);
    }

    private string[] SearchTerms() => _search.Text.Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private bool Matches(Simulation sim, Car car, Color advice, string[] terms)
    {
        bool inFilter = (StockFilter)_filter.Selected switch
        {
            StockFilter.Attention => Urgency(advice) <= 1,
            StockFilter.Display => sim.IsForSale(car),
            StockFilter.OffSale => car.HeldOffSale || car.Status == CarStatus.OnStall && !sim.IsForSale(car),
            StockFilter.Shop => car.Status is CarStatus.InRecon or CarStatus.Sublet || sim.IsAwaitingRepair(car),
            StockFilter.Approval => car.ActiveReconPlan?.AwaitingApproval == true,
            StockFilter.Parts => car.ActiveReconPlan is not null && car.WaitingForPartsUntilDay > 0,
            StockFilter.Parking => car.Status == CarStatus.AwaitingStall,
            StockFilter.Away => car.Status is CarStatus.Consigned or CarStatus.Sublet or CarStatus.OnTestDrive,
            StockFilter.Aging => !car.IsServiceVehicle && car.DaysInStock(sim.Today) >= _session.Content.Balance.Inventory.AgedCarDays,
            StockFilter.Service => car.IsServiceVehicle,
            StockFilter.DealerReview => _dealerIds.Contains(car.Id),
            StockFilter.MarkdownReview => _cuts.ContainsKey(car.Id),
            StockFilter.Protected => car.SkipAutoWholesale || car.SkipMarkdowns,
            StockFilter.Paydowns => sim.UpcomingPaydownDay(car).HasValue,
            _ => true,
        };
        return inFilter && CarActions.Matches(_session, car, terms);
    }

    /// <summary>The car on the right: the one selected on the lot or in the list, else the top of the list.</summary>
    private int ShownCarId => _visibleIds.Contains(_session.SelectedCarId) ? _session.SelectedCarId : _fallbackId;

    /// <summary>Cars that need the player first, then ones that are waiting, then ready ones.</summary>
    private static int Urgency(Color color) =>
        color == UiTheme.Negative ? 0 : color == UiTheme.Accent ? 1 : color == UiTheme.Positive ? 2 : 3;

    protected override void Refresh()
    {
        if (_dealerPage.Visible) { RefreshDealerBreakdown(); return; }
        if (_midnight.Visible) { RefreshMidnight(); return; }
        var sim = _session.Sim;
        RefreshArrivals(sim);
        bool showChecks = _columns.Slot("Dealer check") >= 0 || _columns.Slot("Cut check") >= 0;
        var reviews = showChecks ? sim.ReviewStock() : null;
        bool reviewChanged = reviews is not null && (_stockReviews is null || reviews.Count != _stockReviews.Count ||
            reviews.Any(pair => !_stockReviews.TryGetValue(pair.Key, out var previous) || previous != pair.Value));
        _stockReviews = reviews;
        bool dealerReview = (StockFilter)_filter.Selected == StockFilter.DealerReview;
        if (dealerReview) _dealerIds = sim.PreviewDealerSales().Select(s => s.CarId).ToHashSet();
        bool cutReview = (StockFilter)_filter.Selected == StockFilter.MarkdownReview;
        if (cutReview || _columns.Slot("Price cut") >= 0) _cuts = sim.PreviewPriceCuts();
        else if (_cuts.Count != 0) _cuts = new Dictionary<int, long>();
        var content = _session.Content;
        var stock = sim.Cars.Values
            .Select(c => (Car: c, Advice: CarDetails.Advise(sim, content, c)))
            .ToList();
        var terms = SearchTerms();
        var cars = stock.Where(c => Matches(sim, c.Car, c.Advice.Color, terms)).ToList();
        _visibleIds = cars.Select(c => c.Car.Id).ToHashSet();
        bool paydowns = (StockFilter)_filter.Selected == StockFilter.Paydowns;
        _fleetPricing.Visible = !SellingFilter && !RepairFilter && !paydowns && cars.Count == stock.Count;
        int needYou = cars.Count(c => Urgency(c.Advice.Color) <= 1);
        string shownCount = cars.Count == stock.Count ? $"{cars.Count} car{(cars.Count == 1 ? string.Empty : "s")}" : $"{cars.Count} of {stock.Count} cars";
        _summary.Text = stock.Count == 0
            ? "No cars yet. Click Auction at the bottom to buy some."
            : $"{shownCount}. "
              + (needYou == 0 ? "None need you right now. " : $"{needYou} need{(needYou == 1 ? "s" : string.Empty)} something from you. ")
              + $"You owe {Ui.Money(sim.Ledger.FloorplanBalance)} on the car loan.";
        if (dealerReview)
            _summary.Text = $"{shownCount} · Automatic dealer sales {(sim.State.Rules.AutoWholesale.Enabled ? "on" : "off")} · Next midnight at current offers.";
        if (RepairFilter)
            _summary.Text = $"{shownCount} · {cars.Count(c => c.Car.ActiveReconPlan?.AwaitingApproval == true)} need approval · {cars.Count(c => c.Car.WaitingForPartsUntilDay > 0)} waiting for parts · {cars.Count(c => c.Car.Status == CarStatus.Sublet)} at a specialist";
        if (cutReview)
            _summary.Text = $"{shownCount} · Automatic price cuts {(sim.State.Rules.Markdowns.Enabled ? "on" : "off")} · {Ui.Money(cars.Sum(c => _cuts[c.Car.Id]))} in potential cuts next midnight.";
        if ((StockFilter)_filter.Selected == StockFilter.Aging)
            _summary.Text = $"{shownCount} · At least {content.Balance.Inventory.AgedCarDays} days on the lot · {Ui.Money(cars.Sum(c => sim.NextWeekCarLoan(c.Car).Interest))} projected interest over 7 days.";
        if (paydowns)
            _summary.Text = $"{shownCount} · Next 7 days if held · {Ui.Money(cars.Sum(c => sim.NextWeekCarLoan(c.Car).Paydown))} principal due · {Ui.Money(cars.Sum(c => sim.NextWeekCarLoan(c.Car).Interest))} interest.";

        if (!_visibleIds.Contains(_fallbackId)) _fallbackId = 0;

        // Rebuilding the list resets its scroll position, so only do it when something shown has changed.
        // The shown car is selected in place (not by rebuilding), so clicking a car low in the list keeps the scroll.
        string signature = string.Join(';', cars.Select(c => $"{c.Car.Id},{c.Car.StickerPrice},{c.Car.TotalInvested},{c.Car.FloorplanOwed},{c.Car.TitleBrand},{c.Advice.Tag},{c.Car.SkipAutoWholesale},{c.Car.SkipMarkdowns},{_cuts.GetValueOrDefault(c.Car.Id)}"))
            + $"|{sim.Today}|{sim.NextBillingDay}|{sim.Ledger.CreditScore}|{sim.Market.PrimeRate}|{sim.State.Rules.FreezeMarket}|{_columns.Signature}";
        if (showChecks) signature += $"|{sim.State.Rules.AutoWholesale}|{sim.State.Rules.Markdowns}";
        if (_columns.Shown("Staff minimum")) signature += $"|{sim.StaffDiscountRate}|{sim.State.Rules.Markdowns}";
        if (reviewChanged || signature != _signature)
        {
            var position = _signature.Length > 0 ? Ui.CaptureListPosition(_tree) : default;
            _signature = signature;
            RebuildList(cars);
            Ui.RestoreListPosition(_tree, position);
        }

        SelectShown();
        if (!_devPicked && OS.GetCmdlineUserArgs().Contains("--pick-cars") && cars.Count > 0)
        {
            _devPicked = true;
            PickWhere(_ => true);
        }
        RefreshBulk(sim);
        _details.CarId = ShownCarId;
        bool shown = _details.Refresh();
        _details.Visible = shown;
        _empty.Visible = !shown;
        _empty.Text = stock.Count == 0
            ? "Your cars show up here once you buy them. Each one tells you what it needs next."
            : dealerReview ? "No matching cars qualify for the next dealer sale. Check the limits under Store policies → Selling."
            : cutReview ? "No matching cars qualify for the next price cut. Check the schedule under Store policies → Selling."
            : paydowns ? "No matching cars have principal due in the next seven days."
            : "No cars match your search and filter.";
    }

    private void RebuildList(List<(Car Car, (string Tag, string Text, Color Color) Advice)> cars)
    {
        var sim = _session.Sim;
        // The list's own order: most urgent first. The column titles re-sort it on top of this.
        var list = cars.OrderBy(c => Urgency(c.Advice.Color)).ThenByDescending(c => c.Car.DaysInStock(sim.Today)).ToList();
        bool paydowns = (StockFilter)_filter.Selected == StockFilter.Paydowns;
        if (paydowns) list = list.OrderBy(c => sim.UpcomingPaydownDay(c.Car)).ToList();
        if (_fallbackId == 0 && list.Count > 0)
        {
            _fallbackId = list[0].Car.Id;
        }

        int shownId = ShownCarId;
        _suppressSelect = true;
        _tree.Clear();
        var root = _tree.CreateItem();
        foreach (var (car, advice) in list)
        {
            var item = _tree.CreateItem(root);
            long margin = car.StickerPrice - car.TotalInvested;
            int days = car.DaysInStock(sim.Today);
            var name = sim.Describe(car);
            _columns.Set(item, "Car", Ui.ShortCarName(name, car.Year, car.IsFactoryNew), tip: name);
            item.SetMetadata(0, car.Id);
            _columns.Set(item, "Asking", car.IsServiceVehicle ? "Service" : Ui.Money(car.StickerPrice));
            if (_columns.Shown("Staff minimum"))
            {
                long floor = sim.StaffPriceFloor(car);
                _columns.Set(item, "Staff minimum", car.IsServiceVehicle ? "—" : Ui.Money(floor),
                    tip: car.IsServiceVehicle ? "Service vehicle" : $"Maximum discount {Ui.Money(car.StickerPrice - floor)} · gross {Ui.SignedMoney(floor - car.TotalInvested)} before trade allowance.",
                    sortValue: floor);
            }
            _columns.Set(item, "Profit", car.IsServiceVehicle ? "—" : Ui.SignedMoney(margin), car.IsServiceVehicle ? UiTheme.Muted : margin >= 0 ? UiTheme.Positive : UiTheme.Negative);
            _columns.Set(item, "Condition", car.Condition.ToString(), UiTheme.Rate(car.Condition / 100.0), $"{car.Condition}/100 ({CarDetails.ConditionWord(car.Condition)})");
            _columns.Set(item, "Next step", advice.Tag, advice.Color, advice.Text, Urgency(advice.Color) * 100_000 - days);
            string protection = car.IsFactoryNew || car.IsServiceVehicle ? "—" : car.SkipMarkdowns
                ? car.SkipAutoWholesale ? "Both" : "Price cuts" : car.SkipAutoWholesale ? "Dealer sales" : "None";
            long cut = _cuts.GetValueOrDefault(car.Id);
            _columns.Set(item, "Protection", protection);
            if (_stockReviews is not null)
            {
                var review = _stockReviews[car.Id];
                var sale = StockReviewText.Describe(sim, car, review.Dealer, dealer: true);
                var markdown = StockReviewText.Describe(sim, car, review.Markdown, dealer: false);
                _columns.Set(item, "Dealer check", sale.Cell, sale.Scheduled ? UiTheme.Accent : UiTheme.Muted, sale.Detail);
                _columns.Set(item, "Cut check", markdown.Cell, markdown.Scheduled ? UiTheme.Accent : UiTheme.Muted, markdown.Detail);
            }
            _columns.Set(item, "Price cut", cut > 0 ? Ui.Money(cut) : "—", sortValue: cut);
            if ((StockFilter)_filter.Selected == StockFilter.MarkdownReview)
                _columns.Set(item, "Next step", $"−{Ui.Money(cut)}", UiTheme.Accent, $"Projected asking price {Ui.Money(car.StickerPrice - cut)}", cut);
            else if ((StockFilter)_filter.Selected == StockFilter.Protected)
                _columns.Set(item, "Next step", $"Skip {protection.ToLowerInvariant()}", UiTheme.Accent, $"Protected from {protection.ToLowerInvariant()}", protection);
            _columns.Set(item, "Miles", car.DisplayedMileage.ToString("N0", Ui.Culture), null, null, car.DisplayedMileage);
            _columns.Set(item, "Days", days.ToString(), days >= _session.Content.Balance.Inventory.AgedCarDays ? UiTheme.Negative : null, null, days);
            if (_columns.Slot("Dealer offer") >= 0 || _columns.Slot("Dealer gross") >= 0 || _columns.Slot("Cash released") >= 0)
            {
                long offer = sim.Guide.Wholesale(car);
                long gross = offer - car.TotalInvested;
                long cash = offer - car.FloorplanOwed;
                _columns.Set(item, "Dealer offer", Ui.Money(offer), sortValue: offer);
                _columns.Set(item, "Dealer gross", Ui.SignedMoney(gross), gross < 0 ? UiTheme.Negative : UiTheme.Positive, sortValue: gross);
                _columns.Set(item, "Cash released", Ui.SignedMoney(cash), sortValue: cash);
            }
            if (paydowns || _columns.Slot("7d interest") >= 0 || _columns.Slot("Principal due") >= 0 || _columns.Slot("Due date") >= 0)
            {
                var bill = sim.NextWeekCarLoan(car);
                int? due = sim.UpcomingPaydownDay(car);
                var date = sim.Calendar.DateOf(due ?? sim.Today);
                string when = due.HasValue ? $"{date.ShortMonthName} {date.DayOfMonth}" : "—";
                _columns.Set(item, "Principal due", due.HasValue ? Ui.Money(bill.Paydown) : "—", sortValue: bill.Paydown);
                _columns.Set(item, "Due date", when, sortValue: due ?? int.MaxValue);
                if (paydowns) _columns.Set(item, "Next step", $"{when} · {Ui.Money(bill.Paydown)}", UiTheme.Accent,
                    $"Principal due at midnight. Seven-day interest {Ui.Money(bill.Interest)}.", due ?? int.MaxValue);
                _columns.Set(item, "7d interest", Ui.Money(bill.Interest), tip: $"Also due in principal payments · {Ui.Money(bill.Paydown)}", sortValue: bill.Interest);
            }
            _columns.Set(item, "Cost", Ui.Money(car.TotalInvested));
            _columns.Set(item, "Worth", Ui.Money(sim.Guide.Retail(car)));
            _columns.Set(item, "Buyers", _session.Content.Segments.TryGet(sim.Guide.SegmentIdFor(car), out var segment) ? segment.Name : "-");
            _columns.Set(item, "Body", _session.Content.BodyTypes.TryGet(sim.GetModelInfo(car.ModelId).BodyType, out var body) ? body.Name : "-");
            _columns.Set(item, "VIN", string.IsNullOrEmpty(car.Vin) ? "—" : car.Vin);
            _columns.Set(item, "Title", string.IsNullOrEmpty(car.TitleBrand) ? "Clean" : car.TitleBrand,
                car.HasReportedIncidents ? UiTheme.Negative : UiTheme.Positive);
            if (car.Id == shownId)
            {
                item.Select(0);
            }
        }

        _suppressSelect = false;
        _pick.Paint();
    }

    /// <summary>Keeps the list's highlighted row on the car shown on the right (it can change from a lot click).</summary>
    private void SelectShown()
    {
        int shownId = ShownCarId;
        if (_tree.GetSelected() is { } selected && (int)selected.GetMetadata(0).AsInt64() == shownId)
        {
            return;
        }

        _suppressSelect = true;
        for (var row = _tree.GetRoot()?.GetFirstChild(); row is not null; row = row.GetNext())
        {
            if ((int)row.GetMetadata(0).AsInt64() == shownId)
            {
                row.Select(0);
                break;
            }
        }

        _suppressSelect = false;
    }
}
