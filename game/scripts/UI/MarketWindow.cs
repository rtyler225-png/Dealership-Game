using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Car and part prices, with stock purchases and a mixed parts order.</summary>
public partial class MarketWindow : HudWindow
{
    private GameSession _session = null!;
    private Tree _list = null!;
    private ColumnChooser _columns = null!;
    private static readonly string[] PriceColumns = ["Buyers", "Guide change", "Dealers pay", "Shoppers"];
    private static readonly int[] PriceWidths = [163, 122, 108, 82];
    private static readonly string[] PartColumns = ["Part type", "Order wait", "In stock", "To buy", "Target",
        "Requests 7d", "Installed 7d", "Shortages 7d", "Peak/day"];
    private static readonly int[] PartWidths = [155, 100, 80, 72, 76, 114, 114, 124, 98];
    private Control _restockPanel = null!;
    private SpinBox _target = null!, _budget = null!, _reserve = null!;
    private Button _toggleRestock = null!, _usePeak = null!;
    private Control _singleTargets = null!, _bulkTargets = null!;
    private SpinBox _batchUnits = null!;
    private CheckBox _batchPeak = null!;
    private Button _applyTargets = null!;
    private Label _batchSummary = null!;
    private Label _preview = null!;
    private Label _summary = null!, _title = null!, _advice = null!, _description = null!, _macro = null!;
    private Button _carsTab = null!, _partsTab = null!, _rowActions = null!;
    private Button _setEach = null!;
    private Label _orderCaption = null!;
    private SpinBox _orderUnits = null!;
    private Control _orderQuantity = null!, _orderPanel = null!;
    private Label _orderStatus = null!;
    private Button _buyOrder = null!, _clearOrder = null!;
    private VBoxContainer _news = null!;
    private Dictionary<string, Label> _facts = null!;
    private readonly Dictionary<string, TreeItem> _items = [];
    private readonly Dictionary<string, int> _order = [];
    private bool _parts, _orderPending;
    private long _displayedOrderCost;
    private string _selected = "", _key = "", _newsKey = "";
    private DealershipTycoon.Sim.Simulation? _lastSim;

    public void Bind(GameSession session)
    {
        _session = session;
        session.SimEventRaised += OnOrderEvent;
        _parts = OS.GetCmdlineUserArgs().Contains("--parts-tab");
        BuildFrame("Market", new Vector2(1110, 0));
        _summary = Ui.Text("", 970, UiTheme.Muted, 14); Body.AddChild(_summary);
        _carsTab = Ui.Button("Car prices", () => Switch(false));
        _partsTab = Ui.Button("Parts and stock", () => Switch(true));
        Body.AddChild(Ui.Row(8, _carsTab, _partsTab));
        _list = Ui.DataList("market-prices", PriceColumns, PriceWidths, new Vector2(551, 430),
            () => { _key = ""; Refresh(); }, out _columns);
        Ui.OnTextRowContextClick(_list, OpenRowMenu);
        _list.ItemSelected += () =>
        {
            if (_list.GetSelected() is not { } item) return;
            _selected = item.GetMetadata(0).AsString();
            SyncOrderQuantity();
            RefreshDetails();
        };
        _title = Ui.Text("", 480, UiTheme.Accent, 20);
        _advice = Ui.Text("", 450, null, 14);
        _description = Ui.Text("", 480, UiTheme.Muted, 14);
        _rowActions = Ui.ActionsButton(position => OpenRowMenu(_parts ? OrderTargets().FirstOrDefault() ?? _selected : _selected, position));
        _orderUnits = new NumberBox { Name = "PartsOrderUnits", MinValue = 0, MaxValue = 10, SelectAllOnFocus = true, UpdateOnTextChanged = true };
        _orderUnits.ValueChanged += SetOrderQuantity;
        _orderCaption = Ui.Label("Units to order");
        _setEach = Ui.Button("Set each", () => SetOrderQuantity(_orderUnits.Value),
            "The selected types have different quantities. Apply the displayed quantity to every selected type.");
        _orderQuantity = Ui.WrappingRow(8, _orderCaption, _orderUnits, _setEach);
        _orderStatus = Ui.Text("", 420, UiTheme.Muted, 13);
        _buyOrder = Ui.Button("Buy order", SubmitOrder);
        _clearOrder = Ui.Button("Clear order", ClearOrder);
        _orderPanel = Ui.Column(6, Ui.Row(8, _buyOrder, _clearOrder), _orderStatus);
        var details = Ui.Column(8, Ui.Row(8, _title, _rowActions), Ui.Callout(_advice, UiTheme.Accent), _description,
            Ui.Facts(out _facts, "Current price", "Price guide", "Wait for an order", "In your stock"),
            _orderQuantity);
        Ui.WrapFactValues(_facts.Values);
        _restockPanel = Ui.Section("Automatic parts orders", false, out var rules);
        details.AddChild(_restockPanel);
        SpinBox Field(string name, int min, int max)
        {
            var box = new NumberBox { Name = name, MinValue = min, MaxValue = max, SelectAllOnFocus = true,
                CustomMinimumSize = new Vector2(144, 0) };
            box.ValueChanged += _ => SaveRestock(false);
            return box;
        }
        _target = Field("StockTarget", 0, 999);
        _budget = Field("RestockBudget", 1, 1_000_000);
        _reserve = Field("RestockReserve", 0, 100_000_000);
        rules.AddChild(Ui.Text("Ctrl-click or Shift-click to edit several types. Ctrl+A selects all. Zero clears a target. Spending limits cover all types.", 300, UiTheme.Muted, 13));
        _usePeak = Ui.Button("Use peak daily demand", () =>
        {
            var sim = _session.Sim;
            if (!sim.State.Rules.PartsRestock.Enabled && _parts && _selected.Length > 0)
            {
                int peak = sim.PartsMarket.RecentUsage(_selected, sim.Today).PeakRequests;
                if (peak > 0) _target.Value = peak;
            }
        });
        _singleTargets = Ui.Column(6, Ui.Row(6, Ui.Label("Target for this type"), _target), _usePeak);
        rules.AddChild(_singleTargets);
        _batchUnits = new NumberBox { Name = "BatchStockTarget", MinValue = 0, MaxValue = 999, Value = 1,
            SelectAllOnFocus = true, CustomMinimumSize = new Vector2(120, 0) };
        _batchPeak = new CheckBox { Text = "Use each type’s peak demand" };
        _batchSummary = Ui.Text("", 300, UiTheme.Muted, 13);
        _applyTargets = Ui.Button("Review target changes", ReviewTargets);
        _bulkTargets = Ui.Column(6, Ui.Row(6, Ui.Label("Target per type"), _batchUnits), _batchPeak,
            _batchSummary, _applyTargets, Ui.Button("Clear selection", () => Ui.TableSelection(_list).Set([])));
        rules.AddChild(_bulkTargets);
        Ui.TableSelection(_list).Changed += () => { if (_parts) SyncOrderQuantity(); RefreshBatch(); };
        _batchUnits.ValueChanged += _ => RefreshBatch();
        _batchPeak.Toggled += _ => RefreshBatch();
        rules.AddChild(Ui.Row(6, Ui.Label("Daily budget ($)"), _budget));
        rules.AddChild(Ui.Row(6, Ui.Label("Keep in cash ($)"), _reserve));
        _preview = Ui.Text("", 300, UiTheme.Muted, 13);
        rules.AddChild(_preview);
        _toggleRestock = Ui.Button("", () => SaveRestock(true));
        rules.AddChild(_toggleRestock);
        rules.AddChild(Ui.Button("View automatic orders", () => session.FollowLink("market", "catalog",
            () => session.ShowWikiPage("db:WorldLog:Automatic%20parts%20order"))));
        details.AddChild(Ui.Section("Economy and price guide", false, out var economy));
        _macro = Ui.Text("", 480, UiTheme.Muted, 13); economy.AddChild(_macro);
        economy.AddChild(Ui.WrappingRow(8,
            Ui.Button("Credit & bank loans", () => _session.FollowLink("market", "finances", () => _session.ShowCredit())),
            Ui.Button("City & Demographics", () => _session.FollowLink("market", "analytics", () => _session.ShowAnalyticsTab(4)))));
        details.AddChild(Ui.Section("News", false, out _news));
        Body.AddChild(Ui.ListAndDetails(Ui.Column(8, _list, _orderPanel), details, 520, 470));
    }

    private void OpenRowMenu(string id, Vector2 position)
    {
        if (!_items.ContainsKey(id)) return;
        var sim = _session.Sim;
        var options = new List<ContextOption>
        {
            new("View market details", () =>
            {
                if (!_items.TryGetValue(id, out var item)) return;
                Ui.TableSelection(_list).Set([id]);
                item.Select(0);
                _selected = id;
                SyncOrderQuantity();
                RefreshDetails();
            }),
            new("Open in Wiki", () => _session.FollowLink("market", "catalog", () => _session.ShowWikiPage((_parts ? "part:" : "market:") + id))),
        };
        if (_parts)
        {
            var picks = SelectedParts();
            string[] targets = picks.Contains(id) ? picks : [id];
            foreach (int quantity in new[] { 1, 5 })
            {
                bool group = targets.Length > 1;
                string amount = group ? $"{quantity} each ({targets.Length} types)" : quantity.ToString();
                var basket = targets.ToDictionary(key => key, _ => quantity);
                var quote = OrderPartsStockCommand.Quote(sim, basket);
                options.Add(new($"Buy {amount} for {Ui.Money(quote.Cost)}",
                    () => _session.Issue(group ? new OrderPartsStockCommand(basket, quote.Cost)
                        : new BuyPartsStockCommand(id, quantity, quote.Cost)),
                    _orderPending ? "Wait for the current order." : quote.BlockedReason,
                    group ? $"Buy {quote.Units} parts across {targets.Length} types for {Ui.Money(quote.Cost)} now? Your draft order stays separate." : null));
                options.Add(new($"Add {amount} to order", () =>
                {
                    if (_orderPending || !_parts) return;
                    foreach (string key in targets) _order[key] = _order.GetValueOrDefault(key) + quantity;
                    SyncOrderQuantity();
                    RefreshOrder();
                }, _orderPending ? "Wait for the current order."
                    : targets.Any(key => _order.GetValueOrDefault(key) + quantity > PartsMarketState.PartsCapacity(sim))
                        ? "There isn't enough shelf space." : null));
            }
        }
        _session.ShowContextMenu(position, options);
    }

    private void Switch(bool parts)
    {
        _parts = parts; _selected = ""; _key = ""; Refresh();
    }

    /// <summary>Opens Car prices (false) or Parts and stock (true).</summary>
    public void ShowTab(bool parts)
    {
        if (_parts != parts) Switch(parts);
        else Refresh();
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        bool parts = _parts;
        string selected = _selected;
        var restoreList = Ui.CaptureTableReturn(_list);
        return () =>
        {
            _parts = parts;
            _selected = selected;
            _key = "";
            Refresh();
            restoreList();
        };
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (!ReferenceEquals(sim, _lastSim))
        {
            _lastSim = sim; _key = ""; _newsKey = ""; _selected = "";
            Ui.TableSelection(_list).Set([]);
            _batchUnits.SetValueNoSignal(1);
            _batchPeak.SetPressedNoSignal(false);
            _order.Clear();
            _orderPending = false;
        }
        _orderPanel.Visible = _parts;
        _carsTab.Modulate = !_parts ? UiTheme.Accent : Colors.White;
        _partsTab.Modulate = _parts ? UiTheme.Accent : Colors.White;
        int cap = PartsMarketState.PartsCapacity(sim);
        _summary.Text = _parts ? $"{sim.PartsMarket.TotalStockUnits} available · {PartsMarketState.ReservedKits(sim)} reserved · {cap} stock spaces · Automatic orders {(sim.State.Rules.PartsRestock.Enabled ? "on" : "off")}"
            : $"New price guide in {sim.Calendar.DaysUntilNextBook(sim.Today)} days. Shoppers is the share walking in for each kind of car; {1 - Demographics.ShoppersWithAWant:P0} are open to anything.";
        var ids = _parts ? _session.Content.PartCategories.OrderBy(c => c.Name).Select(c => c.Id).ToList()
            : _session.Content.Segments.Select(segment => segment.Id).ToList();
        string key = $"{_parts}|" + string.Join(',', ids);
        if (key != _key)
        {
            _columns.SetLayout(_parts ? "market-parts" : "market-prices", _parts ? PartColumns : PriceColumns,
                _parts ? PartWidths : PriceWidths, defaultColumns: _parts ? 5 : PriceColumns.Length);
            _key = key; _list.Clear(); _items.Clear();
            var root = _list.CreateItem();
            if (!ids.Contains(_selected)) _selected = ids.FirstOrDefault() ?? "";
            foreach (string id in ids)
            {
                var item = _list.CreateItem(root); item.SetMetadata(0, id); _items[id] = item;
                if (id == _selected) item.Select(0);
            }
            Ui.RestoreTableSelection(_list);
            SyncOrderQuantity();
        }
        foreach (string id in ids)
        {
            var item = _items[id];
            if (_parts)
            {
                var def = _session.Content.PartCategories.Get(id); var state = sim.PartsMarket.FindCategory(id);
                int days = state?.LeadDays ?? def.BaseLeadDays;
                _columns.Set(item, 0, def.Name, tip: def.Name);
                _columns.Set(item, 1, days == 0 ? "Same day" : $"{days} day{(days == 1 ? "" : "s")}", sortValue: days);
                _columns.Set(item, 2, sim.PartsMarket.StockCount(id).ToString());
                int target = sim.State.Rules.PartsRestock.Targets.GetValueOrDefault(id);
                _columns.Set(item, 4, target == 0 ? "—" : target.ToString(), sortValue: target);
                var usage = sim.PartsMarket.RecentUsage(id, sim.Today);
                _columns.Set(item, 5, usage.Requests.ToString(), tip: "Kit requests in the last seven days, including today.", sortValue: usage.Requests);
                _columns.Set(item, 6, usage.Installed.ToString(), tip: "Kits installed from your stock in the last seven days.", sortValue: usage.Installed);
                _columns.Set(item, 7, usage.Shortages.ToString(), tip: "Requests that required a delivery in the last seven days.", sortValue: usage.Shortages);
                _columns.Set(item, 8, usage.PeakRequests.ToString(), tip: "Most kit requests on a single day in the last seven days.", sortValue: usage.PeakRequests);
            }
            else
            {
                var def = _session.Content.Segments.Get(id); var state = sim.Market.FindSegment(id);
                double book = state?.PublishedBookIndex ?? 1, previous = state?.PreviousBookIndex ?? 1;
                _columns.Set(item, 0, def.Name, tip: def.Name);
                double change = book / Math.Max(.01, previous) - 1;
                double wholesale = state?.WholesaleIndex ?? 1;
                _columns.Set(item, 1, $"{change:+0.0%;-0.0%;0.0%}", sortValue: change);
                _columns.Set(item, 2, $"{wholesale:0.00}x", sortValue: wholesale);
                double share = Demographics.ShareOfShoppers(_session.Content, sim.Market, id);
                _columns.Set(item, 3, $"{share:P0}", tip: $"About {share:P0} of today's shoppers are after a {def.Car}.", sortValue: share);
            }
        }
        if (_parts) RefreshOrder();
        RefreshDetails();
        double prime = BankLoans.EffectivePrimeRate(sim);
        double floorApr = BankLoans.FloorplanApr(sim.Ledger.CreditScore, prime);
        _macro.Text = $"Typical budget of a shopper open to anything: {Ui.Money((long)Math.Round(sim.TypicalBuyerBudget))}.\n"
            + $"Prime rate: {prime:P1} (your floorplan: {floorApr:P1} APR at {sim.Ledger.CreditScore} credit).\n"
            + $"Gas prices: {sim.Market.GasPriceIndex:0.00} times normal.\n"
            + $"Buyer confidence: {sim.Market.ConsumerConfidence:0.00} times normal.\nImport taxes: {sim.Market.ImportTariffIndex:0.00} times normal.\n"
            + $"City corridor: {sim.City.TotalPopulation:N0} residents · {DealershipTycoon.Sim.City.CitySystem.CurrentRoadTrafficPerHour(sim):0}/hr road traffic · {DealershipTycoon.Sim.City.CitySystem.OverallDealershipFleetShare(sim):P1} local fleet share.\n"
            + $"New guide in {sim.Calendar.DaysUntilNextBook(sim.Today)} days."
            + (sim.State.Rules.FreezeMarket ? " Market changes are frozen." : "");
        string newsKey = string.Join('|', sim.Market.News.Select(n => $"{n.DayIndex}:{n.Headline}"));
        if (newsKey != _newsKey)
        {
            _newsKey = newsKey;
            foreach (var child in _news.GetChildren()) { _news.RemoveChild(child); child.QueueFree(); }
            if (sim.Market.News.Count == 0) _news.AddChild(Ui.Text("No news yet.", 180, UiTheme.Muted, 13));
            foreach (var n in sim.Market.News)
                _news.AddChild(Ui.Text($"{new DealershipTycoon.Sim.Core.GameDate(n.Year, n.Month, 1).FormatMonthYear()}: {n.Headline}\n{n.Summary}", 180, null, 13));
        }
    }

    /// <summary>Hides a fact and its label where it doesn't apply, to cars or to parts.</summary>
    private void ShowFact(string name, bool show)
    {
        var value = _facts[name];
        value.Visible = show;
        ((Control)value.GetParent().GetChild(value.GetIndex() - 1)).Visible = show;
    }

    private string[] SelectedParts() => Ui.TableSelection(_list).Picked.Where(_items.ContainsKey)
        .OrderBy(id => _session.Content.PartCategories.Get(id).Name).ToArray();

    private PartsReplenishment ProposedTargets(string[] ids) => _session.Sim.State.Rules.PartsRestock
        .WithTargets(_session.Sim, ids, _batchPeak.ButtonPressed ? null : (int)_batchUnits.Value);

    private void RefreshBatch()
    {
        if (!_parts) return;
        var ids = SelectedParts();
        var sim = _session.Sim;
        var current = sim.State.Rules.PartsRestock;
        _toggleRestock.Disabled = !current.Enabled && current.Targets.Count == 0;
        _singleTargets.Visible = ids.Length < 2;
        _bulkTargets.Visible = !_singleTargets.Visible;
        if (ids.Length < 2) return;
        _batchUnits.Editable = !current.Enabled && !_batchPeak.ButtonPressed;
        _batchPeak.Disabled = current.Enabled;
        if (current.Enabled)
        {
            _batchSummary.Text = $"{ids.Length} selected. Stop automatic orders to edit targets.";
            _applyTargets.Disabled = true;
            return;
        }
        var proposed = ProposedTargets(ids);
        int changes = ids.Count(id => proposed.Targets.GetValueOrDefault(id) != current.Targets.GetValueOrDefault(id));
        _applyTargets.Disabled = changes == 0;
        if (changes > 0) _toggleRestock.Disabled = true;
        var preview = proposed.Preview(sim);
        _batchSummary.Text = $"{ids.Length} selected · {changes} changes. "
            + (_batchPeak.ButtonPressed ? "Types with no requests keep their targets. " : "")
            + $"Proposed order across all types · {Ui.Money(preview.Cost)}. {preview.Status}";
    }

    private void ReviewTargets()
    {
        var sim = _session.Sim;
        var current = sim.State.Rules.PartsRestock;
        var ids = SelectedParts();
        if (!_parts || current.Enabled || ids.Length < 2) return;
        var proposed = ProposedTargets(ids);
        var changes = ids.Where(id => current.Targets.GetValueOrDefault(id) != proposed.Targets.GetValueOrDefault(id))
            .Select(id => $"{sim.Content.PartCategories.Get(id).Name}   {current.Targets.GetValueOrDefault(id)} → {proposed.Targets.GetValueOrDefault(id)}").ToArray();
        if (changes.Length == 0) return;
        string message = $"Change {changes.Length} stock targets?\n" + string.Join("\n", changes)
            + $"\nEstimated order across all types · {Ui.Money(proposed.Preview(sim).Cost)}.\nAutomatic orders will stay off.";
        _session.RequestConfirm(message, () =>
        {
            if (_session.Sim != sim || !ReferenceEquals(current, sim.State.Rules.PartsRestock)) return;
            _session.Issue(new SetPartsReplenishmentCommand(proposed));
            sim.ProcessCommands();
            Ui.TableSelection(_list).Set([]);
            Refresh();
        });
    }

    private void SaveRestock(bool toggle)
    {
        if (!_parts || _selected.Length == 0) return;
        var sim = _session.Sim;
        var rule = sim.State.Rules.PartsRestock;
        if (rule.Enabled && !toggle) return;
        if (!toggle && !_bulkTargets.Visible) rule = rule.WithTargets(sim, [_selected], (int)_target.Value);
        _session.Issue(new SetPartsReplenishmentCommand(rule with { Enabled = toggle && !rule.Enabled,
            DailyBudget = (long)_budget.Value, CashReserve = (long)_reserve.Value }));
        sim.ProcessCommands();
        Refresh();
    }

    private void RefreshRestock()
    {
        RefreshBatch();
        var sim = _session.Sim;
        var rule = sim.State.Rules.PartsRestock;
        _target.SetValueNoSignal(rule.Targets.GetValueOrDefault(_selected));
        _budget.SetValueNoSignal(rule.DailyBudget);
        _reserve.SetValueNoSignal(rule.CashReserve);
        _target.Editable = _budget.Editable = _reserve.Editable = !rule.Enabled;
        int peak = sim.PartsMarket.RecentUsage(_selected, sim.Today).PeakRequests;
        _usePeak.Text = peak == 0 ? "Use peak daily demand" : $"Use peak daily demand · {peak}";
        Ui.Allow(_usePeak, rule.Enabled ? "Stop automatic orders to edit targets."
            : peak == 0 ? "No requests recorded in the last seven days."
            : peak == _target.Value ? "The target already matches peak demand." : null,
            "Set this target to the busiest day's requests. This does not place an order.");
        _toggleRestock.Text = rule.Enabled ? "Stop automatic orders" : "Enable automatic orders";
        var (order, cost, status) = rule.Preview(sim);
        string lines = string.Join(", ", order.Select(t => $"{t.Value} × {sim.Content.PartCategories.Get(t.Key).Name}"));
        _preview.Text = $"Saved targets at current prices · {Ui.Money(cost)}" + (lines.Length > 0 ? $" for {lines}" : "") + $". {status}\n"
            + "Lowest stock first. Orders recalculate at midnight after bills. " + (rule.Enabled ? "Stop to edit." : "Automatic orders are off.");
    }

    private string[] OrderTargets()
    {
        var ids = SelectedParts();
        return ids.Length > 0 || !_items.ContainsKey(_selected) ? ids : [_selected];
    }

    private void SyncOrderQuantity()
    {
        if (!_parts) return;
        var ids = OrderTargets();
        int units = ids.Length == 0 ? 0 : _order.GetValueOrDefault(ids[0]);
        bool mixed = ids.Any(id => _order.GetValueOrDefault(id) != units);
        _orderCaption.Text = ids.Length > 1 ? $"Units each ({ids.Length} types)" : "Units to order";
        _setEach.Visible = mixed;
        if (mixed) _orderCaption.Text += " · mixed";
        _orderUnits.SetValueNoSignal(0);
        _orderUnits.MaxValue = Math.Max(units, PartsMarketState.PartsCapacity(_session.Sim));
        _orderUnits.SetValueNoSignal(units);
    }

    private void SetOrderQuantity(double value)
    {
        if (!_parts || _orderPending || _selected.Length == 0) return;
        int units = (int)value;
        foreach (string id in OrderTargets())
        {
            if (units > 0) _order[id] = units;
            else _order.Remove(id);
        }
        if (_setEach.Visible)
        {
            _setEach.Visible = false;
            _orderCaption.Text = $"Units each ({OrderTargets().Length} types)";
        }
        RefreshOrder();
    }

    private void RefreshOrder()
    {
        var quote = OrderPartsStockCommand.Quote(_session.Sim, _order);
        _displayedOrderCost = quote.Cost;
        foreach (var (id, item) in _items)
            _columns.Set(item, 3, _order.TryGetValue(id, out int units) ? units.ToString() : "");

        _buyOrder.Text = quote.Units == 0 ? "Buy order" : $"Buy {quote.Units} for {Ui.Money(quote.Cost)}";
        _orderStatus.Text = _orderPending ? "Placing order…" : quote.BlockedReason ?? $"{quote.FreeSpaces - quote.Units} storage spaces free after purchase.";
        Ui.Allow(_buyOrder, _orderPending ? "Order in progress." : quote.BlockedReason, "Buy all parts in this order.");
        _clearOrder.Disabled = _orderPending || _order.Count == 0;
        _setEach.Disabled = _orderPending;
        _orderUnits.Editable = !_orderPending;
    }

    private void SubmitOrder()
    {
        if (_orderPending) return;

        long maxCost = _displayedOrderCost;
        if (_orderUnits.GetLineEdit().HasFocus())
        {
            double previousValue = _orderUnits.Value;
            _orderUnits.Apply();
            // Show the revised total before charging for a quantity the player was still typing.
            if (_orderUnits.Value != previousValue) return;
        }
        var quote = OrderPartsStockCommand.Quote(_session.Sim, _order);
        if (quote.BlockedReason is not null) return;

        _orderPending = true;
        _session.Issue(new OrderPartsStockCommand(new Dictionary<string, int>(_order), maxCost));
        RefreshOrder();
    }

    private void ClearOrder()
    {
        _order.Clear();
        SyncOrderQuantity();
        if (_parts) RefreshOrder();
    }

    private void OnOrderEvent(SimEvent simEvent)
    {
        if (!_orderPending) return;
        if (simEvent is PartsStockOrderPlaced { Automatic: false })
        {
            _orderPending = false;
            ClearOrder();
            Refresh();
        }
        else if (simEvent is CommandRejected { Command: nameof(OrderPartsStockCommand) })
        {
            _orderPending = false;
            Refresh();
        }
    }

    private void RefreshDetails()
    {
        var sim = _session.Sim;
        _rowActions.Visible = _selected.Length > 0;
        _orderQuantity.Visible = _parts && _selected.Length > 0;
        _restockPanel.Visible = _orderQuantity.Visible;
        if (_restockPanel.Visible) RefreshRestock();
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
            long price = OrderPartsStockCommand.UnitPrice(sim, def);
            int cap = PartsMarketState.PartsCapacity(sim), used = sim.PartsMarket.TotalStockUnits + PartsMarketState.ReservedKits(sim);
            _orderUnits.MaxValue = Math.Max(cap, _order.GetValueOrDefault(_selected));
            _title.Text = def.Name;
            _advice.Text = cap == 0 ? "Build a parts room with Parts Shelves before buying stock."
                : state?.ActiveShockHeadline is { } shock ? $"Supply shortage: {shock}. About {Math.Max(1, state.ShockEndsDay - sim.Today)} days left."
                : days > 0 ? $"Keeping these parts in stock can avoid a {days}-day wait when a car needs them." : "Orders currently arrive the same day.";
            var usage = sim.PartsMarket.RecentUsage(_selected, sim.Today);
            _description.Text = $"Last 7 days · {usage.Requests} kit requests · {usage.Installed} installed from stock · {usage.Shortages} shortages.\n"
                + $"Peak daily demand · {usage.PeakRequests}."
                + (usage.Shortages > 0 ? $" Longest delivery estimate · {usage.LongestWait} {(usage.LongestWait == 1 ? "day" : "days")}." : "")
                + " Mechanics check stock for parts that would take time to arrive.";
            _facts["Current price"].Text = $"{Ui.Money(price)} per stock unit ({index:0.00}x normal)";
            ShowFact("Price guide", false);
            ShowFact("Wait for an order", true);
            _facts["Wait for an order"].Text = days == 0 ? "Same day" : $"{days} day{(days == 1 ? "" : "s")}";
            _facts["In your stock"].Text = $"{sim.PartsMarket.StockCount(_selected)} available · {PartsMarketState.ReservedKits(sim, _selected)} reserved · {Math.Max(0, cap - used)} spaces free";
        }
        else
        {
            var def = _session.Content.Segments.Get(_selected); var state = sim.Market.FindSegment(_selected);
            _title.Text = $"{def.Name} buyers";
            _advice.Text = state?.DriverSummary ?? "Balanced demand";
            _description.Text = $"{def.Wants} Their typical budget is {Ui.Money(MarketGuide.RoundTo(sim.TypicalBudgetFor(_selected), 100))}.\n"
                + "Prices are multipliers against the long-run average; each car's age, condition and faults still set its own price.";
            _facts["Current price"].Text = $"Dealers pay {state?.WholesaleIndex ?? 1:0.00}x normal";
            _facts["Price guide"].Text = $"{state?.PublishedBookIndex ?? 1:0.00}x normal";
            ShowFact("Price guide", true);
            ShowFact("Wait for an order", false);
            _facts["In your stock"].Text = sim.Cars.Values.Count(c => sim.Guide.SegmentIdFor(c) == _selected).ToString() + " cars";
        }
    }
}
