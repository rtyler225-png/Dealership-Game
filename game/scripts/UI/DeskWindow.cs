using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Game.Building;
using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Live work that needs the owner and a short trading history drawn from the saved ledger.</summary>
public sealed partial class DeskWindow : HudWindow
{
    private enum WorkUrgency { Urgent, Action, Review }
    private enum WorkKind { Money, Loan, Deal, PrivateSeller, DisplayParking, ReviewStock, Restock, Arbitration, Repair, Parking, Battery, Pricing, Staff, Hiring, Aging }
    private readonly record struct WorkKey(WorkKind Kind, int Id);
    private sealed record Work(WorkKey Key, WorkUrgency Urgency, string Issue, string Subject, string Detail);
    private readonly record struct MetricCard(PanelContainer Panel, Label Value, Label Note);

    private GameSession _session = null!;
    private TabContainer _pages = null!;
    private Tree _workList = null!, _days = null!, _transactions = null!;
    private ColumnChooser _workColumns = null!, _dayColumns = null!, _transactionColumns = null!;
    private MetricCard _cashCard, _stockCard, _floorCard, _retailCard;
    private Label _subject = null!, _selectedWork = null!, _selectedDay = null!, _queueEmpty = null!;
    private Label _workBadge = null!, _workSummary = null!;
    private PanelContainer _workCard = null!;
    private ScrollContainer _workDetails = null!;
    private OptionButton _filter = null!;
    private Button _review = null!, _locate = null!, _jump = null!, _jumpAll = null!, _reprice = null!, _repriceAll = null!;
    private IReadOnlyList<Work> _work = [];
    private string _selectedKey = string.Empty;
    private int? _pastDay;
    private int? _displayedDay;
    private (int Day, int Disposals, int Entries)? _historyKey;
    private bool _rebuilding;

    private static readonly (string Label, WorkKind[] Kinds)[] Filters =
    [
        ("All work", []),
        ("Deals", [WorkKind.Deal, WorkKind.PrivateSeller]),
        ("Inventory", [WorkKind.DisplayParking, WorkKind.ReviewStock, WorkKind.Restock,
            WorkKind.Arbitration, WorkKind.Parking, WorkKind.Battery, WorkKind.Pricing, WorkKind.Aging]),
        ("Repairs", [WorkKind.Repair]),
        ("Staff", [WorkKind.Staff, WorkKind.Hiring]),
        ("Money", [WorkKind.Money, WorkKind.Loan]),
    ];

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Dealership Desk", new Vector2(930, 0));
        Body.AddChild(Ui.Row(10,
            Metric("Cash", out _cashCard),
            Metric("Cars on sale", out _stockCard),
            Metric("Shoppers on lot", out _floorCard),
            Metric("Sold today", out _retailCard)));
        _pages = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        Body.AddChild(_pages);
        BuildWorkPage();
        BuildHistoryPage();
        BuildSalesPage();
        _pages.TabChanged += _ => { Refresh(); FitVisibleTableColumns(); };
        session.SalesFloorRequested += personId =>
        {
            ShowSalesFloor(personId);
            session.ShowWindow("desk");
        };
        session.SimulationReplaced += () =>
        {
            _work = [];
            _workList.Clear();
            _selectedKey = string.Empty;
            _pastDay = null;
            _displayedDay = null;
            _historyKey = null;
            _filter.Select(0);
            _pages.CurrentTab = 0;
            ResetSalesPage();
        };
        if (OS.GetCmdlineUserArgs().Contains("--select-transaction")) _pages.CurrentTab = 1;
    }

    private static Control Metric(string title, out MetricCard card)
    {
        var value = Ui.Label(string.Empty, UiTheme.TextPrimary, 20);
        var note = Ui.Label(string.Empty, UiTheme.Muted, 12);
        note.ClipText = true;
        note.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        var panel = Ui.Callout(Ui.Column(1, Ui.Label(title, UiTheme.Muted, 12), value, note), UiTheme.PanelBorder);
        panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        card = new MetricCard(panel, value, note);
        return panel;
    }

    private static void SetCard(MetricCard card, string value, string note, Color valueColor, Color borderColor, string? tip = null)
    {
        card.Value.Text = value;
        card.Value.Modulate = valueColor;
        card.Note.Text = note;
        card.Panel.TooltipText = tip ?? string.Empty;
        if (card.Panel.GetThemeStylebox("panel") is StyleBoxFlat style)
        {
            style.BorderColor = borderColor;
        }
    }

    private static Color UrgencyColor(WorkUrgency urgency) => urgency switch
    {
        WorkUrgency.Urgent => UiTheme.Negative,
        WorkUrgency.Action => UiTheme.Accent,
        _ => UiTheme.Mixed,
    };

    private static string UrgencyLabel(WorkUrgency urgency) => urgency switch
    {
        WorkUrgency.Urgent => "URGENT",
        WorkUrgency.Action => "ACTION NEEDED",
        _ => "REVIEW",
    };

    private void BuildWorkPage()
    {
        _filter = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var filter in Filters) _filter.AddItem(filter.Label);
        _filter.ItemSelected += _ => RefreshWork();
        _workList = Ui.DataList("desk-work", ["Action needed", "Car, person or area"], [170, 290],
            new Vector2(490, 300), RefreshWork, out _workColumns);
        _workList.ItemSelected += () =>
        {
            if (_rebuilding) return;
            _selectedKey = _workList.GetSelected()?.GetMetadata(0).AsString() ?? string.Empty;
            RefreshWorkDetail();
        };
        Ui.OnRowDoubleClick(_workList, key =>
        {
            if (FindWork(key.AsString()) is { } work) Review(work);
        });
        Ui.OnTextRowContextClick(_workList, (key, position) =>
        {
            if (FindWork(key) is not { } work) return;
            var options = new List<ContextOption> { new(ReviewLabel(work), () => Review(work)) };
            if (MapAction(work) is { } locate) options.Add(new("Show on lot", locate));
            if (work.Key.Kind == WorkKind.Battery) options.Add(new("Jump-start car", () => JumpStart(work.Key.Id)));
            if (work.Key.Kind == WorkKind.Pricing) options.Add(new(RepriceLabel(1), () => Reprice([work.Key.Id])));
            if (work.Key.Kind == WorkKind.Deal && _session.Sim.FindDeal(work.Key.Id) is { Status: DealStatus.Open } deal)
                options.Add(new("Show customer on lot", () => _session.LocatePerson(deal.CustomerPersonId)));
            _session.ShowContextMenu(position, options);
        });

        _workBadge = Ui.Label(string.Empty, UiTheme.Accent, 12);
        _subject = Ui.Text(string.Empty, 238, UiTheme.TextPrimary, 20);
        _selectedWork = Ui.Text(string.Empty, 238, UiTheme.Muted, 15);
        _review = UiTheme.Primary(Ui.Button(string.Empty, () =>
        {
            if (FindWork(_selectedKey) is { } work) Review(work);
        }));
        _locate = Ui.Button("Show on lot", () =>
        {
            if (FindWork(_selectedKey) is { } work) MapAction(work)?.Invoke();
        });
        _jump = Ui.Button("Jump-start car", () =>
        {
            if (FindWork(_selectedKey) is { Key.Kind: WorkKind.Battery } work) JumpStart(work.Key.Id);
        });
        _jumpAll = Ui.Button(string.Empty, () =>
        {
            int[] ids = _work.Where(item => item.Key.Kind == WorkKind.Battery && IsBatteryTask(item.Key.Id)).Select(item => item.Key.Id).ToArray();
            if (ids.Length > 0) _session.Issue(new JumpStartCarsCommand(ids));
        }, "Jump-start flat batteries in the current queue results.");
        _reprice = Ui.Button(string.Empty, () =>
        {
            if (FindWork(_selectedKey) is { Key.Kind: WorkKind.Pricing } work) Reprice([work.Key.Id]);
        });
        _repriceAll = Ui.Button(string.Empty, () =>
            Reprice(_work.Where(item => item.Key.Kind == WorkKind.Pricing).Select(item => item.Key.Id).ToArray()),
            "Set every overpriced car in the current queue results to the guide price plus your usual markup.");
        _workCard = Ui.Callout(Ui.Column(8, _workBadge, _subject, _selectedWork, _review, _locate, _jump, _reprice), UiTheme.Accent);
        var workRow = Ui.ListAndDetails(_workList, _workCard, 265, 0, out _workDetails);
        _queueEmpty = Ui.Text(string.Empty, 450, UiTheme.Muted, 15);
        _queueEmpty.CustomMinimumSize = new Vector2(450, 200);
        _workSummary = Ui.Label(string.Empty, UiTheme.Muted, 13);
        var page = Ui.Column(8, Ui.WrappingRow(6, _filter, _workSummary, _jumpAll, _repriceAll), _queueEmpty, workRow);
        page.Name = "Needs attention";
        _pages.AddChild(page);
    }

    private void BuildHistoryPage()
    {
        _days = Ui.DataList("desk-days", ["Day", "Retail", "Gross", "Cash change"], [110, 64, 72, 114],
            new Vector2(388, 262), () => { _historyKey = null; RefreshHistory(); }, out _dayColumns);
        _days.ItemSelected += () =>
        {
            if (_rebuilding || _days.GetSelected() is not { } item) return;
            int day = item.GetMetadata(0).AsInt32();
            _pastDay = day == _session.Sim.Today ? null : day;
            RefreshDay(day);
        };
        _selectedDay = Ui.Text(string.Empty, 335, UiTheme.Muted, 14);
        _transactions = Ui.DataList("desk-transactions", ["Car or payment", "Type", "Amount"], [190, 96, 82],
            new Vector2(400, 150), () => RefreshDay(_pastDay ?? _session.Sim.Today), out _transactionColumns);
        var money = Ui.Button("Open Money", () => Follow("finances", () => _session.ShowWindow("finances")));
        var analytics = Ui.Button("Open Analytics", () => Follow("analytics", () => _session.ShowWindow("analytics")));
        var historyDetail = Ui.Column(6, _selectedDay,
            Ui.VerticalSplit(_transactions, BuildTransactionCard(), preferredBottomHeight: 116, topMinHeight: 100, bottomMinHeight: 68));
        historyDetail.SizeFlagsVertical = SizeFlags.ExpandFill;
        var historyRow = Ui.ListAndDetails(_days, historyDetail, 475, 262, out _, minimumDetailsWidth: 416);
        var page = Ui.Column(8, Ui.Row(8, Ui.Text("Last seven days. Gross is retail sales less the cost of those cars.", 510, UiTheme.Muted, 14), money, analytics), historyRow);
        page.Name = "Trading history";
        _pages.AddChild(page);
    }

    public void ShowTradingDay(int day)
    {
        int today = _session.Sim.Today;
        if (day < today - 6)
        {
            _session.Notify("That theft is outside the Desk’s seven-day history. Check Cars sold in Money for older records.");
            return;
        }
        _pastDay = day < today ? day : null;
        _historyKey = null;
        _pages.CurrentTab = 1;
        RefreshHistory();
        _session.ShowWindow("desk");
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var outlook = sim.GetCashOutlook();
        bool bankrupt = sim.State.Rules.Bankrupt && !sim.State.Rules.Sandbox;
        int daysLeft = Math.Max(1, sim.Content.Balance.Career.BankruptcyDaysNegativeCash - sim.Ledger.DaysNegativeCash);
        Color cashColor = bankrupt || sim.Ledger.Cash < 0 ? UiTheme.Negative
            : !sim.State.Rules.Sandbox && outlook.CashAfterBills < 0 ? UiTheme.Mixed
            : UiTheme.Positive;
        string cashNote = bankrupt ? "Bankrupt"
            : sim.Ledger.Cash < 0 ? $"Negative · {daysLeft}d left"
            : $"7d bills: {Ui.Money(outlook.Bills)}";
        SetCard(_cashCard, Ui.Money(sim.Ledger.Cash), cashNote, cashColor, cashColor,
            $"Cash after 7d bills: {Ui.Money(outlook.CashAfterBills)} · Credit room: {Ui.Money(BankLoans.MaxBorrowable(sim))}");

        int onSale = sim.Cars.Values.Count(sim.IsForSale);
        int overflow = sim.Cars.Values.Count(c => c.Status == CarStatus.OnStall && !c.IsServiceVehicle && !c.HeldOffSale
            && !sim.IsAwaitingRepair(c) && sim.World.FindStall(c.StallId) is { Role: not StallRole.Display });
        int inShop = sim.Cars.Values.Count(c => c.Status is CarStatus.InRecon or CarStatus.Sublet || sim.IsAwaitingRepair(c));
        Color stockColor = onSale == 0 ? UiTheme.Negative
            : onSale < 3 || (sim.SaleSpaces >= 6 && onSale * 10 < sim.SaleSpaces * 4) || overflow > 0 ? UiTheme.Mixed
            : UiTheme.Positive;
        string stockNote = sim.SaleSpaces == 0 ? "No display spaces"
            : overflow > 0 ? $"{overflow} overflow waiting"
            : inShop > 0 ? $"{inShop} in repair shop"
            : $"{sim.Cars.Count} total in stock";
        SetCard(_stockCard, sim.SaleSpaces > 0 ? $"{onSale} / {sim.SaleSpaces}" : onSale.ToString(), stockNote, stockColor, stockColor);

        int shoppers = sim.People.Values.Count(p => p.Customer is { State: not CustomerState.Leaving });
        int salesOnShift = sim.StaffOnShift("salesperson").Count();
        double trafficHr = DealershipTycoon.Sim.City.CitySystem.CurrentRoadTrafficPerHour(sim);
        Color floorValueColor = shoppers > 0 && salesOnShift == 0 ? UiTheme.Negative
            : shoppers > 0 ? UiTheme.Positive
            : UiTheme.TextPrimary;
        Color floorBorder = shoppers > 0 && salesOnShift == 0 ? UiTheme.Negative
            : shoppers > 0 ? UiTheme.Positive
            : UiTheme.PanelBorder;
        SetCard(_floorCard, shoppers.ToString(), $"{salesOnShift} sales · {trafficHr:0}/hr traffic", floorValueColor, floorBorder);

        var todayRetail = Recent(sim.Ledger.Disposals, sim.Today, d => d.DayIndex).Where(d => d.Kind == DisposalKind.Retail).ToArray();
        int retailCount = todayRetail.Length;
        long retailGross = todayRetail.Sum(d => d.Profit);
        Color retailValueColor = retailCount > 0 && retailGross < 0 ? UiTheme.Negative
            : retailCount > 0 ? UiTheme.Positive
            : retailCount == 0 && sim.IsStoreOpen && shoppers > 0 ? UiTheme.Mixed
            : UiTheme.TextPrimary;
        Color retailBorder = retailCount > 0 && retailGross < 0 ? UiTheme.Negative
            : retailCount > 0 ? UiTheme.Positive
            : retailCount == 0 && sim.IsStoreOpen && shoppers > 0 ? UiTheme.Mixed
            : UiTheme.PanelBorder;
        string retailNote = retailCount > 0 ? $"Gross {Ui.SignedMoney(retailGross)}"
            : (sim.IsStoreOpen ? "No retail sales yet" : "Store closed");
        SetCard(_retailCard, retailCount.ToString(), retailNote, retailValueColor, retailBorder);

        if (_pages.CurrentTab == 0) RefreshWork();
        else if (_pages.CurrentTab == 1) RefreshHistory();
        else RefreshSales();
    }

    private void RefreshWork()
    {
        var current = ReadWork(_session.Sim).ToArray();
        int filter = Math.Max(0, _filter.Selected);
        var kinds = Filters[filter].Kinds;
        for (int i = 0; i < Filters.Length; i++)
        {
            var group = Filters[i];
            int count = i == 0 ? current.Length : current.Count(item => group.Kinds.Contains(item.Key.Kind));
            string label = $"{group.Label} ({count})";
            if (_filter.GetItemText(i) != label) _filter.SetItemText(i, label);
        }
        int urgentCount = current.Count(item => item.Urgency == WorkUrgency.Urgent);
        int actionCount = current.Count(item => item.Urgency == WorkUrgency.Action);
        int reviewCount = current.Count(item => item.Urgency == WorkUrgency.Review);
        if (current.Length == 0)
        {
            _workSummary.Text = "All clear";
            _workSummary.Modulate = UiTheme.Positive;
        }
        else
        {
            var parts = new List<string>(3);
            if (urgentCount > 0) parts.Add($"{urgentCount} urgent");
            if (actionCount > 0) parts.Add($"{actionCount} action needed");
            if (reviewCount > 0) parts.Add($"{reviewCount} review");
            _workSummary.Text = string.Join(" · ", parts);
            _workSummary.Modulate = urgentCount > 0 ? UiTheme.Negative : actionCount > 0 ? UiTheme.Accent : UiTheme.Mixed;
        }

        var work = current.Where(item => kinds.Length == 0 || kinds.Contains(item.Key.Kind))
            .OrderBy(item => item.Urgency)
            .ThenBy(item => item.Key.Kind)
            .ToArray();
        if (_work.SequenceEqual(work) && _workList.GetRoot() is not null) return;
        _work = work;
        _workList.Visible = work.Length > 0;
        _queueEmpty.Visible = work.Length == 0;
        _queueEmpty.Text = filter == 0 ? "All clear — no owner actions needed right now." : "No actions in this category.";
        int flatBatteries = work.Count(item => item.Key.Kind == WorkKind.Battery);
        _jumpAll.Text = $"Jump-start {flatBatteries} shown";
        _jumpAll.Visible = flatBatteries > 1;
        int overpriced = work.Count(item => item.Key.Kind == WorkKind.Pricing);
        _repriceAll.Text = RepriceLabel(overpriced);
        _repriceAll.Visible = overpriced > 1;
        var anchor = Ui.CaptureListPosition(_workList);
        _rebuilding = true;
        _workList.Clear();
        var root = _workList.CreateItem();
        TreeItem? selected = null;
        foreach (var item in _work)
        {
            var row = _workList.CreateItem(root);
            string key = RowKey(item);
            row.SetMetadata(0, key);
            _workColumns.Set(row, 0, item.Issue, UrgencyColor(item.Urgency));
            _workColumns.Set(row, 1, Ui.ShortCarName(item.Subject), tip: item.Subject);
            if (key == _selectedKey) selected = row;
        }
        selected ??= root.GetFirstChild();
        selected?.Select(0);
        _selectedKey = selected?.GetMetadata(0).AsString() ?? string.Empty;
        _rebuilding = false;
        Ui.RestoreTableSelection(_workList);
        Ui.RestoreListPosition(_workList, anchor);
        RefreshWorkDetail();
    }

    private static IEnumerable<Work> ReadWork(Simulation sim)
    {
        if (sim.State.Rules.Bankrupt && !sim.State.Rules.Sandbox)
            yield return new(new(WorkKind.Money, 1), WorkUrgency.Urgent, "Bankrupt", "Your dealership",
                "The bank pulled the plug after too long with negative cash. No more customers will come, and you can't borrow for cars. Load an earlier save or start a new career. To keep playing this one, turn on Sandbox in Settings.");
        else if (sim.Ledger.Cash < 0)
        {
            long borrow = BankLoans.MaxBorrowable(sim);
            int daysLeft = Math.Max(1, sim.Content.Balance.Career.BankruptcyDaysNegativeCash - sim.Ledger.DaysNegativeCash);
            string bankHint = borrow >= BankLoans.MinLoanAmount
                ? $"Bank borrowing room: {Ui.Money(borrow)}."
                : "No bank loan room left — sell stock or go bankrupt (Game Over).";
            yield return new(new(WorkKind.Money, 1), WorkUrgency.Urgent, "Negative cash", "Store cash",
                $"The store has {Ui.Money(sim.Ledger.Cash)} in cash ({daysLeft} day{(daysLeft == 1 ? "" : "s")} until Game Over). {bankHint} Open Money → Credit & bank loans.");
        }
        else if (!sim.State.Rules.Sandbox && !sim.State.Rules.Bankrupt && sim.GetCashOutlook() is { CashAfterBills: < 0 } outlook)
        {
            long borrow = BankLoans.MaxBorrowable(sim);
            string bankHint = borrow >= BankLoans.MinLoanAmount ? $" Up to {Ui.Money(borrow)} bank loan available." : "";
            yield return new(new(WorkKind.Money, 1), WorkUrgency.Action, "Bills ahead", "Store cash",
                $"The next seven days of bills cost about {Ui.Money(outlook.Bills)}.{bankHint} Open Money to see what's due or free up cash.");
        }
        var missedBank = sim.State.BankLoans.Where(l => l.Status == BankLoanStatus.Active && l.PaymentsMissed > 0).ToList();
        if (missedBank.Count > 0)
        {
            yield return new(new(WorkKind.Money, 4), WorkUrgency.Urgent, "Bank loan behind", "Bank loans",
                $"{missedBank.Count} bank loan{(missedBank.Count == 1 ? "" : "s")} missed a scheduled payment (3 misses causes default and locks credit). Open Credit & bank loans.");
        }
        if (sim.State.LicenceSuspendedUntilDay > sim.Today)
            yield return new(new(WorkKind.Money, 2), WorkUrgency.Urgent, "Licence suspended", "Dealer licence", "Customer visits are suspended. Open Money to check the suspension and complaints.");
        var overdue = sim.Loans.Where(l => l.Status == LoanStatus.Towing
            || (l.Status == LoanStatus.Open && l.PaymentsMissed > 0))
            .OrderByDescending(l => l.Status == LoanStatus.Towing)
            .ThenByDescending(l => l.PaymentsMissed)
            .ThenByDescending(l => l.Owed);
        foreach (var loan in overdue)
        {
            if (loan.Status == LoanStatus.Towing)
            {
                yield return new(new(WorkKind.Loan, loan.Id), WorkUrgency.Action, "Tow dispatched", $"{loan.BuyerName} · {loan.CarDescription}",
                    $"Reposession tow en route (due day {loan.PickupDay + 1}; {Ui.Money(loan.Owed)} unpaid). Open Store loans to inspect.");
            }
            else
            {
                string graceHint = loan.GraceUsed ? "Grace already used" : "Grant grace (+4d) available";
                yield return new(new(WorkKind.Loan, loan.Id), WorkUrgency.Action, "Late store loan", $"{loan.BuyerName} · {loan.CarDescription}",
                    $"{loan.PaymentsMissed} missed payment{(loan.PaymentsMissed == 1 ? "" : "s")} · {Ui.Money(loan.Owed)} owed ({graceHint}, Order repo, or Sell note for {Ui.Money(StoreLoans.BuyoutValue(loan))}).");
            }
        }
        foreach (var deal in sim.OpenDeals.Where(deal => deal.PlayerControlled))
        {
            if (sim.FindCar(deal.CarId) is not { } car) continue;
            yield return new(new(WorkKind.Deal, deal.Id), WorkUrgency.Urgent, "Your negotiation", sim.Describe(car),
                $"The buyer is offering {Ui.Money(deal.CustomerOffer)}. Open the deal to respond.");
        }
        foreach (var offer in sim.OpenPrivateOffers)
        {
            if (sim.FindAnyCar(offer.CarId) is not { } car) continue;
            string rivalNote = offer.RivalOffer > 0 ? $" Competing offer: {Ui.Money(offer.RivalOffer)} ({offer.RivalDealerName})." : string.Empty;
            bool automatic = sim.State.Rules.AutoBuyPrivateCars && !offer.PlayerControlled && sim.HasSalesStaffOnShift;
            string action = automatic ? "Sales staff will handle this. Meet the seller to take over." : "Appraise the car and make an offer.";
            yield return new(new(WorkKind.PrivateSeller, offer.Id), automatic ? WorkUrgency.Review : WorkUrgency.Action, "Walk-in seller", $"{offer.SellerName} · {sim.Describe(car)}",
                $"Asking {Ui.Money(offer.AskingPrice)} cash.{rivalNote} {action}");
        }

        if (ReadStockWork(sim) is { } stockWork) yield return stockWork;
        var reconStatuses = sim.ReconStatuses(out _);
        int noBay = reconStatuses.Count(s => s.Stage == ReconStage.NoBay);
        if (noBay > 0)
            yield return new(new(WorkKind.Repair, -1), WorkUrgency.Urgent, "No repair bay", "Repair shop",
                $"{noBay} queued car{(noBay == 1 ? "" : "s")} waiting — build a room with a lift and toolbox to start repairs.");
        int noTech = reconStatuses.Count(s => s.Stage == ReconStage.NoTech);
        if (noTech > 0)
            yield return new(new(WorkKind.Repair, -2), WorkUrgency.Urgent, "No mechanic", "Repair shop",
                $"{noTech} queued car{(noTech == 1 ? "" : "s")} waiting — hire a mechanic in Staff to start repairs.");
        int aged = sim.Content.Balance.Inventory.AgedCarDays;
        bool porterCanAutoMove = sim.Staff.Any(s => s.Role == "porter")
            && sim.World.Floors.SelectMany(f => f.Stalls).Any(s => s.IsFree && s.Role == StallRole.Display);
        foreach (var car in sim.Cars.Values)
        {
            string name = sim.Describe(car);
            if (car.IsServiceVehicle)
            {
                if (!sim.CanDispatchTowTruck(out string whyDown) && car.Status is CarStatus.OnStall or CarStatus.AwaitingStall)
                    yield return new(new(WorkKind.Repair, car.Id), WorkUrgency.Urgent, "Tow truck down", name,
                        $"Your tow truck can't roll ({whyDown}). Inspect or repair it in Cars before the next repossession.");
                continue;
            }
            if (sim.ArbitrableDefect(car) is { } defectId)
            {
                string defectName = sim.Content.Defects.TryGet(defectId, out var def) ? def.Name : defectId;
                int daysLeft = Math.Max(1, car.ArbitrationUntilDay - sim.Today + 1);
                yield return new(new(WorkKind.Arbitration, car.Id), WorkUrgency.Urgent, "Return to auction", name,
                    $"Unannounced {defectName.ToLowerInvariant()}: returnable for {Ui.Money(car.PurchaseCost)} hammer refund ({daysLeft} day{(daysLeft == 1 ? "" : "s")} left). Open Cars to file arbitration.");
            }
            if (car.ActiveReconPlan is { AwaitingApproval: true } plan)
                yield return new(new(WorkKind.Repair, car.Id), WorkUrgency.Action, "Approve repairs", name, $"The mechanic is waiting for approval on {Ui.Money(plan.EstimatedTotalCost)} in repairs.");
            if (car.Status == CarStatus.AwaitingStall)
                yield return new(new(WorkKind.Parking, car.Id), WorkUrgency.Action, "Waiting for parking", name, "Customers can't see this car until it has a space. Open Cars to move it when a space is available.");
            if (car.HeldForStandard && !sim.IsAwaitingRepair(car) && car.Status is CarStatus.OnStall or CarStatus.AwaitingStall)
                yield return new(new(WorkKind.Parking, car.Id), WorkUrgency.Action, "Below standard", name, "It arrived below your standard for new arrivals, so it's off sale. Open Cars to fix it up or put it on sale.");
            if (!car.HeldOffSale && !sim.IsAwaitingRepair(car) && car.Status == CarStatus.OnStall && !sim.IsForSale(car)
                && sim.World.FindStall(car.StallId) is { Role: not StallRole.OffSale } nonDisplay
                && !(nonDisplay.Role == StallRole.ServiceQueue && porterCanAutoMove))
                yield return new(new(WorkKind.Parking, car.Id), WorkUrgency.Action, "Not for sale", name, "It's parked in a space shoppers don't look in. Open Cars to put it on sale, or take it off sale to keep it there.");
            if (sim.IsForSale(car) && car.BatteryFlat)
                yield return new(new(WorkKind.Battery, car.Id), WorkUrgency.Action, "Dead battery", name, "This car needs a jump start before customers can test-drive it.");
            // One pricing item per car: a price that has drifted high is the more useful thing to say than its age.
            bool pricedHigh = sim.IsForSale(car) && !car.IsFactoryNew && sim.Guide.IsPricedHigh(car);
            if (pricedHigh)
                yield return new(new(WorkKind.Pricing, car.Id), WorkUrgency.Review, "Priced above market", name,
                    $"Asking {Ui.Money(car.StickerPrice)} against a guide of {Ui.Money(sim.Guide.Retail(car))}. "
                    + $"In stock {car.DaysInStock(sim.Today)} days. Most customers walk past a price this high.");
            if (!pricedHigh && sim.IsForSale(car) && car.DaysInStock(sim.Today) >= aged)
                yield return new(new(WorkKind.Aging, car.Id), WorkUrgency.Review, "Long time in stock", name, $"This car has been in stock for {car.DaysInStock(sim.Today)} days. Review its price and selling options.");
        }

        foreach (var staff in sim.Staff.Where(s => s.BadDays > 0).OrderByDescending(s => s.BadDays))
            yield return new(new(WorkKind.Staff, staff.Id), WorkUrgency.Action, "Needs support", staff.Name, $"Recent difficult workdays: {staff.BadDays}. Check the employee's needs in Staff.");
        if (sim.IsStoreOpen && !sim.Staff.Any(s => s.Role == "salesperson") && sim.CustomersOnLot > 0)
            yield return new(new(WorkKind.Hiring, 0), WorkUrgency.Urgent, "No salesperson", "Sales floor", "Customers are on the lot with no salesperson on staff. Open Staff to review candidates.");
    }

    private static Work? ReadStockWork(Simulation sim)
    {
        if (sim.State.Rules.Bankrupt || sim.State.LicenceSuspendedUntilDay > sim.Today) return null;
        if (sim.Cars.Values.Any(car => sim.IsForSale(car) || car.Status == CarStatus.OnTestDrive
            || (car.Status == CarStatus.Moving && !car.HeldOffSale && !sim.IsAwaitingRepair(car)))) return null;

        const string floor = "Sales floor";
        if (sim.SaleSpaces == 0)
            return new(new(WorkKind.DisplayParking, 0), WorkUrgency.Urgent, "No For Sale spaces", floor,
                sim.ParkingSpaces == 0 ? "Customers shop in For Sale spaces. Build one on paving."
                    : "Customers shop in For Sale spaces. Mark an existing parking space For Sale to start displaying cars.");

        var stock = sim.Cars.Values.Where(car => !car.IsServiceVehicle && car.Status != CarStatus.Consigned).ToArray();
        if (stock.Length > 0)
        {
            var ready = stock.Where(sim.CanPutOnSale).OrderByDescending(sim.MeetsSaleStandard).FirstOrDefault();
            if (ready is not null)
                return new(new(WorkKind.ReviewStock, ready.Id), WorkUrgency.Urgent, "No cars for sale", sim.Describe(ready),
                    "You already own this car. Review its condition and parking before putting it back on sale.");
            return new(new(WorkKind.ReviewStock, 0), WorkUrgency.Urgent, "No cars for sale", floor,
                $"You have {stock.Length} car{(stock.Length == 1 ? "" : "s")} in stock. Check which can be parked or finished in the shop before buying more.");
        }

        int open = sim.State.Auction.Lots.Count(lot => lot.Status == LotStatus.Open);
        int days = sim.DaysUntilNextAuction();
        string availability = open == 0 ? $"The next auction list arrives in {days} day{(days == 1 ? "" : "s")}."
            : $"The current auction list has {open} car{(open == 1 ? "" : "s")} left.";
        return new(new(WorkKind.Restock, 0), WorkUrgency.Urgent, "Restock the lot", floor,
            $"You have no cars on sale. {availability} Your car loan has {Ui.Money(sim.Ledger.FloorplanAvailable)} available.");
    }

    private void RefreshWorkDetail()
    {
        var work = FindWork(_selectedKey);
        _workDetails.Visible = work is not null;
        if (work is not null)
        {
            var color = UrgencyColor(work.Urgency);
            _workBadge.Text = UrgencyLabel(work.Urgency);
            _workBadge.Modulate = color;
            if (_workCard.GetThemeStylebox("panel") is StyleBoxFlat style)
            {
                style.BorderColor = color;
            }
        }
        _subject.Text = work?.Subject ?? string.Empty;
        _selectedWork.Text = work?.Detail ?? string.Empty;
        _review.Visible = work is not null;
        _locate.Visible = work is not null && MapAction(work) is not null;
        _jump.Visible = work?.Key.Kind == WorkKind.Battery;
        _reprice.Visible = work?.Key.Kind == WorkKind.Pricing;
        _reprice.Text = RepriceLabel(1);
        if (work is not null) _review.Text = ReviewLabel(work);
    }

    private Work? FindWork(string key) => _work.FirstOrDefault(item => RowKey(item) == key);
    private static string RowKey(Work work) => $"{work.Key.Kind}:{work.Key.Id}";

    private bool IsBatteryTask(int carId) => _session.Sim.FindCar(carId) is { BatteryFlat: true } car
        && (_session.Sim.IsForSale(car) || car.IsServiceVehicle);

    private void JumpStart(int carId)
    {
        if (IsBatteryTask(carId)) _session.Issue(new JumpStartCarCommand(carId));
    }

    private string RepriceLabel(int count)
    {
        string markup = $"guide +{Math.Round(_session.Content.Balance.Inventory.DefaultMarkup * 100):0}%";
        return count == 1 ? $"Price at {markup}" : $"Price {count} shown at {markup}";
    }

    private void Reprice(int[] ids)
    {
        if (ids.Length > 0) _session.Issue(new PriceCarsAtGuideCommand(ids, _session.Content.Balance.Inventory.DefaultMarkup));
    }

    private static string ReviewLabel(Work work) => work.Key switch
    {
        (WorkKind.Money, 2) => "View comebacks",
        (WorkKind.Money, 3) => "Open Store loans",
        (WorkKind.Money, _) => "Open Money",
        (WorkKind.Loan, _) => "Manage store loan",
        (WorkKind.Deal, _) => "Open deal",
        (WorkKind.PrivateSeller, _) => "Meet seller",
        (WorkKind.DisplayParking, _) => "Set up For Sale parking",
        (WorkKind.Restock, _) => "Open Auction",
        (WorkKind.Repair, -2) => "Hire a mechanic",
        (WorkKind.Repair, -1) => "Open Repairs",
        (WorkKind.Repair, _) => "Review repairs",
        (WorkKind.Hiring, _) => "Review candidates",
        (WorkKind.Staff, _) => "Open Staff",
        _ => "Open in Cars",
    };

    private void Review(Work work)
    {
        _selectedKey = RowKey(work);
        int id = work.Key.Id;
        switch (work.Key.Kind)
        {
            case WorkKind.Deal:
                if (_session.Sim.FindDeal(id) is { Status: DealStatus.Open }) Follow("deal", () => _session.RequestDeal(id));
                else _session.Notify("That deal has finished.");
                break;
            case WorkKind.PrivateSeller:
                if (_session.Sim.FindPrivateOffer(id) is { Status: PrivateOfferStatus.Open }) Follow("private_offer", () => _session.RequestPrivateOffer(id));
                else _session.Notify("That seller has left.");
                break;
            case WorkKind.Money when id == 2:
                Follow("finances", () => _session.ShowComebacks());
                break;
            case WorkKind.Money when id == 3:
                var loan = _session.Sim.Loans
                    .Where(l => l.Status == LoanStatus.Towing || (l.Status == LoanStatus.Open && l.PaymentsMissed > 0))
                    .OrderByDescending(l => l.Status == LoanStatus.Towing)
                    .ThenByDescending(l => l.PaymentsMissed)
                    .ThenByDescending(l => l.Owed)
                    .FirstOrDefault();
                if (loan is not null) Follow("finances", () => _session.ShowLoan(loan.Id));
                else Follow("finances", () => _session.ShowWindow("finances"));
                break;
            case WorkKind.Loan:
                Follow("finances", () => _session.ShowLoan(id));
                break;
            case WorkKind.Money when id == 4:
                Follow("finances", () => _session.ShowCredit());
                break;
            case WorkKind.Money:
                if (_session.Sim.Ledger.Cash < 0) Follow("finances", () => _session.ShowCredit());
                else Follow("finances", () => _session.ShowWindow("finances"));
                break;
            case WorkKind.DisplayParking:
                Close();
                _session.SetTool(_session.Sim.ParkingSpaces == 0 ? new BuildTool(BuildToolKind.Stall)
                    : new BuildTool(BuildToolKind.SpaceUse, StallRole.Display.ToString()));
                break;
            case WorkKind.ReviewStock when id == 0: Follow("inventory", () => _session.ShowWindow("inventory")); break;
            case WorkKind.Restock: Follow("auction", () => _session.ShowWindow("auction")); break;
            case WorkKind.Repair when id == -1: Follow("recon", () => _session.ShowWindow("recon")); break;
            case WorkKind.Repair when id == -2: Follow("staff", () => _session.ShowStaffCandidates()); break;
            case WorkKind.Repair: CarActions.OpenRepairs(_session, id, "desk"); break;
            case WorkKind.Staff: Follow("staff", () => _session.ShowStaff(id)); break;
            case WorkKind.Hiring: Follow("staff", () => _session.ShowStaffCandidates()); break;
            default: CarActions.OpenInCars(_session, id, "desk"); break;
        }
    }

    private Action? MapAction(Work work)
    {
        int id = work.Key.Id;
        return work.Key.Kind switch
        {
            WorkKind.Deal when _session.Sim.FindDeal(id) is { Status: DealStatus.Open } deal => () => _session.LocateCar(deal.CarId),
            WorkKind.PrivateSeller when _session.Sim.FindPrivateOffer(id) is { Status: PrivateOfferStatus.Open } offer => () => _session.LocatePerson(offer.SellerPersonId),
            WorkKind.Staff => () => _session.LocateStaff(id),
            WorkKind.ReviewStock when id != 0 => () => _session.LocateCar(id),
            WorkKind.Repair when id > 0 => () => _session.LocateCar(id),
            WorkKind.Arbitration or WorkKind.Parking or WorkKind.Battery or WorkKind.Pricing or WorkKind.Aging => () => _session.LocateCar(id),
            _ => null,
        };
    }

    private void Follow(string destination, Action open) => _session.FollowLink("desk", destination, open);

    public override Action CaptureReturn(int? sourceRow)
    {
        int tab = _pages.CurrentTab;
        int filter = _filter.Selected;
        string selected = _selectedKey;
        int? day = _pastDay;
        int visitor = _visitorId;
        int departurePeriod = _departurePeriod.Selected;
        var restoreList = tab switch
        {
            0 => Ui.CaptureTableReturn(_workList),
            2 => Ui.CaptureTableReturn(_visitors),
            _ => null,
        };
        return () =>
        {
            _selectedKey = selected;
            _pastDay = day;
            _filter.Select(filter);
            _pages.CurrentTab = tab;
            _work = [];
            _workList.Clear();
            _historyKey = null;
            ResetSalesPage();
            _departurePeriod.Select(departurePeriod);
            _visitorId = visitor;
            Refresh();
            restoreList?.Invoke();
        };
    }

    private void RefreshHistory()
    {
        var sim = _session.Sim;
        var ledger = sim.Ledger;
        var key = (sim.Today, ledger.Disposals.Count, ledger.Entries.Count);
        if (_historyKey == key) return;
        _historyKey = key;
        int earliest = Math.Max(0, sim.Today - 6);
        if (_pastDay < earliest) _pastDay = null;
        int selected = _pastDay ?? sim.Today;
        var sales = Recent(ledger.Disposals, earliest, d => d.DayIndex).Where(d => d.Kind == DisposalKind.Retail).ToLookup(d => d.DayIndex);
        var cash = Recent(ledger.Entries, earliest, e => e.DayIndex).ToLookup(e => e.DayIndex);
        _rebuilding = true;
        _days.Clear();
        var root = _days.CreateItem();
        for (int day = sim.Today; day >= earliest; day--)
        {
            var row = AddRow(_days, _dayColumns, root, day == sim.Today ? "Today" : DayLabel(sim, day), sales[day].Count().ToString(),
                Ui.SignedMoney(sales[day].Sum(d => d.Profit)), Ui.SignedMoney(cash[day].Sum(e => e.Amount)));
            row.SetMetadata(0, day);
            _dayColumns.SortValue(row, 0, day);
            if (day == selected) row.Select(0);
        }
        _rebuilding = false;
        Ui.RestoreTableSelection(_days);
        RefreshDay(selected);
    }

    private void RefreshDay(int day)
    {
        var sim = _session.Sim;
        var ledger = sim.Ledger;
        var disposals = Recent(ledger.Disposals, day, d => d.DayIndex).Where(d => d.DayIndex == day).Reverse().ToArray();
        var payments = Recent(ledger.Entries, day, e => e.DayIndex).Where(e => e.DayIndex == day).Reverse().ToArray();
        string date = day == sim.Today ? $"Today · {DayLabel(sim, day)}" : DayLabel(sim, day);
        _selectedDay.Text = disposals.Length == 0 && payments.Length == 0 ? $"{date}\nNo trading or payments recorded." : date;
        bool sameDay = _displayedDay == day;
        var anchor = sameDay ? Ui.CaptureListPosition(_transactions) : default;
        _displayedDay = day;
        _dayDisposals = disposals; _dayPayments = payments;
        _rebuildingTransactions = true;
        _transactions.Clear();
        var root = _transactions.CreateItem();
        for (int i = disposals.Length - 1; i >= 0; i--)
        {
            var car = disposals[i];
            string type = car.Kind switch
            {
                DisposalKind.Retail => car.OnStoreLoan ? "Loan sale" : "Retail sale",
                DisposalKind.WriteOff when car.IsNoteSale => "Note sold",
                DisposalKind.WriteOff => car.Price > 0 ? "Repossession" : "Written off",
                DisposalKind.Wholesale => "Dealer sale",
                DisposalKind.Auction => "Auction sale",
                DisposalKind.Stolen => "Theft",
                _ => "Returned",
            };
            var row = AddRow(_transactions, _transactionColumns, root, Ui.ShortCarName(car.Description), type, car.Kind == DisposalKind.Stolen ? "—"
                : car.Kind == DisposalKind.WriteOff ? Ui.SignedMoney(car.Profit) : Ui.Money(car.Price));
            row.SetMetadata(0, $"car:{i}");
            row.SetMetadata(1, $"car|{car.Description}|{car.Kind}|{car.Price}");
            _transactionColumns.Tooltip(row, 0, car.Description);
            _transactionColumns.Tooltip(row, 2, car.IsNoteSale
                ? $"Cash received {Ui.Money(car.Price)} · discount {Ui.Money(-car.Profit)}"
                : car.Kind == DisposalKind.WriteOff
                    ? $"Still owed {Ui.Money(car.Invested)} · "
                        + (car.Price > 0 ? $"Car taken back, worth {Ui.Money(car.Price)}" : "The car couldn't be found")
                : car.OnStoreLoan ? $"Down payment and loan {Ui.Money(car.Price)} · Car cost {Ui.Money(car.Invested)} · Gross if all is paid {Ui.SignedMoney(car.Profit)}"
                : car.Kind == DisposalKind.Stolen ? $"Car cost {Ui.Money(car.Invested)}"
                : $"Receipt {Ui.Money(car.Price)} · Car cost {Ui.Money(car.Invested)} · Gross {Ui.SignedMoney(car.Profit)}");
        }
        for (int i = payments.Length - 1; i >= 0; i--)
        {
            // Sales with an accompanying car record appear above. Loan payoffs and fees are separate cash movements.
            var entry = payments[i];
            if (entry.Category is LedgerCategory.CarSales or LedgerCategory.Wholesale) continue;
            var (subject, kind) = ShortMemo(entry);
            var row = AddRow(_transactions, _transactionColumns, root, subject, kind, Ui.SignedMoney(entry.Amount));
            _transactionColumns.Tooltip(row, 0, entry.Memo);
            row.SetMetadata(0, $"payment:{i}");
            row.SetMetadata(1, $"payment|{entry.Memo}|{entry.Amount}");
        }
        _rebuildingTransactions = false;
        Ui.RestoreTableSelection(_transactions, clear: !sameDay);
        Ui.RestoreListPosition(_transactions, anchor);
        RestoreTransactionSelection();
    }

    /// <summary>
    /// A payment memo such as "Cleaning: 1985 Maker Model" as the car (or thing) and, in a word or two, what the
    /// money was for. The whole memo stays on hover.
    /// </summary>
    private static (string Subject, string Type) ShortMemo(LedgerEntry entry)
    {
        string direction = entry.Amount > 0 ? "Cash in" : "Payment";
        int colon = entry.Memo.IndexOf(": ", StringComparison.Ordinal);
        if (colon < 0) return (Ui.ShortCarName(entry.Memo), direction);
        string label = entry.Memo[..colon], rest = entry.Memo[(colon + 2)..];
        string type = label switch
        {
            "Factory delivery" => "Delivery",
            "Car loan paid back" => "Loan payoff",
            "Car loan early paydown" => "Loan paydown",
            "Auction no-sale fee" => "No-sale fee",
            "Repossession" => "Repo fee",
            _ when label.StartsWith("Loan payment from", StringComparison.Ordinal) => "Loan payment",
            "Repair and costs for a hidden problem" => "Comeback",
            "State fine" => "Fine",
            "Insurance deductible" => "Insurance",
            "Parts for stock" => "Parts stock",
            _ when label.StartsWith("Specialist", StringComparison.Ordinal) => "Specialist",
            _ when label.StartsWith("Repair", StringComparison.Ordinal) => "Repair",
            _ => label,
        };
        var car = System.Text.RegularExpressions.Regex.Match(rest, @"\b(19|20)\d\d .*");
        return (car.Success ? Ui.ShortCarName(car.Value) : rest, type);
    }

    private static string DayLabel(Simulation sim, int day)
    {
        var date = sim.Calendar.DateOf(day);
        return $"{sim.Calendar.DayOfWeekOf(day).ToString()[..3]} {date.ShortMonthName} {date.DayOfMonth}";
    }

    private static IEnumerable<T> Recent<T>(IReadOnlyList<T> list, int earliest, Func<T, int> dayOf)
    {
        for (int i = list.Count - 1; i >= 0 && dayOf(list[i]) >= earliest; i--) yield return list[i];
    }

    private static TreeItem AddRow(Tree tree, ColumnChooser columns, TreeItem root, params string[] values)
    {
        var row = tree.CreateItem(root);
        for (int i = 0; i < values.Length; i++)
        {
            columns.Set(row, i, values[i], tip: values[i]);
        }
        return row;
    }
}
