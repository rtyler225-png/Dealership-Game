using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Events;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Current factory lineup, wholesale order and manufacturer agreement.</summary>
public partial class FactoryStockWindow : HudWindow
{
    private GameSession _session = null!;
    private Tree _list = null!;
    private ColumnChooser _columns = null!;
    private Label _summary = null!, _title = null!, _advice = null!, _orderStatus = null!;
    private Dictionary<string, Label> _facts = null!;
    private Button _order = null!, _clear = null!, _sign = null!, _specWiki = null!;
    private SpinBox _count = null!;
    private OptionButton _makers = null!;
    private Control _franchiseRow = null!, _orderControls = null!;
    private readonly Dictionary<string, TreeItem> _items = [];
    private readonly Dictionary<string, int> _units = [];
    private string _selected = "", _key = "";
    private Simulation? _lastSim;
    private int _offersYear;
    private long _displayedInvoice;
    private bool _pending;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Factory orders and franchises", new Vector2(1100, 0));
        _summary = Ui.Text("", 920, UiTheme.Muted, 14); Body.AddChild(_summary);
        _makers = new OptionButton { FocusMode = FocusModeEnum.None };
        _makers.ItemSelected += _ => Refresh();
        _sign = Ui.Button("Review franchise terms", ReviewFranchise);
        _franchiseRow = Ui.Row(8, Ui.Label("Manufacturer"), _makers, _sign);
        Body.AddChild(_franchiseRow);

        _count = new NumberBox
        {
            MinValue = 0, MaxValue = OrderNewCarsCommand.MaxCount, SelectAllOnFocus = true,
            UpdateOnTextChanged = true,
            CustomMinimumSize = new Vector2(90, 0),
        };
        _count.ValueChanged += SetQuantity;
        _order = UiTheme.Primary(Ui.Button("Place factory order", SubmitOrder));
        _clear = Ui.Button("Clear order", ClearOrder);
        _orderStatus = Ui.Text("", 600, UiTheme.Muted, 14);
        _orderControls = Ui.Column(6, Ui.Row(8, Ui.Label("Quantity for selected trim"), _count, _order, _clear), _orderStatus);
        Body.AddChild(_orderControls);

        _list = Ui.DataList("factory", ["Model", "Suits", "Sticker", "Unit cost", "Qty"], [222, 115, 80, 92, 42],
            new Vector2(620, 350), () => { _key = ""; Refresh(); }, out _columns);
        _list.ItemSelected += () =>
        {
            if (_list.GetSelected() is { } item) SelectTrim(item.GetMetadata(0).AsString());
        };
        Ui.OnTextRowContextClick(_list, (id, position) =>
        {
            if (!_items.ContainsKey(id)) return;
            session.ShowContextMenu(position,
            [
                new("Review factory order", () =>
                {
                    if (!_items.TryGetValue(id, out var current)) return;
                    current.Select(0);
                    SelectTrim(id);
                }),
                new("Open specs in Wiki", () => session.FollowLink("factory", "catalog", () => session.ShowWikiPage("spec:" + id))),
            ]);
        });
        _title = Ui.Text("", 270, UiTheme.Accent, 20);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _specWiki = Ui.Button("View specs in Wiki", () =>
        {
            if (_selected.Length > 0) _session.FollowLink("factory", "catalog", () => _session.ShowWikiPage("spec:" + _selected));
        }, "Open this trim's factory specifications and history in the World Wiki");
        _advice = Ui.Text("", 360, null, 14);
        var details = Ui.Column(8, Ui.Row(8, _title, _specWiki), Ui.Callout(_advice, UiTheme.Accent),
            Ui.Facts(out _facts, "Suits", "Body", "Engine", "Power", "Fuel economy", "Sticker price", "Factory invoice", "Delivery", "Profit at sticker", "On your lot now"));
        Body.AddChild(Ui.ListAndDetails(_list, details, 400, 390));
        session.SimEventRaised += OnSimEvent;
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        string selected = _selected;
        float scroll = _list.GetScroll().Y;
        return () =>
        {
            _selected = selected;
            _key = "";
            Refresh();
            Ui.RestoreListScroll(_list, scroll);
        };
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (!ReferenceEquals(sim, _lastSim))
        {
            _lastSim = sim; _key = ""; _selected = ""; _offersYear = 0;
            _pending = false; _units.Clear(); _list.Clear(); _items.Clear();
        }
        RefreshFranchise(sim);
        bool canOrder = sim.CanOrderNewCars;
        _orderControls.Visible = canOrder;
        var lineup = sim.CurrentFactoryLineup();
        if (!canOrder)
        {
            string? previewMaker = _makers.Selected >= 0 ? _makers.GetSelectedMetadata().AsString() : null;
            lineup = lineup.Where(spec => spec.ManufacturerId == previewMaker).ToList();
        }
        string key = $"{canOrder}|{sim.FranchiseMaker?.Id}|" + string.Join(',', lineup.Select(s => s.Id));
        if (key != _key)
        {
            _key = key; _list.Clear(); _items.Clear(); var root = _list.CreateItem();
            var available = lineup.Select(spec => spec.Id).ToHashSet(StringComparer.Ordinal);
            foreach (string id in _units.Keys.Where(id => !available.Contains(id)).ToArray()) _units.Remove(id);
            if (!lineup.Any(s => s.Id == _selected)) _selected = lineup.FirstOrDefault()?.Id ?? "";
            foreach (var spec in lineup)
            {
                var model = sim.State.Catalog.FindModel(spec.ModelId);
                string maker = sim.State.Catalog.FindManufacturer(spec.ManufacturerId)?.Name ?? spec.ManufacturerId;
                var item = _list.CreateItem(root); item.SetMetadata(0, spec.Id); _items[spec.Id] = item;
                string name = $"{maker} {model?.Name ?? spec.ModelId} {spec.TrimName}".Trim();
                _columns.Set(item, 0, name, tip: name);
                _columns.Wrap(item, 0);
                _columns.Set(item, 1, BuyerName(spec.MarketSegmentId));
                _columns.Set(item, 2, Ui.Money(spec.Msrp), sortValue: spec.Msrp);
                long invoice = canOrder ? OrderNewCarCommand.InvoiceFor(sim, spec) : OrderNewCarCommand.FranchiseInvoice(spec);
                _columns.Set(item, 3, Ui.Money(invoice + OrderNewCarCommand.DeliveryFee), sortValue: invoice + OrderNewCarCommand.DeliveryFee);
                if (spec.Id == _selected) item.Select(0);
            }
            Ui.RestoreTableSelection(_list);
            SyncCount();
        }
        RefreshDetails();
        if (canOrder) RefreshOrder();
    }

    private void RefreshFranchise(Simulation sim)
    {
        var agreement = sim.FranchiseMaker;
        _franchiseRow.Visible = agreement is null;
        if (agreement is not null)
        {
            var ends = sim.Calendar.DateOf(sim.State.Rules.FranchiseEndsDay).FormatCompact(sim.Calendar.DaysPerMonth);
            _summary.Text = $"{agreement.Name} franchise · Ends {ends} · {Simulation.FranchiseDiscountPercent}% off your factory invoice";
            return;
        }

        _summary.Text = sim.CanOrderNewCars
            ? $"{sim.Clock.CurrentDate.Year} factory lineup · Independent dealer"
            : "Independent used-car dealer · Preview a manufacturer's lineup and franchise prices before signing.";
        if (_offersYear != sim.Clock.CurrentDate.Year)
        {
            _offersYear = sim.Clock.CurrentDate.Year;
            _makers.Clear();
            foreach (var maker in sim.FranchiseOffers())
            {
                _makers.AddItem(maker.Name);
                _makers.SetItemMetadata(_makers.ItemCount - 1, maker.Id);
            }
        }
        Ui.Allow(_sign, _makers.Selected < 0 ? "No manufacturers are offering a franchise."
            : sim.FranchiseSigningBlock(_makers.GetSelectedMetadata().AsString()), "Review the agreement before signing.");
    }

    private void ReviewFranchise()
    {
        var sim = _session.Sim;
        if (_makers.Selected < 0) return;
        string makerId = _makers.GetSelectedMetadata().AsString();
        if (sim.FranchiseSigningBlock(makerId) is not null) return;
        string maker = _makers.GetItemText(_makers.Selected);
        _session.RequestConfirm(
            $"Sign with {maker} for {Simulation.FranchiseYears} in-game years?\n\n"
            + $"You'll get {Simulation.FranchiseDiscountPercent}% off the factory invoice and can place new-car orders only with {maker} until the agreement ends. "
            + "Used-car purchases and existing stock remain available. At expiry you can sign again or go independent.",
            () =>
            {
                if (!ReferenceEquals(sim, _session.Sim)) return;
                _session.Issue(new SignFranchiseCommand(makerId));
            });
    }

    private void SelectTrim(string id)
    {
        if (_selected == id) return;
        _selected = id;
        SyncCount();
        RefreshDetails();
    }

    private void SyncCount() => _count.SetValueNoSignal(_units.GetValueOrDefault(_selected));

    private void SetQuantity(double value)
    {
        if (_pending || _selected.Length == 0) return;
        int qty = (int)value;
        if (qty == 0) _units.Remove(_selected);
        else _units[_selected] = qty;
        RefreshOrder();
    }

    private void ClearOrder()
    {
        _units.Clear();
        SyncCount();
        RefreshOrder();
    }

    private void RefreshOrder()
    {
        var sim = _session.Sim;
        var quote = PlaceFactoryOrderCommand.Quote(sim, _units);
        _displayedInvoice = quote.Invoice;
        foreach (var (id, item) in _items)
            _columns.Set(item, 4, _units.TryGetValue(id, out int quantity) ? quantity.ToString() : "");

        _order.Text = quote.Cars == 0 ? "Place factory order" : $"Order {quote.Cars} car{(quote.Cars == 1 ? "" : "s")}";
        _orderStatus.Text = _pending ? "Placing order…"
            : quote.Cars == 0 ? quote.BlockedReason ?? "" :
                $"{Ui.Money(quote.Invoice)} on the car loan · {Ui.Money(quote.Delivery)} cash for delivery · {sim.FreeFactorySpaces} free spaces"
                + (quote.BlockedReason is { } blocked ? $"\n{blocked}" : "");
        Ui.Allow(_order, _pending ? "Order in progress." : quote.BlockedReason, "Buy every car in this order for immediate delivery.");
        _count.Editable = !_pending && _selected.Length > 0;
        _clear.Disabled = _pending || _units.Count == 0;
    }

    private void SubmitOrder()
    {
        if (_pending) return;
        long displayed = _displayedInvoice;
        _count.Apply();
        var quote = PlaceFactoryOrderCommand.Quote(_session.Sim, _units);
        if (quote.BlockedReason is not null || quote.Invoice > displayed)
        {
            RefreshOrder();
            return;
        }
        _pending = true;
        _session.Issue(new PlaceFactoryOrderCommand(new Dictionary<string, int>(_units), displayed));
        RefreshOrder();
    }

    private void OnSimEvent(SimEvent simEvent)
    {
        if (!_pending) return;
        if (simEvent is BulkActionFinished { Action: BulkAction.FactoryOrder })
        {
            _pending = false;
            ClearOrder();
            RefreshDetails();
        }
        else if (simEvent is CommandRejected { Command: nameof(PlaceFactoryOrderCommand) })
        {
            _pending = false;
            RefreshOrder();
        }
    }

    private string BuyerName(string demographic) =>
        _session.Content.Segments.TryGet(demographic, out var buyers) ? buyers.Name : demographic;

    private static string BodyName(string bodyType) => bodyType.Length == 0 ? "" : char.ToUpperInvariant(bodyType[0]) + bodyType[1..];

    private void RefreshDetails()
    {
        var sim = _session.Sim;
        var spec = _selected.Length > 0 ? sim.State.Catalog.FindSpec(_selected) : null;
        _specWiki.Visible = spec is not null;
        if (spec is null)
        {
            _title.Text = "No factory stock available";
            _advice.Text = sim.CanOrderNewCars ? "There are no models available to this dealership this year." : "Choose a manufacturer above to review a franchise agreement.";
            foreach (var label in _facts.Values) label.Text = "-";
            return;
        }
        var model = sim.State.Catalog.FindModel(spec.ModelId);
        var engine = sim.State.Catalog.FindEngine(spec.EngineId);
        string maker = sim.State.Catalog.FindManufacturer(spec.ManufacturerId)?.Name ?? spec.ManufacturerId;
        bool canOrder = sim.CanOrderNewCars;
        long invoice = canOrder ? OrderNewCarCommand.InvoiceFor(sim, spec) : OrderNewCarCommand.FranchiseInvoice(spec);
        long total = invoice + OrderNewCarCommand.DeliveryFee;
        int onLot = sim.Cars.Values.Count(c => c.IsFactoryNew && c.ModelYearSpecId == spec.Id);
        _title.Text = $"{spec.Year} {maker} {model?.Name ?? spec.ModelId} {spec.TrimName}".Trim();
        _advice.Text = $"{(canOrder ? "Costs you" : "With a franchise")} {Ui.Money(total)}. "
            + $"Sold at the full sticker price, it makes about {Ui.Money(spec.Msrp - total)} before interest and commission. "
            + "Customers will haggle, so expect a bit less.";
        _facts["Suits"].Text = $"{BuyerName(spec.MarketSegmentId)} buyers";
        _facts["Body"].Text = BodyName(model?.BodyType ?? "");
        _facts["Engine"].Text = engine is null ? "-" : $"{engine.DisplacementL:0.0} litre {engine.Layout}";
        _facts["Power"].Text = $"{spec.Horsepower} horsepower, 0-60 mph in {spec.ZeroToSixtySec:0.0} s";
        _facts["Fuel economy"].Text = $"{spec.CombinedMpg:0.0} miles per gallon";
        _facts["Sticker price"].Text = Ui.Money(spec.Msrp);
        _facts["Factory invoice"].Text = $"{Ui.Money(invoice)} (paid with the car loan)";
        _facts["Delivery"].Text = $"{Ui.Money(OrderNewCarCommand.DeliveryFee)} cash";
        _facts["Profit at sticker"].Text = Ui.Money(spec.Msrp - total);
        _facts["On your lot now"].Text = onLot == 0 ? "None" : $"{onLot} new";
    }
}
