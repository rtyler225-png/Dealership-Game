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
    private static readonly string[] Columns = ["Car", "Asking", "Profit", "Next step"];
    private static readonly string[] Filters = ["All stock", "Needs attention", "On sale", "In the shop", "Waiting for parking", "Away from the lot", "Long time in stock", "Off sale"];
    private enum StockFilter { All, Attention, Display, Shop, Parking, Away, Aging, OffSale }

    private GameSession _session = null!;
    private Tree _tree = null!;
    private LineEdit _search = null!;
    private OptionButton _filter = null!;
    private ScrollContainer _detailScroll = null!;
    private Label _summary = null!;
    private Button _factory = null!;
    private Control _fleetPricing = null!;
    private CarDetails _details = null!;
    private Label _empty = null!;
    private SpinBox _markup = null!;
    private OptionButton _standard = null!;
    private OptionButton _problems = null!;
    private int _sortColumn = 3;
    private bool _sortDescending;
    private bool _suppressSelect;
    private string _signature = string.Empty;
    private HashSet<int> _visibleIds = [];

    // Bulk actions: the picked cars (Shift/Ctrl-click), and the buttons that act on all of them.
    private MultiPick _pick = null!;
    private bool _devPicked;
    private PanelContainer _bulk = null!;
    private Label _bulkTitle = null!;
    private Button _bulkFix = null!, _bulkMove = null!, _bulkOff = null!, _bulkOn = null!;
    private SpinBox _bulkMarkup = null!;

    /// <summary>The car shown when nothing on the lot is selected: the top of the list.</summary>
    private int _fallbackId;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Your cars", new Vector2(1010, 0));

        _summary = Ui.Label(string.Empty, UiTheme.Muted);
        _factory = Ui.Button("Order factory-new cars", () => _session.ShowWindow("factory"));
        Body.AddChild(Ui.Row(12, _summary, _factory));

        _search = new LineEdit
        {
            PlaceholderText = "Find a car",
            ClearButtonEnabled = true,
            TooltipText = "Search by year, maker, model, trim or body style (Ctrl+F).",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _search.TextChanged += _ => ApplyFilters();
        _search.TextSubmitted += _ => _search.ReleaseFocus();
        _filter = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (string name in Filters) _filter.AddItem(name);
        _filter.Select((int)StockFilter.All);
        _filter.ItemSelected += _ => ApplyFilters();

        _tree = Ui.List(Columns, [262, 76, 76, 140], new Vector2(590, 300), sortable: false);
        _tree.ColumnTitleClicked += (column, _) => SortBy((int)column);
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

        _markup = new SpinBox { MinValue = -20, MaxValue = 50, Step = 1, Value = 8, Suffix = "%", CustomMinimumSize = new Vector2(90, 0) };
        var pricing = Ui.Section("Price all your cars at once", false, out var pricingBody,
            "Set every asking price to the guide price plus a markup");
        _fleetPricing = pricing;
        pricingBody.AddChild(Ui.Row(8,
            Ui.Label("Guide price +"),
            _markup,
            Ui.Button("Apply to every car", () => _session.Issue(new PriceAllAtGuideCommand(_markup.Value / 100.0)),
                "Set every asking price to the guide price plus this much. Around +8% leaves room for haggling.")));
        var left = Ui.Column(6, Ui.Row(6, _search, _filter), picks, _tree, BuildBulk(), pricing, BuildArrivals());

        _details = new CarDetails();
        _details.Bind(session, showName: true);
        _empty = Ui.Text(string.Empty, CarDetails.Width, UiTheme.Muted);
        var right = Ui.Column(0, _empty, _details);

        Body.AddChild(Ui.ListAndDetails(left, right, CarDetails.Width + 22, 540, out _detailScroll));
        session.SimulationReplaced += () =>
        {
            _signature = string.Empty;
            _fallbackId = 0;
            _visibleIds.Clear();
            ResetFilters();
            _pick.Set([]);
        };
        session.WindowShowRequested += name =>
        {
            if (name == "inventory") RevealSelectedCar();
        };
        session.SelectionChanged += () =>
        {
            if (Visible && !Minimized && !_suppressSelect && !_visibleIds.Contains(session.SelectedCarId)) RevealSelectedCar();
        };
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        int carId = sourceRow ?? ShownCarId;
        int sort = _sortColumn;
        bool descending = _sortDescending;
        string search = _search.Text;
        int filter = _filter.Selected;
        int[] picked = PickedIds().ToArray();
        float listScroll = _tree.GetScroll().Y;
        int detailScroll = _detailScroll.ScrollVertical;
        return () =>
        {
            _sortColumn = sort;
            _sortDescending = descending;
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
        };
    }

    private bool NotFixedUp(Car car)
    {
        string tag = CarDetails.Advise(_session.Sim, _session.Content, car).Tag;
        return tag == "Fix it up" || tag == "Below standard" && !car.ReconInspected && CarActions.CanQueueRepairs(_session.Sim, car);
    }

    /// <summary>The conditions the owner can set as the bar for new arrivals, worst first.</summary>
    private static readonly (int Min, string Label)[] Standards =
        [(0, "Any condition"), (30, "Rough or better"), (50, "Fair or better"), (70, "Good or better"), (85, "Excellent only")];

    private Control BuildArrivals()
    {
        var section = Ui.Section("New arrivals", false, out var body,
            "Choose which cars go straight on sale when they arrive");
        _standard = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var (min, label) in Standards) _standard.AddItem(min == 0 ? label : $"{label} ({min}+)");
        _standard.ItemSelected += _ => SetStandard();
        _problems = new OptionButton { FocusMode = FocusModeEnum.None };
        _problems.AddItem("Sell cars with known problems");
        _problems.AddItem("Hold cars with known problems");
        _problems.ItemSelected += _ => SetStandard();
        body.AddChild(Ui.Row(8, Ui.Label("Put on sale if"), _standard, _problems));
        body.AddChild(Ui.Text("Cars below this are held off sale when they arrive. They go on sale by themselves once repairs "
            + "bring them up to it, or put them on sale yourself. Factory-new cars always go on sale.", 560, UiTheme.Muted, 13));
        return section;
    }

    private void SetStandard() => _session.Issue(new SetArrivalStandardCommand(Standards[_standard.Selected].Min, _problems.Selected == 1));

    private void RefreshArrivals(Simulation sim)
    {
        int shown = Array.FindLastIndex(Standards, s => s.Min <= sim.State.Rules.MinSaleCondition);
        if (!_standard.GetPopup().Visible) _standard.Select(Math.Max(0, shown));
        if (!_problems.GetPopup().Visible) _problems.Select(sim.State.Rules.HoldKnownProblems ? 1 : 0);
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
        _bulkMarkup = new SpinBox { MinValue = -20, MaxValue = 50, Step = 1, Value = 8, Suffix = "%", CustomMinimumSize = new Vector2(90, 0) };
        var bulkPrice = Ui.Button("Set prices", () => IssueBulk(ids => new PriceCarsAtGuideCommand(ids, _bulkMarkup.Value / 100.0)),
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

        var column = Ui.Column(6,
            Ui.Row(8, _bulkTitle, actions, clear),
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
        if (cars.Count < 2)
        {
            return;
        }

        static string Count(int n) => $"{n} car{(n == 1 ? string.Empty : "s")}";
        _bulkTitle.Text = $"{Count(cars.Count)} picked";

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

    private void SortBy(int column)
    {
        _sortDescending = column == _sortColumn ? !_sortDescending : column is 1 or 2;
        _sortColumn = column;
        _signature = string.Empty;
        Refresh();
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
            StockFilter.Shop => car.Status is CarStatus.InRecon or CarStatus.Sublet || _session.Sim.State.ReconQueue.Contains(car.Id),
            StockFilter.Parking => car.Status == CarStatus.AwaitingStall,
            StockFilter.Away => car.Status is CarStatus.Consigned or CarStatus.Sublet or CarStatus.OnTestDrive,
            StockFilter.Aging => car.DaysInStock(sim.Today) >= _session.Content.Balance.Inventory.AgedCarDays,
            _ => true,
        };
        if (!inFilter || terms.Length == 0) return inFilter;
        string body = sim.GetModelInfo(car.ModelId).BodyType;
        string bodyName = _session.Content.BodyTypes.TryGet(body, out var type) ? type.Name : body;
        string name = $"{sim.Describe(car)} {bodyName}";
        return terms.All(term => name.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The car on the right: the one selected on the lot or in the list, else the top of the list.</summary>
    private int ShownCarId => _visibleIds.Contains(_session.SelectedCarId) ? _session.SelectedCarId : _fallbackId;

    /// <summary>Cars that need the player first, then ones that are waiting, then ready ones.</summary>
    private static int Urgency(Color color) =>
        color == UiTheme.Negative ? 0 : color == UiTheme.Accent ? 1 : color == UiTheme.Positive ? 2 : 3;

    protected override void Refresh()
    {
        var sim = _session.Sim;
        RefreshArrivals(sim);
        _factory.Visible = sim.CanOrderNewCars;
        var content = _session.Content;
        var stock = sim.Cars.Values
            .Select(c => (Car: c, Advice: CarDetails.Advise(sim, content, c)))
            .ToList();
        var terms = SearchTerms();
        var cars = stock.Where(c => Matches(sim, c.Car, c.Advice.Color, terms)).ToList();
        _visibleIds = cars.Select(c => c.Car.Id).ToHashSet();
        _fleetPricing.Visible = cars.Count == stock.Count;
        int needYou = cars.Count(c => Urgency(c.Advice.Color) <= 1);
        string shownCount = cars.Count == stock.Count ? $"{cars.Count} car{(cars.Count == 1 ? string.Empty : "s")}" : $"{cars.Count} of {stock.Count} cars";
        _summary.Text = stock.Count == 0
            ? "No cars yet. Click Auction at the bottom to buy some."
            : $"{shownCount}. "
              + (needYou == 0 ? "None need you right now. " : $"{needYou} need{(needYou == 1 ? "s" : string.Empty)} something from you. ")
              + $"You owe {Ui.Money(sim.Ledger.FloorplanBalance)} on the car loan.";

        if (!_visibleIds.Contains(_fallbackId)) _fallbackId = 0;

        // Rebuilding the list resets its scroll position, so only do it when something shown has changed.
        // The shown car is selected in place (not by rebuilding), so clicking a car low in the list keeps the scroll.
        string signature = string.Join(';', cars.Select(c => $"{c.Car.Id},{c.Car.StickerPrice},{c.Car.TotalInvested},{c.Advice.Tag}"))
            + $"|{_sortColumn}{_sortDescending}";
        if (signature != _signature)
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
            : "No cars match your search and filter.";
    }

    private void RebuildList(List<(Car Car, (string Tag, string Text, Color Color) Advice)> cars)
    {
        var sim = _session.Sim;
        IEnumerable<(Car Car, (string Tag, string Text, Color Color) Advice)> sorted = _sortColumn switch
        {
            0 => cars.OrderBy(c => sim.Describe(c.Car)),
            1 => cars.OrderBy(c => c.Car.StickerPrice),
            2 => cars.OrderBy(c => c.Car.StickerPrice - c.Car.TotalInvested),
            _ => cars.OrderBy(c => Urgency(c.Advice.Color)).ThenByDescending(c => c.Car.DaysInStock(sim.Today)),
        };
        if (_sortDescending)
        {
            sorted = sorted.Reverse();
        }

        var list = sorted.ToList();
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
            item.SetText(0, Ui.ShortCarName(sim.Describe(car), car.Year, car.IsFactoryNew));
            item.SetTooltipText(0, sim.Describe(car));
            item.SetMetadata(0, car.Id);
            item.SetText(1, Ui.Money(car.StickerPrice));
            item.SetText(2, Ui.SignedMoney(margin));
            item.SetCustomColor(2, margin >= 0 ? UiTheme.Positive : UiTheme.Negative);
            item.SetText(3, advice.Tag);
            item.SetCustomColor(3, advice.Color);
            item.SetTooltipText(3, advice.Text);
            if (car.Id == shownId)
            {
                item.Select(0);
            }
        }

        _suppressSelect = false;
        // Column 3's own order is most urgent first, which is how the list opens.
        for (int i = 0; i < Columns.Length; i++)
            _tree.SetColumnTitle(i, Columns[i] + (i == _sortColumn && (i != 3 || _sortDescending) ? _sortDescending ? " ▼" : " ▲" : ""));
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
