using DealershipTycoon.Game.Core;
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

    private GameSession _session = null!;
    private Tree _tree = null!;
    private Label _summary = null!;
    private Button _factory = null!;
    private CarDetails _details = null!;
    private Label _empty = null!;
    private SpinBox _markup = null!;
    private int _sortColumn = 3;
    private bool _sortDescending;
    private bool _suppressSelect;
    private string _signature = string.Empty;

    // Bulk actions: the picked cars (Shift/Ctrl-click), and the buttons that act on all of them.
    private MultiPick _pick = null!;
    private string _sellArmed = string.Empty;
    private bool _devPicked;
    private PanelContainer _bulk = null!;
    private Label _bulkTitle = null!;
    private Button _bulkFix = null!, _bulkFull = null!, _bulkApprove = null!, _bulkPrice = null!, _bulkAuction = null!, _bulkSell = null!,
        _bulkJump = null!, _bulkTakeBack = null!, _bulkWarranty = null!, _bulkAsIs = null!, _bulkMove = null!;
    private SpinBox _bulkMarkup = null!;

    /// <summary>The car shown when nothing on the lot is selected: the top of the list.</summary>
    private int _fallbackId;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Your cars", new Vector2(940, 0));

        _summary = Ui.Label(string.Empty, UiTheme.Muted);
        _factory = Ui.Button("Order factory-new cars", () => _session.ShowWindow("factory"));
        Body.AddChild(Ui.Row(12, _summary, _factory));

        _tree = Ui.List(Columns, [215, 72, 72, 120], new Vector2(520, 300));
        _tree.ColumnTitleClicked += (column, _) => SortBy((int)column);
        _tree.ItemSelected += OnItemSelected;
        _pick = new MultiPick(_tree, id => _session.Sim.FindCar(id) is not null);
        Ui.OnRowContextClick(_tree, (id, position) =>
            CarActions.OpenMenu(_session, position, id, _pick.Picked.Contains(id) ? PickedIds() : [id], Close));
        _pick.Changed += () =>
        {
            _sellArmed = string.Empty;
            RefreshBulk(_session.Sim);
        };

        var picks = Ui.Row(6,
            Ui.Label("Shift- or Ctrl-click to pick several cars. Pick:", UiTheme.Muted, 13),
            SmallGhost("All", () => PickWhere(_ => true), "Pick every car"),
            SmallGhost("Not fixed up", () => PickWhere(c => CarDetails.Advise(_session.Sim, _session.Content, c).Tag == "Fix it up"),
                "Pick the cars your mechanic hasn't been over yet"),
            SmallGhost("None", () => PickWhere(_ => false), "Clear the picked cars"));

        _markup = new SpinBox { MinValue = -20, MaxValue = 50, Step = 1, Value = 8, Suffix = "%", CustomMinimumSize = new Vector2(90, 0) };
        var pricing = Ui.Section("Price all your cars at once", false, out var pricingBody,
            "Set every asking price to the guide price plus a markup");
        pricingBody.AddChild(Ui.Row(8,
            Ui.Label("Guide price +"),
            _markup,
            Ui.Button("Apply to every car", () => _session.Issue(new PriceAllAtGuideCommand(_markup.Value / 100.0)),
                "Set every asking price to the guide price plus this much. Around +8% leaves room for haggling.")));
        var left = Ui.Column(6, picks, _tree, BuildBulk(), pricing);

        _details = new CarDetails();
        _details.Bind(session, showName: true);
        _empty = Ui.Text(string.Empty, CarDetails.Width, UiTheme.Muted);
        var right = Ui.Column(0, _empty, _details);

        Body.AddChild(Ui.ListAndDetails(left, right, CarDetails.Width + 22, 540));
        session.SimulationReplaced += () => { _pick.Set([]); _sellArmed = string.Empty; };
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
        _bulkFull = Ui.Button(string.Empty, () => IssueBulk(ids => new SendCarsToReconCommand(ids, DeepTeardown: true)));
        _bulkApprove = Ui.Button(string.Empty, () => IssueBulk(ids => new ApproveReconPlansCommand(ids)));

        _bulkMarkup = new SpinBox { MinValue = -20, MaxValue = 50, Step = 1, Value = 8, Suffix = "%", CustomMinimumSize = new Vector2(90, 0) };
        _bulkPrice = Ui.Button("Set prices", () => IssueBulk(ids => new PriceCarsAtGuideCommand(ids, _bulkMarkup.Value / 100.0)),
            "Set the picked cars' asking prices to the guide price plus this much. Around +8% leaves room for haggling.");

        _bulkAuction = Ui.Button(string.Empty, () => IssueBulk(ids => new ConsignCarsCommand(ids)));
        _bulkSell = Ui.Button(string.Empty, SellPicked);
        _bulkJump = Ui.Button(string.Empty, () => IssueBulk(ids => new JumpStartCarsCommand(ids)));
        _bulkWarranty = Ui.Button(string.Empty, () => IssueBulk(ids => new SetBuyersGuidesCommand(ids, BuyersGuide.Warranty30)));
        _bulkAsIs = Ui.Button(string.Empty, () => IssueBulk(ids => new SetBuyersGuidesCommand(ids, BuyersGuide.AsIs)));
        _bulkTakeBack = Ui.Button(string.Empty, () => IssueBulk(ids => new WithdrawConsignmentsCommand(ids)));
        _bulkMove = Ui.Button("Move cars", BeginParkingMove);

        var column = Ui.Column(6,
            Ui.Row(8, _bulkTitle, clear),
            Ui.Row(6, _bulkFix, _bulkFull, _bulkApprove),
            Ui.Row(6, Ui.Label("Guide price +"), _bulkMarkup, _bulkPrice),
            Ui.Row(6, Ui.Term("Buyers Guide"), _bulkWarranty, _bulkAsIs),
            Ui.Row(6, _bulkAuction, _bulkSell),
            Ui.Row(6, _bulkMove, _bulkJump, _bulkTakeBack));
        _bulk = Ui.Callout(column, UiTheme.Accent);
        _bulk.Visible = false;
        return _bulk;
    }

    /// <summary>Picks exactly the cars that match.</summary>
    private void PickWhere(Func<Car, bool> match) => _pick.Set(_session.Sim.Cars.Values.Where(match).Select(c => c.Id));

    private List<int> PickedIds() => _pick.Picked.Where(id => _session.Sim.FindCar(id) is not null).Order().ToList();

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
        _sellArmed = string.Empty;
        Refresh();
    }

    /// <summary>Selling to dealers can't be undone, so the first click asks and the second one sells.</summary>
    private void SellPicked()
    {
        string key = string.Join(',', PickedIds());
        if (_sellArmed != key)
        {
            _sellArmed = key;
            Refresh();
            return;
        }

        IssueBulk(ids => new WholesaleCarsCommand(ids));
    }

    private void RefreshBulk(DealershipTycoon.Sim.Simulation sim)
    {
        _pick.Picked.RemoveWhere(id => sim.FindCar(id) is null);
        var cars = PickedIds().Select(id => sim.FindCar(id)!).ToList();
        _bulk.Visible = cars.Count >= 2;
        if (cars.Count < 2)
        {
            return;
        }

        static string Count(int n) => $"{n} car{(n == 1 ? string.Empty : "s")}";
        _bulkTitle.Text = $"{Count(cars.Count)} picked";

        bool parked(Car c) => c.Status is CarStatus.OnStall or CarStatus.AwaitingStall;
        int movable = MoveCarsCommand.CountMovable(sim, cars.Select(c => c.Id));
        _bulkMove.Text = $"Move {Count(movable)}";
        Ui.Allow(_bulkMove, movable == 0 ? "Wait until at least one of these cars is parked." : null,
            "Choose the first empty parking space on the lot. The cars use nearby empty spaces on that floor.");
        int canFix = cars.Count(c => CarActions.CanQueueRepairs(sim, c));
        string? noShop = !sim.CanRecon ? "You need a repair shop (a lift and a toolbox) and a mechanic." : null;
        string? noneFixable = canFix == 0 ? "None of these can go in now: they're already in the shop, moving, or waiting on parts or your OK." : null;
        _bulkFix.Text = $"Fix up {canFix}";
        Ui.Allow(_bulkFix, noShop ?? noneFixable,
            "Inspection, repairs under your shop policy, and a detail, one car after another. Cars already in the shop are skipped.");
        _bulkFull.Text = $"Full inspection ({canFix})";
        Ui.Allow(_bulkFull, noShop ?? noneFixable, "Like Fix up, but the mechanic strips each car down: slower, and they almost never miss a problem.");

        int awaiting = cars.Count(c => c.ActiveReconPlan is { AwaitingApproval: true });
        _bulkApprove.Visible = awaiting > 0;
        _bulkApprove.Text = $"Approve repairs ({awaiting})";
        _bulkApprove.TooltipText = $"Your mechanic is waiting for your OK on {Count(awaiting)}. Approve them all at the quoted cost.";

        var used = cars.Where(c => !c.IsFactoryNew).ToList();
        int asIs = used.Count(c => c.BuyersGuide == BuyersGuide.AsIs);
        _bulkWarranty.Text = $"30-day warranty ({asIs})";
        Ui.Allow(_bulkWarranty, asIs == 0 ? "All of these already have the warranty (new cars carry the maker's)." : null,
            $"Customers pay about {DealershipTycoon.Sim.Systems.Comebacks.WarrantyPremium:P0} more; you pay for anything that breaks in the first "
            + $"{DealershipTycoon.Sim.Systems.Comebacks.WindowDays} days. Best on clean, low-mile cars.");
        _bulkAsIs.Text = $"As Is ({used.Count - asIs})";
        Ui.Allow(_bulkAsIs, used.Count - asIs == 0 ? "All of these are already As Is." : null,
            "No warranty. Buyers only come back for problems nobody knew about.");

        int flat = cars.Count(c => c.BatteryFlat);
        _bulkJump.Visible = flat > 0;
        _bulkJump.Text = $"Jump-start {flat}";
        _bulkJump.TooltipText = $"{Count(flat)} won't start: a flat battery from sitting. Jump-start them so they can be shown and driven.";
        int consigned = cars.Count(c => c.Status == CarStatus.Consigned);
        _bulkTakeBack.Visible = consigned > 0;
        _bulkTakeBack.Text = $"Take back {consigned} from the auction";
        _bulkTakeBack.TooltipText = "Bring them back to your lot before the sale. No fee.";

        var sellable = cars.Where(c => parked(c) || c.Status == CarStatus.InRecon).ToList();
        _bulkAuction.Text = $"Auction {sellable.Count}";
        Ui.Allow(_bulkAuction, sellable.Count == 0 ? "None of these are on the lot right now." : null,
            "Send them to the next auction sale, each with its auction value as the minimum price.");

        long price = sellable.Sum(c => sim.Guide.Wholesale(c));
        long profit = price - sellable.Sum(c => c.TotalInvested);
        bool armed = _sellArmed.Length > 0 && _sellArmed == string.Join(',', PickedIds());
        _bulkSell.Text = armed
            ? $"Click again: sell {sellable.Count} for {Ui.Money(price)} ({Ui.SignedMoney(profit)})"
            : $"Sell {sellable.Count} to dealers";
        _bulkSell.Modulate = armed ? UiTheme.Negative : Colors.White;
        Ui.Allow(_bulkSell, sellable.Count == 0 ? "None of these are on the lot right now." : null,
            $"Wholesale them now for about {Ui.Money(price)} ({Ui.SignedMoney(profit)} on what you put in). Can't be undone.");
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

    /// <summary>The car on the right: the one selected on the lot or in the list, else the top of the list.</summary>
    private int ShownCarId => _session.Sim.FindCar(_session.SelectedCarId) is not null ? _session.SelectedCarId : _fallbackId;

    /// <summary>Cars that need the player first, then ones that are waiting, then ready ones.</summary>
    private static int Urgency(Color color) =>
        color == UiTheme.Negative ? 0 : color == UiTheme.Accent ? 1 : color == UiTheme.Positive ? 2 : 3;

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (!_devPicked && OS.GetCmdlineUserArgs().Contains("--pick-cars") && sim.Cars.Count > 0)
        {
            _devPicked = true; // dev: pick every car so the bulk panel shows
            PickWhere(_ => true);
            return;
        }

        _factory.Visible = sim.CanOrderNewCars;
        var content = _session.Content;
        var cars = sim.Cars.Values
            .Select(c => (Car: c, Advice: CarDetails.Advise(sim, content, c)))
            .ToList();

        int needYou = cars.Count(c => Urgency(c.Advice.Color) <= 1);
        _summary.Text = cars.Count == 0
            ? "No cars yet. Click Auction at the bottom to buy some."
            : $"{cars.Count} car{(cars.Count == 1 ? string.Empty : "s")}. "
              + (needYou == 0 ? "None need you right now. " : $"{needYou} need{(needYou == 1 ? "s" : string.Empty)} something from you. ")
              + $"You owe {Ui.Money(sim.Ledger.FloorplanBalance)} on the car loan.";

        if (_fallbackId == 0 || sim.FindCar(_fallbackId) is null)
        {
            _fallbackId = 0;
        }

        // Rebuilding the list resets its scroll position, so only do it when something shown has changed.
        // The shown car is selected in place (not by rebuilding), so clicking a car low in the list keeps the scroll.
        string signature = string.Join(';', cars.Select(c => $"{c.Car.Id},{c.Car.StickerPrice},{c.Car.TotalInvested},{c.Advice.Tag}"))
            + $"|{_sortColumn}{_sortDescending}";
        if (signature != _signature)
        {
            _signature = signature;
            RebuildList(cars);
        }

        SelectShown();

        RefreshBulk(sim);
        _details.CarId = ShownCarId;
        bool shown = _details.Refresh();
        _details.Visible = shown;
        _empty.Visible = !shown;
        _empty.Text = cars.Count == 0
            ? "Your cars show up here once you buy them. Each one tells you what it needs next."
            : "Pick a car from the list.";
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
            item.SetText(0, (car.IsFactoryNew ? "NEW " : "") + sim.Describe(car));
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
