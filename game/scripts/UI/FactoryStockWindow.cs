using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>This year's factory lineup: pick one model, see what it costs you and what it stickers for, then order.</summary>
public partial class FactoryStockWindow : HudWindow
{
    private GameSession _session = null!;
    private Tree _list = null!;
    private Label _summary = null!, _title = null!, _advice = null!, _reason = null!;
    private Dictionary<string, Label> _facts = null!;
    private Button _order = null!;
    private SpinBox _count = null!;
    private readonly Dictionary<string, TreeItem> _items = [];
    private string _selected = "", _key = "";
    private DealershipTycoon.Sim.Simulation? _lastSim;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Order factory-new cars", new Vector2(1040, 0));
        _summary = Ui.Text("", 920, UiTheme.Muted, 14); Body.AddChild(_summary);
        _list = Ui.List(["Model", "Suits", "Sticker price", "You pay"], [270, 100, 122, 100], new Vector2(605, 430));
        _list.ItemSelected += () => { if (_list.GetSelected() is { } item) { _selected = item.GetMetadata(0).AsString(); RefreshDetails(); } };
        Ui.OnTextRowContextClick(_list, (id, position) =>
        {
            if (!_items.ContainsKey(id)) return;
            session.ShowContextMenu(position,
            [
                new("Review factory order", () =>
                {
                    if (!_items.TryGetValue(id, out var current)) return;
                    current.Select(0);
                    _selected = id;
                    RefreshDetails();
                }),
                new("Open specs in Wiki", () => session.ShowWikiPage("spec:" + id)),
            ]);
        });
        _title = Ui.Text("", 380, UiTheme.Accent, 20);
        _advice = Ui.Text("", 360, null, 14);
        _order = UiTheme.Primary(Ui.Button("Order", () =>
        {
            if (_selected.Length == 0) return;
            int count = (int)_count.Value;
            _session.Issue(count == 1 ? new OrderNewCarCommand(_selected) : new OrderNewCarsCommand(_selected, count));
            _session.Sim.ProcessCommands();
            _count.Value = 1;
            RefreshDetails();
        }));
        _count = new SpinBox { MinValue = 1, MaxValue = OrderNewCarsCommand.MaxCount, Step = 1, Value = 1, CustomMinimumSize = new Vector2(80, 0) };
        _count.ValueChanged += _ => RefreshDetails();
        _reason = Ui.Text("", 380, UiTheme.Negative, 13);
        var details = Ui.Column(8, _title, Ui.Callout(_advice, UiTheme.Accent),
            Ui.Facts(out _facts, "Suits", "Body", "Engine", "Power", "Fuel economy", "Sticker price", "Factory invoice", "Delivery", "Profit at sticker", "On your lot now"),
            Ui.Row(8, Ui.Label("How many"), _count, _order), _reason,
            Ui.Text("New cars come straight from the factory: no previous owners, no wear and nothing to inspect. They can still have a fault the maker hasn't found yet.", 380, UiTheme.Muted, 13));
        Body.AddChild(Ui.ListAndDetails(_list, details, 400, 470));
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (!ReferenceEquals(sim, _lastSim)) { _lastSim = sim; _key = ""; _selected = ""; }
        if (!sim.CanOrderNewCars)
        {
            _summary.Text = "This dealership only sells used cars. Factory-new stock comes with the mixed and large dealership scenarios.";
            _list.Clear(); _items.Clear(); _key = ""; _selected = ""; RefreshDetails(); return;
        }
        var lineup = sim.CurrentFactoryLineup();
        int newOnLot = sim.Cars.Values.Count(c => c.IsFactoryNew);
        _summary.Text = $"{sim.Clock.CurrentDate.Year} lineup: {lineup.Count} models. Cars are paid for with your car loan ({Ui.Money(sim.Ledger.FloorplanAvailable)} available); "
            + $"delivery is {Ui.Money(OrderNewCarCommand.DeliveryFee)} cash. You have {newOnLot} new car{(newOnLot == 1 ? "" : "s")} on the lot.";
        string key = string.Join(',', lineup.Select(s => s.Id));
        if (key != _key)
        {
            _key = key; _list.Clear(); _items.Clear(); var root = _list.CreateItem();
            if (!lineup.Any(s => s.Id == _selected)) _selected = lineup.FirstOrDefault()?.Id ?? "";
            foreach (var spec in lineup)
            {
                var model = sim.State.Catalog.FindModel(spec.ModelId);
                string maker = sim.State.Catalog.FindManufacturer(spec.ManufacturerId)?.Name ?? spec.ManufacturerId;
                var item = _list.CreateItem(root); item.SetMetadata(0, spec.Id); _items[spec.Id] = item;
                string name = $"{maker} {model?.Name ?? spec.ModelId} {spec.TrimName}".Trim();
                item.SetText(0, name); item.SetTooltipText(0, name);
                item.SetText(1, BuyerName(spec.MarketSegmentId));
                item.SetText(2, Ui.Money(spec.Msrp));
                item.SetText(3, Ui.Money(OrderNewCarCommand.Invoice(spec) + OrderNewCarCommand.DeliveryFee));
                if (spec.Id == _selected) item.Select(0);
            }
        }
        RefreshDetails();
    }

    private string BuyerName(string demographic) =>
        _session.Content.Segments.TryGet(demographic, out var buyers) ? buyers.Name : demographic;

    private static string BodyName(string bodyType) => bodyType.Length == 0 ? "" : char.ToUpperInvariant(bodyType[0]) + bodyType[1..];

    private void RefreshDetails()
    {
        var sim = _session.Sim;
        var spec = _selected.Length > 0 ? sim.State.Catalog.FindSpec(_selected) : null;
        _order.Visible = _reason.Visible = _count.Visible = spec is not null;
        if (spec is null)
        {
            _title.Text = "Nothing to order"; _advice.Text = sim.CanOrderNewCars ? "No makers are building cars this year." : "Factory-new cars are not part of this dealership.";
            foreach (var label in _facts.Values) label.Text = "-";
            return;
        }
        var model = sim.State.Catalog.FindModel(spec.ModelId);
        var engine = sim.State.Catalog.FindEngine(spec.EngineId);
        string maker = sim.State.Catalog.FindManufacturer(spec.ManufacturerId)?.Name ?? spec.ManufacturerId;
        long invoice = OrderNewCarCommand.Invoice(spec), total = invoice + OrderNewCarCommand.DeliveryFee;
        int onLot = sim.Cars.Values.Count(c => c.IsFactoryNew && c.ModelYearSpecId == spec.Id);
        _title.Text = $"{spec.Year} {maker} {model?.Name ?? spec.ModelId} {spec.TrimName}".Trim();
        _advice.Text = $"Costs you {Ui.Money(total)}. Sold at the full sticker price, it makes about {Ui.Money(spec.Msrp - total)} before interest and commission. "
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
        string? why = sim.State.Rules.Bankrupt ? "The bank has stopped lending for cars."
            : !sim.State.Rules.Sandbox && invoice > sim.Ledger.FloorplanAvailable ? $"Your car loan only has {Ui.Money(sim.Ledger.FloorplanAvailable)} left. Sell some cars first."
            : !sim.CanAfford(OrderNewCarCommand.DeliveryFee) ? $"You need {Ui.Money(OrderNewCarCommand.DeliveryFee)} cash for delivery."
            : sim.BestFreeStall() is null ? "No free parking space. Build more spaces or sell a car first."
            : null;
        int count = (int)_count.Value;
        int freeSpaces = sim.World.Floors.SelectMany(f => f.Stalls).Count(s => s.IsFree);
        _order.Text = count == 1 ? $"Order one for {Ui.Money(total)}" : $"Order {count} for {Ui.Money(total * count)}";
        Ui.Allow(_order, why, count == 1
            ? "The car arrives on your lot right away, priced at its sticker."
            : "They arrive on your lot right away, priced at the sticker. If the car loan, cash or parking runs out partway, you get as many as fit.");
        int byLoan = sim.State.Rules.Sandbox ? count : (int)Math.Min(count, sim.Ledger.FloorplanAvailable / Math.Max(1, invoice));
        int fits = Math.Min(byLoan, freeSpaces);
        _reason.Text = why ?? (fits >= count ? ""
            : freeSpaces < byLoan ? $"You'd get {fits}: only {freeSpaces} free parking space{(freeSpaces == 1 ? "" : "s")}."
            : $"You'd get {fits}: the car loan covers {byLoan}.");
    }
}
