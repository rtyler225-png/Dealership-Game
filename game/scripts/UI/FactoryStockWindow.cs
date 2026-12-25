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
    private MultiPick<string> _pick = null!;
    private ColumnChooser _columns = null!;
    private Label _summary = null!, _title = null!, _advice = null!, _orderStatus = null!, _qtyLabel = null!;
    private Dictionary<string, Label> _facts = null!;
    private Button _order = null!, _clear = null!, _sign = null!, _specWiki = null!;
    private SpinBox _count = null!;
    private OptionButton _makers = null!;
    private Control _franchiseRow = null!, _orderControls = null!, _pickRow = null!;
    private readonly Dictionary<string, TreeItem> _items = [];
    private readonly Dictionary<string, int> _units = [];
    private string _selected = "", _key = "";
    private Simulation? _lastSim;
    private int _offersYear;
    private long _displayedInvoice;
    private bool _pending, _syncingCount;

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
            MinValue = 0, MaxValue = OrderNewCarsCommand.MaxCount, AllowGreater = true,
            SelectAllOnFocus = true, UpdateOnTextChanged = true,
            CustomMinimumSize = new Vector2(90, 0),
        };
        _count.ValueChanged += SetQuantity;
        _count.GetLineEdit().TextChanged += OnCountTextChanged;
        _order = UiTheme.Primary(Ui.Button("Place factory order", SubmitOrder));
        _clear = Ui.Button("Clear order", ClearOrder);
        _orderStatus = Ui.Text("", 600, UiTheme.Muted, 14);
        _qtyLabel = Ui.Label("Quantity for selected trim");
        _orderControls = Ui.Column(6, Ui.Row(8, _qtyLabel, _count, _order, _clear), _orderStatus);
        Body.AddChild(_orderControls);

        string[] headings = ["Model", "Suits", "Sticker", "Unit cost", "Qty"];
        int[] widths = [222, 115, 80, 92, 42];
        _list = Ui.List(headings, widths, new Vector2(620, 350));
        _columns = ColumnChooser.Attach(_list, "factory", headings, widths, () => { _key = ""; Refresh(); });
        _list.SizeFlagsVertical = SizeFlags.ExpandFill;
        _pick = new MultiPick<string>(_list, row => row.GetMetadata(0).AsString(), id => _items.ContainsKey(id), () => _items.Keys);
        _pick.Changed += OnPickChanged;
        _list.GuiInput += OnListGuiInput;
        _list.ItemSelected += () =>
        {
            if (_list.GetSelected() is { } item) SelectTrim(item.GetMetadata(0).AsString());
        };
        Ui.OnTextRowContextClick(_list, (id, position) =>
        {
            if (!_items.ContainsKey(id)) return;
            var options = new List<ContextOption>();
            if (_pick.Picked.Count > 1 && _pick.Picked.Contains(id))
            {
                int n = _pick.Picked.Count;
                options.Add(new($"Add 1 to {n} selected trims", () => AdjustSelected(1)));
                options.Add(new($"Clear quantity ({n} selected)", () => ApplyQuantity(0, syncBox: true)));
            }
            options.Add(new("Review factory order", () =>
            {
                if (!_items.TryGetValue(id, out var current)) return;
                current.Select(0);
                _pick.Set([id]);
                SelectTrim(id);
            }));
            options.Add(new("Open specs in Wiki", () => session.FollowLink("factory", "catalog", () => session.ShowWikiPage("spec:" + id))));
            session.ShowContextMenu(position, options);
        });
        _pickRow = Ui.Row(6,
            Ui.Label("Shift- or Ctrl-click to pick several trims. Pick:", UiTheme.Muted, 13),
            SmallGhost("All", () => _pick.Set(_items.Keys), "Select every trim in the lineup (Ctrl+A)"),
            SmallGhost("None", () => _pick.Set([]), "Clear the trim selection"));
        var left = Ui.Column(6, _pickRow, _list);

        _title = Ui.Text("", 95, UiTheme.Accent, 20);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _specWiki = Ui.Button("View specs in Wiki", () =>
        {
            if (_selected.Length > 0) _session.FollowLink("factory", "catalog", () => _session.ShowWikiPage("spec:" + _selected));
        }, "Open this trim's factory specifications and history in the World Wiki");
        _advice = Ui.Text("", 360, null, 14);
        var details = Ui.Column(8, _title, _specWiki, Ui.Callout(_advice, UiTheme.Accent),
            Ui.Facts(out _facts, "Suits", "Body", "Engine", "Power", "Fuel economy", "Sticker price", "Factory invoice", "Delivery", "Profit at sticker", "On your lot now"));
        Ui.WrapFactValues(_facts.Values);
        Body.AddChild(Ui.ListAndDetails(left, details, 400, 418));
        session.SimEventRaised += OnSimEvent;
    }

    private static Button SmallGhost(string text, Action onPressed, string tooltip)
    {
        var button = UiTheme.Ghost(Ui.Button(text, onPressed, tooltip));
        button.AddThemeFontSizeOverride("font_size", 13);
        return button;
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (!Visible || Minimized || !IsFrontmost() || !_orderControls.Visible
            || GetViewport().GuiGetFocusOwner() is LineEdit
            || input is not InputEventKey { Pressed: true, Echo: false, PhysicalKeycode: Key.A } key
            || (!key.CtrlPressed && !key.MetaPressed)) return;

        _pick.Set(_items.Keys);
        GetViewport().SetInputAsHandled();
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        string selected = _selected;
        string[] picked = _pick.Picked.ToArray();
        float scroll = _list.GetScroll().Y;
        return () =>
        {
            _selected = selected;
            _key = "";
            Refresh();
            _pick.Set(picked.Where(_items.ContainsKey));
            Ui.RestoreListScroll(_list, scroll);
        };
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (!ReferenceEquals(sim, _lastSim))
        {
            _lastSim = sim; _key = ""; _selected = ""; _offersYear = 0;
            _pending = false; _units.Clear(); _pick.Picked.Clear(); _list.Clear(); _items.Clear();
        }
        RefreshFranchise(sim);
        bool canOrder = sim.CanOrderNewCars;
        _orderControls.Visible = canOrder;
        _pickRow.Visible = canOrder;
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
            _pick.RestoreRows();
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

    private List<string> ActiveTargets()
    {
        var picked = _pick.Picked.Where(_items.ContainsKey).ToList();
        if (picked.Count > 0) return picked;
        return _selected.Length > 0 && _items.ContainsKey(_selected) ? [_selected] : [];
    }

    private void SelectTrim(string id)
    {
        if (Input.IsKeyPressed(Key.Up) || Input.IsKeyPressed(Key.Down)
            || Input.IsKeyPressed(Key.Pageup) || Input.IsKeyPressed(Key.Pagedown)
            || Input.IsKeyPressed(Key.Home) || Input.IsKeyPressed(Key.End))
        {
            _pick.Set([id]);
        }
        if (_selected == id) return;
        _selected = id;
        SyncCount();
        RefreshDetails();
    }

    private void OnPickChanged()
    {
        if (_pick.Picked.Count == 1) _selected = _pick.Picked.First();
        SyncCount();
        RefreshDetails();
        RefreshOrder();
    }

    private void OnListGuiInput(InputEvent input)
    {
        if (!_orderControls.Visible || _pending
            || input is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false, AltPressed: false, MetaPressed: false } key
            || ActiveTargets().Count == 0)
        {
            return;
        }

        int? digit = key.Keycode switch
        {
            >= Key.Key0 and <= Key.Key9 => (int)(key.Keycode - Key.Key0),
            >= Key.Kp0 and <= Key.Kp9 => (int)(key.Keycode - Key.Kp0),
            _ => null,
        };
        if (digit is { } d)
        {
            ApplyQuantity(d);
            _syncingCount = true;
            try
            {
                _count.SetValueNoSignal(d);
                var edit = _count.GetLineEdit();
                edit.Text = d.ToString();
                edit.GrabFocus();
                edit.CaretColumn = edit.Text.Length;
            }
            finally { _syncingCount = false; }
            _list.AcceptEvent();
            return;
        }

        if (key.Keycode is Key.Backspace or Key.Delete)
        {
            ApplyQuantity(0, syncBox: true);
            _list.AcceptEvent();
        }
    }

    private void SyncCount()
    {
        _syncingCount = true;
        try
        {
            var targets = ActiveTargets();
            _qtyLabel.Text = targets.Count > 1 ? $"Quantity for {targets.Count} selected trims" : "Quantity for selected trim";
            _qtyLabel.AddThemeColorOverride("font_color", targets.Count > 1 ? UiTheme.Accent : UiTheme.TextPrimary);

            int display = 0;
            if (targets.Count > 0)
            {
                int first = _units.GetValueOrDefault(targets[0]);
                display = targets.All(id => _units.GetValueOrDefault(id) == first) ? first : 0;
            }
            _count.SetValueNoSignal(display);
        }
        finally { _syncingCount = false; }
    }

    private void SetQuantity(double value)
    {
        if (_syncingCount) return;
        ApplyQuantity((int)value);
    }

    private void OnCountTextChanged(string text)
    {
        if (_syncingCount || _pending) return;
        string trimmed = text.Trim();
        if (trimmed.Length == 0) ApplyQuantity(0);
        else if (int.TryParse(trimmed, out int typed)) ApplyQuantity(Math.Max(0, typed));
    }

    private void ApplyQuantity(int qty, bool syncBox = false)
    {
        if (_pending) return;
        var targets = ActiveTargets();
        if (targets.Count == 0) return;

        qty = Math.Max(0, qty);
        foreach (string id in targets)
        {
            if (qty == 0) _units.Remove(id);
            else _units[id] = qty;
        }
        if (syncBox) SyncCount();
        RefreshOrder();
    }

    private void AdjustSelected(int delta)
    {
        if (_pending) return;
        var targets = ActiveTargets();
        if (targets.Count == 0) return;

        foreach (string id in targets)
        {
            int next = Math.Max(0, _units.GetValueOrDefault(id) + delta);
            if (next == 0) _units.Remove(id);
            else _units[id] = next;
        }
        SyncCount();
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
        _count.Editable = !_pending && ActiveTargets().Count > 0;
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
