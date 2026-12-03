using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Parts;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>One car type or part category at a time, with supply and buying actions beside it.</summary>
public partial class MarketWindow : HudWindow
{
    private GameSession _session = null!;
    private Tree _list = null!;
    private Label _summary = null!, _title = null!, _advice = null!, _description = null!, _macro = null!, _buyReason = null!;
    private Button _buyOne = null!, _buyFive = null!, _carsTab = null!, _partsTab = null!;
    private OptionButton _filter = null!;
    private VBoxContainer _news = null!;
    private Dictionary<string, Label> _facts = null!;
    private readonly Dictionary<string, TreeItem> _items = [];
    private readonly string[] _filters = ["all", "sedan", "pickup", "hatchback", "domestic", "import"];
    private bool _parts;
    private string _selected = "", _key = "", _newsKey = "";
    private DealershipTycoon.Sim.Simulation? _lastSim;

    public void Bind(GameSession session)
    {
        _session = session;
        _parts = OS.GetCmdlineUserArgs().Contains("--parts-tab");
        BuildFrame("Market", new Vector2(1010, 0));
        _summary = Ui.Text("", 970, UiTheme.Muted, 14); Body.AddChild(_summary);
        _carsTab = Ui.Button("Car prices", () => Switch(false));
        _partsTab = Ui.Button("Parts and stock", () => Switch(true));
        Body.AddChild(Ui.Row(8, _carsTab, _partsTab));
        _filter = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (string name in new[] { "All car types", "Sedans", "Pickups", "Hatchbacks", "Domestic cars", "Imported cars" }) _filter.AddItem(name);
        _filter.ItemSelected += _ => { _key = ""; Refresh(); };
        _list = Ui.List(["Car type", "Guide change", "Dealers pay"], [235, 95, 95], new Vector2(440, 430));
        _list.ItemSelected += () => { if (_list.GetSelected() is { } item) { _selected = item.GetMetadata(0).AsString(); RefreshDetails(); } };
        _title = Ui.Text("", 480, UiTheme.Accent, 20);
        _advice = Ui.Text("", 450, null, 14);
        _description = Ui.Text("", 480, UiTheme.Muted, 14);
        _buyReason = Ui.Text("", 480, UiTheme.Muted, 13);
        _buyOne = Ui.Button("Buy 1", () => _session.Issue(new BuyPartsStockCommand(_selected, 1)));
        _buyFive = Ui.Button("Buy 5", () => _session.Issue(new BuyPartsStockCommand(_selected, 5)));
        var details = Ui.Column(8, _title, Ui.Callout(_advice, UiTheme.Accent), _description,
            Ui.Facts(out _facts, "Current price", "Price guide", "Wait for an order", "In your stock"),
            _buyOne, _buyFive, _buyReason);
        details.AddChild(Ui.Section("Economy and price guide", false, out var economy));
        _macro = Ui.Text("", 480, UiTheme.Muted, 13); economy.AddChild(_macro);
        details.AddChild(Ui.Section("News", false, out _news));
        Body.AddChild(Ui.ListAndDetails(Ui.Column(8, _filter, _list), details, 520, 470));
    }

    private void Switch(bool parts)
    {
        _parts = parts; _selected = ""; _key = ""; Refresh();
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (!ReferenceEquals(sim, _lastSim)) { _lastSim = sim; _key = ""; _newsKey = ""; _selected = ""; }
        _filter.Visible = !_parts;
        _carsTab.Modulate = !_parts ? UiTheme.Accent : Colors.White;
        _partsTab.Modulate = _parts ? UiTheme.Accent : Colors.White;
        int cap = PartsMarketState.PartsCapacity(sim);
        _summary.Text = _parts ? $"{sim.PartsMarket.TotalStockUnits} of {cap} stock spaces used. Parts kept here avoid repair-order waits."
            : $"New price guide in {sim.Calendar.DaysUntilNextBook(sim.Today)} days. Pick a car type to see what is moving its prices.";
        string filter = _filters[_filter.Selected];
        var ids = _parts ? _session.Content.PartCategories.OrderBy(c => c.Name).Select(c => c.Id).ToList()
            : _session.Content.Segments.Where(s => filter switch
                { "sedan" or "pickup" or "hatchback" => s.BodyType == filter,
                  "domestic" => s.OriginGroup == DealershipTycoon.Sim.Market.MarketOriginGroup.Domestic,
                  "import" => s.OriginGroup == DealershipTycoon.Sim.Market.MarketOriginGroup.Import, _ => true })
                .OrderBy(s => s.BodyType).ThenBy(s => s.PriceTier).ThenBy(s => s.OriginGroup).Select(s => s.Id).ToList();
        string key = $"{_parts}|{filter}|" + string.Join(',', ids);
        if (key != _key)
        {
            _key = key; _list.Clear(); _items.Clear(); var root = _list.CreateItem();
            _list.SetColumnTitle(0, _parts ? "Part type" : "Car type");
            _list.SetColumnTitle(1, _parts ? "Order wait" : "Guide change");
            _list.SetColumnTitle(2, _parts ? "In stock" : "Dealers pay");
            if (!ids.Contains(_selected)) _selected = ids.FirstOrDefault() ?? "";
            foreach (string id in ids)
            {
                var item = _list.CreateItem(root); item.SetMetadata(0, id); _items[id] = item;
                if (id == _selected) item.Select(0);
            }
        }
        foreach (string id in ids)
        {
            var item = _items[id];
            if (_parts)
            {
                var def = _session.Content.PartCategories.Get(id); var state = sim.PartsMarket.FindCategory(id);
                int days = state?.LeadDays ?? def.BaseLeadDays;
                item.SetText(0, def.Name); item.SetTooltipText(0, def.Name);
                item.SetText(1, days == 0 ? "Same day" : $"{days} day{(days == 1 ? "" : "s")}"); item.SetText(2, sim.PartsMarket.StockCount(id).ToString());
            }
            else
            {
                var def = _session.Content.Segments.Get(id); var state = sim.Market.FindSegment(id);
                double book = state?.PublishedBookIndex ?? 1, previous = state?.PreviousBookIndex ?? 1;
                item.SetText(0, def.Name); item.SetTooltipText(0, def.Name);
                item.SetText(1, $"{(book / Math.Max(.01, previous) - 1):+0.0%;-0.0%;0.0%}");
                item.SetText(2, $"{state?.WholesaleIndex ?? 1:0.00}x");
            }
        }
        RefreshDetails();
        _macro.Text = $"Interest rate: {sim.Market.PrimeRate:P1}.\nGas prices: {sim.Market.GasPriceIndex:0.00} times normal.\nBuyer confidence: {sim.Market.ConsumerConfidence:0.00} times normal.\nImport taxes: {sim.Market.ImportTariffIndex:0.00} times normal.\nNew guide in {sim.Calendar.DaysUntilNextBook(sim.Today)} days." + (sim.State.Rules.FreezeMarket ? " Market changes are frozen." : "");
        string newsKey = string.Join('|', sim.Market.News.Select(n => $"{n.DayIndex}:{n.Headline}"));
        if (newsKey != _newsKey)
        {
            _newsKey = newsKey;
            foreach (var child in _news.GetChildren()) { _news.RemoveChild(child); child.QueueFree(); }
            if (sim.Market.News.Count == 0) _news.AddChild(Ui.Text("No news yet.", 480, UiTheme.Muted, 13));
            foreach (var n in sim.Market.News)
                _news.AddChild(Ui.Text($"{new DealershipTycoon.Sim.Core.GameDate(n.Year, n.Month, 1).FormatMonthYear()}: {n.Headline}\n{n.Summary}", 480, null, 13));
        }
    }

    private void RefreshDetails()
    {
        var sim = _session.Sim;
        _buyOne.Visible = _buyFive.Visible = _buyReason.Visible = _parts && _selected.Length > 0;
        if (_selected.Length == 0) { _title.Text = "No matching items"; _advice.Text = "Choose another filter."; _description.Text = ""; foreach (var label in _facts.Values) label.Text = "-"; return; }
        foreach (string name in new[] { "Price guide", "Wait for an order" })
        {
            bool show = name == "Price guide" ? !_parts : _parts;
            var value = _facts[name]; value.Visible = show;
            value.GetParent().GetChild<Control>(value.GetIndex() - 1).Visible = show;
        }
        if (_parts)
        {
            var def = _session.Content.PartCategories.Get(_selected); var state = sim.PartsMarket.FindCategory(_selected);
            double index = state?.PriceIndex ?? 1; int days = state?.LeadDays ?? def.BaseLeadDays;
            long price = (long)Math.Round(def.StockUnitCost * index);
            int cap = PartsMarketState.PartsCapacity(sim), used = sim.PartsMarket.TotalStockUnits;
            _title.Text = def.Name;
            _advice.Text = cap == 0 ? "Build a parts room with Parts Shelves before buying stock."
                : state?.ActiveShockHeadline is { } shock ? $"Supply shortage: {shock}. About {Math.Max(1, state.ShockEndsDay - sim.Today)} days left."
                : days > 0 ? $"Keeping these parts in stock can avoid a {days}-day wait when a car needs them." : "Orders currently arrive the same day.";
            _description.Text = "Buying stock pays now and stores parts for future repairs. Your mechanics use stocked parts automatically.";
            _facts["Current price"].Text = $"{Ui.Money(price)} per stock unit ({index:0.00}x normal)";
            _facts["Price guide"].Text = "Not applicable to parts";
            _facts["Wait for an order"].Text = days == 0 ? "Same day" : $"{days} day{(days == 1 ? "" : "s")}";
            _facts["In your stock"].Text = $"{sim.PartsMarket.StockCount(_selected)} units. {Math.Max(0, cap - used)} storage spaces free.";
            _buyOne.Text = $"Buy 1 for {Ui.Money(price)}"; _buyFive.Text = $"Buy 5 for {Ui.Money(price * 5)}";
            string? Reason(int count) => used + count > cap ? $"Need {count} free storage spaces." : !sim.CanAfford(price * count) ? $"Need {Ui.Money(price * count)} cash." : null;
            Ui.Allow(_buyOne, Reason(1), "Buy one stock unit for future repairs."); Ui.Allow(_buyFive, Reason(5), "Buy five stock units for future repairs.");
            _buyReason.Text = Reason(1) is { } one ? $"Buy 1: {one}" : "";
            if (Reason(5) is { } five) _buyReason.Text += $"\nBuy 5: {five}";
        }
        else
        {
            var def = _session.Content.Segments.Get(_selected); var state = sim.Market.FindSegment(_selected);
            _title.Text = def.Name;
            _advice.Text = state?.DriverSummary ?? "Balanced demand";
            _description.Text = "These are price multipliers for this kind of car. 1.00x is normal; 1.10x means 10% higher. Each car's age, condition and problems still affect its actual price.";
            _facts["Current price"].Text = $"Dealers pay {state?.WholesaleIndex ?? 1:0.00}x normal";
            _facts["Price guide"].Text = $"{state?.PublishedBookIndex ?? 1:0.00}x normal";
            _facts["Wait for an order"].Text = "Not applicable to cars";
            _facts["In your stock"].Text = sim.Cars.Values.Count(c => sim.Guide.SegmentIdFor(c) == _selected).ToString() + " cars";
        }
    }
}
