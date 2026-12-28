using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Monthly money: cash in and out by category for this month and last, how the cars sold did, recent
/// transactions, and the store loans pages.
/// </summary>
public partial class FinancesWindow : HudWindow
{
    private GameSession _session = null!;
    private Label _summary = null!;
    private Label _cashOutlook = null!;
    private Tree _bills = null!;
    private ColumnChooser _billColumns = null!;
    private Label _billSummary = null!;
    private IReadOnlyList<CashOutlook> _lastBills = [];
    private int _firstBill = -1;
    private Label _cashRecovery = null!;
    private Control _cashRecoveryCard = null!;
    private Button _reviewCashSale = null!;
    private Button _openBankLoans = null!;
    private int _cashRecoveryCarId;
    private Label _headline = null!;
    private Label _headlineDetail = null!;
    private GridContainer _flows = null!;
    private GridContainer _overview = null!;
    private Label _stock = null!;
    private Label _cars = null!;
    private Label _recent = null!;
    private int _shownEntries = -1;

    private int _shownMonth = -1, _shownDisposals = -1, _shownCars = -1;
    private Label _loanSummary = null!;
    private Label _whoQualifies = null!;
    private Label _terms = null!;
    private Label _noLoans = null!;
    private Label _loanDetail = null!;
    private Label _towLine = null!;
    private OptionButton _loanFilter = null!;
    private Button _openRepoCar = null!;
    private Button _openBuyerWiki = null!;
    private Button _grantGraceBtn = null!;
    private Button _earlyRepoBtn = null!;
    private Button _sellLoanBtn = null!;
    private Button _forgiveLoanBtn = null!;
    private int _selectedLoan;
    private int _selectedLoanCarId;
    private int _selectedLoanBuyerId;
    private Tree _loans = null!;
    private Control _loanGrip = null!;
    private (int Count, int Day, long Owed, int Missed, int GraceUsed, int Filter)? _shownLoans;
    private ColumnChooser _loanColumns = null!;
    private Action _showLoanPage = () => { };
    private Action<string> _openPage = _ => { };
    private string _activePage = "Overview";
    private DealershipTycoon.Sim.Simulation? _lastSim;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Money", new Vector2(960, 0));
        _headline = Ui.Label("", UiTheme.Positive, 23);
        _headlineDetail = Ui.Text("", 920, UiTheme.Muted, 14);
        _summary = Ui.Text("", 920, null, 14);
        Body.AddChild(Ui.Column(6, _headline, _headlineDetail, _summary));
        var topics = Ui.List(["Look at"], [150], new Vector2(170, 400), sortable: false);
        var root = topics.CreateItem();
        var details = Ui.Column(8);
        details.SizeFlagsVertical = SizeFlags.ExpandFill;
        var pages = new Dictionary<string, Control>();
        void Page(string title, params Control[] controls)
        {
            var page = Ui.Column(8, controls);
            page.SizeFlagsVertical = SizeFlags.ExpandFill;
            pages[title] = page;
            details.AddChild(page);
            var item = topics.CreateItem(root); item.SetText(0, title); item.SetMetadata(0, title);
        }
        _overview = new GridContainer { Columns = 3 }; _overview.AddThemeConstantOverride("h_separation", 28);
        _overview.AddThemeConstantOverride("v_separation", 4);
        _cashOutlook = Ui.Text("", 650, null, 14);
        _cashRecovery = Ui.Text("", 620, null, 14);
        _reviewCashSale = Ui.Button("Review car in Cars", () =>
            CarActions.OpenInCars(_session, _cashRecoveryCarId, "finances"));
        _openBankLoans = Ui.Button("Open Credit & bank loans", () => _showCreditPage());
        _cashRecoveryCard = Ui.Callout(Ui.Column(6, _cashRecovery, Ui.Row(8, _reviewCashSale, _openBankLoans)), UiTheme.Accent);
        _stock = Ui.Text("", 650, null, 14);
        var openAnalyticsBtn = Ui.Button("Open Analytics & Charts (Y)", () =>
            _session.FollowLink("finances", "analytics", () => _session.ShowWindow("analytics")));
        Page("Overview", _cashOutlook, _cashRecoveryCard,
            Ui.Button("Review upcoming bills", () => _openPage("Upcoming bills")),
            Ui.Row(12, Ui.Label("This month at a glance", UiTheme.Accent, 20), openAnalyticsBtn),
            _overview, new HSeparator(), _stock,
            Ui.Text("Profit is counted when a car leaves the store. Construction and paying down the car loan move cash but not profit: see Cash in and out. A store loan counts in full on the day of the sale; what never arrives is written off.", 650, UiTheme.Muted, 13));
        _billSummary = Ui.Text("", 560, UiTheme.Accent, 14);
        _bills = Ui.DataList("upcoming-bills", ["Date", "Running costs", "Interest", "Principal", "Bank", "Bills", "Cash left", "Wages", "Upkeep"],
            [75, 118, 77, 84, 68, 80, 96, 78, 80], new Vector2(630, 224),
            () => { _firstBill = -1; RefreshBills(); }, out _billColumns, defaultColumns: 7);
        Page("Upcoming bills", Ui.Label("Next seven midnights", UiTheme.Accent, 20), _billSummary, _bills,
            Ui.VerticalResizeGrip(_bills, minHeight: 110),
            Ui.Button("Review cars with principal due", () => _session.FollowLink("finances", "inventory", _session.ShowPaydownReview)),
            Ui.Text("Running costs include wages, upkeep and ads. Interest and principal cover cars held in stock. Bank includes scheduled bank installments. Assumes current rates and on-time payments. Excludes sales, customer payments, repairs and new purchases including automatic parts orders.", 560, UiTheme.Muted, 13));
        _flows = new GridContainer { Columns = 3 }; _flows.AddThemeConstantOverride("h_separation", 24);
        Page("Cash in and out", Ui.Label("Cash in and out", UiTheme.Accent, 20), _flows);
        _cars = Ui.Text("", 650, null, 14);
        Page("Cars sold", Ui.Label("Cars this month", UiTheme.Accent, 20), _cars);
        _recent = Ui.Text("", 650, null, 14);
        Page("Recent payments", Ui.Label("Recent payments", UiTheme.Accent, 20), _recent);
        Page("Credit & bank loans", BuildCreditAndBankPage());
        Page("Comebacks", BuildComebackHistory());
        _loanSummary = Ui.Text("", 650, null, 14);
        _whoQualifies = Ui.Text("", 650, null, 14);
        _terms = Ui.Text("", 480, null, 14);
        _loans = Ui.DataList("store-loans", ["Buyer", "Car", "Credit", "Paid", "Owed", "Next", "Status"],
            [118, 150, 58, 48, 70, 70, 120], new Vector2(650, 150),
            () => { _shownLoans = null; RefreshLoans(_session.Sim); }, out _loanColumns);
        // Let the page scroll instead of pinning a split between two minimum heights.
        _loans.SizeFlagsVertical = SizeFlags.Fill;
        _loanGrip = Ui.VerticalResizeGrip(_loans, minHeight: 110);
        _loans.ItemSelected += () =>
        {
            if (_loans.GetSelected() is { } picked) { _selectedLoan = picked.GetMetadata(0).AsInt32(); ShowLoanDetail(_session.Sim); }
        };
        _loanDetail = Ui.Text("Pick a loan to see its details.", 640, null, 14);
        _openRepoCar = Ui.Button("Open repossessed car in Cars", () =>
        {
            if (_selectedLoanCarId != 0) CarActions.OpenInCars(_session, _selectedLoanCarId, "finances");
        });
        _openRepoCar.Visible = false;
        _openBuyerWiki = Ui.Button("View buyer in Wiki", () =>
        {
            if (_selectedLoanBuyerId != 0)
                _session.FollowLink("finances", "catalog", () => _session.ShowWikiPage("person:" + _selectedLoanBuyerId));
        });
        _openBuyerWiki.Visible = false;
        _grantGraceBtn = Ui.Button("Grant grace (+4d)", () =>
        {
            if (_selectedLoan != 0) _session.Issue(new ExtendLoanCommand(_selectedLoan));
        }, "Give this behind borrower 4 extra days and relieve one missed payment (once per loan). Improves local buyer sentiment.");
        _grantGraceBtn.Visible = false;
        _earlyRepoBtn = UiTheme.Primary(Ui.Button("Order repo now…", () => ConfirmLoanAction(new RepossessLoanCommand(_selectedLoan)),
            "Dispatch repossession immediately instead of waiting for another missed payment."));
        _earlyRepoBtn.Visible = false;
        _sellLoanBtn = Ui.Button("Sell note…", () => ConfirmLoanAction(new SellLoanCommand(_selectedLoan)),
            "Sell this open note to an outside finance company for immediate lump-sum cash.");
        _sellLoanBtn.Visible = false;
        _forgiveLoanBtn = Ui.Button("Write off…", () => ConfirmLoanAction(new ForgiveLoanCommand(_selectedLoan)),
            "Write off the remaining unpaid balance now and clear the receivable.");
        _forgiveLoanBtn.Modulate = UiTheme.Negative;
        _forgiveLoanBtn.Visible = false;
        _noLoans = Ui.Text("No store loans yet.", 650, UiTheme.Muted, 13);
        _towLine = Ui.Text("", 650, UiTheme.Muted, 13);
        _loanFilter = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (string choice in LoanFilters) _loanFilter.AddItem(choice);
        _loanFilter.ItemSelected += _ => { _shownLoans = null; RefreshLoans(_session.Sim); };
        var loanDetailCard = Ui.Callout(Ui.Column(6, _loanDetail,
                Ui.WrappingRow(6, _grantGraceBtn, _earlyRepoBtn, _sellLoanBtn, _forgiveLoanBtn),
                Ui.WrappingRow(6, _openRepoCar, _openBuyerWiki)), UiTheme.Accent);
        Page("Store loans", Ui.Label("Store loans", UiTheme.Accent, 20),
            Ui.Text("Sell to buyers the banks turn down and collect the money yourself (Buy Here Pay Here). While you offer loans, extra shoppers come who need one.", 650, null, 14),
            Ui.Row(8, _terms, Ui.Button("Change terms", () => _session.FollowLink("finances", "policies", () => _session.ShowPoliciesTab("Store loans")), "Open Store policies: who you lend to and how much down")),
            _whoQualifies,
            _towLine,
            new HSeparator(), _loanSummary, Ui.Row(8, Ui.Label("Show:"), _loanFilter), _noLoans,
            Ui.Column(0, _loans, _loanGrip, loanDetailCard));
        Page("Store policies", Ui.Label("Store policies", UiTheme.Accent, 20),
            Ui.Text("Trade-ins, the Buyers Guide, store loan terms, new arrivals and default repairs now have their own window.", 650, null, 14),
            Ui.Button("Open Store policies", () => _session.FollowLink("finances", "policies", () => _session.ShowWindow("policies")), "Rules for the whole store (P)"));
        void ShowPage(string title)
        {
            _activePage = title;
            foreach (var page in pages) page.Value.Visible = page.Key == title;
            if (title == "Upcoming bills") RefreshBills();
            if (IsVisibleInTree()) FitVisibleTableColumns();
        }
        topics.ItemSelected += () => { if (topics.GetSelected() is { } item) ShowPage(item.GetMetadata(0).AsString()); };
        void OpenPage(string title)
        {
            for (var item = root.GetFirstChild(); item is not null; item = item.GetNext())
                if (item.GetMetadata(0).AsString() == title) { item.Select(0); break; }
            ShowPage(title);
        }
        _openPage = OpenPage;
        _showLoanPage = () => OpenPage("Store loans");
        _showCreditPage = () => OpenPage("Credit & bank loans");
        _showComebackPage = () => OpenPage("Comebacks");
        Ui.OnTextRowContextClick(topics, (title, position) =>
        {
            var options = new List<ContextOption> { new("Open " + title, () => OpenPage(title)) };
            string? report = title switch { "Recent payments" => _recent.Text, "Cars sold" => _cars.Text, "Overview" => _summary.Text, _ => null };
            if (!string.IsNullOrWhiteSpace(report))
                options.Add(new("Copy " + (title == "Overview" ? "summary" : "report"), () => DisplayServer.ClipboardSet(report)));
            session.ShowContextMenu(position, options);
        });
        string firstPage = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--money-page="))?.Split('=', 2)[1] ?? "Overview";
        if (!pages.ContainsKey(firstPage)) firstPage = "Overview";
        OpenPage(firstPage);
        Body.AddChild(Ui.ListAndDetails(topics, details, 690, 440));
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        string page = _activePage;
        int selectedLoan = _selectedLoan;
        int filter = _loanFilter.Selected;
        var restoreList = page switch
        {
            "Store loans" => Ui.CaptureTableReturn(_loans),
            "Upcoming bills" => Ui.CaptureTableReturn(_bills),
            _ => null,
        };
        return () =>
        {
            _openPage(page);
            if (page == "Store loans")
            {
                _loanFilter.Select(filter);
                _selectedLoan = selectedLoan;
                _shownLoans = null;
                RefreshLoans(_session.Sim);
            }
            restoreList?.Invoke();
        };
    }

    /// <summary>Opens the Store loans page, for a message about a loan.</summary>
    public void ShowLoans(int? loanId = null)
    {
        _showLoanPage();
        if (loanId is not { } id) return;
        if (_session.Sim.Loans.FirstOrDefault(l => l.Id == id) is { } target && !MatchesLoanFilter(target, _loanFilter.Selected))
            _loanFilter.Select(0);
        _shownLoans = null;
        _selectedLoan = id;
        RefreshLoans(_session.Sim);
        Ui.RevealListRow(_loans, id);
    }

    private static readonly string[] LoanFilters = ["All loans", "Watching: behind or being towed", "Still paying", "Finished"];

    private static bool Watching(StoreLoan loan) =>
        loan.Status == LoanStatus.Towing || loan.Status == LoanStatus.Open && loan.PaymentsMissed > 0;

    private static bool MatchesLoanFilter(StoreLoan loan, int filter) => filter switch
    {
        1 => Watching(loan),
        2 => loan.Status == LoanStatus.Open,
        3 => loan.Status is LoanStatus.PaidOff or LoanStatus.Repossessed or LoanStatus.Lost or LoanStatus.Sold,
        _ => true,
    };

    private void ConfirmLoanAction(ISimCommand command)
    {
        var sim = _session.Sim;
        var loan = sim.Loans.FirstOrDefault(l => l.Id == _selectedLoan);
        if (loan is not { Status: LoanStatus.Open, Owed: > 0 }) return;
        long owed = loan.Owed;
        long offer = StoreLoans.BuyoutValue(loan);
        int missed = loan.PaymentsMissed;
        string decision = command switch
        {
            SellLoanCommand => $"Sell this note for {Ui.Money(offer)} now?\nYou give up future payments and write off {Ui.Money(owed - offer)}.",
            ForgiveLoanCommand => $"Forgive the full {Ui.Money(owed)} balance?\nThe buyer keeps the car. You receive no cash.",
            RepossessLoanCommand => $"Start repossession now?\nMissed payments: {missed}. Towing costs may apply.",
            _ => throw new ArgumentException(nameof(command)),
        };
        _session.RequestConfirm($"{loan.BuyerName} · {loan.CarDescription}\nBalance owed: {Ui.Money(owed)}\n{decision}", () =>
        {
            if (!ReferenceEquals(sim, _session.Sim) || loan.Status != LoanStatus.Open || loan.Owed != owed
                || loan.PaymentsMissed != missed || StoreLoans.BuyoutValue(loan) != offer)
            {
                _session.Notify("The loan changed. Review it again before continuing.");
                return;
            }
            _session.Issue(command);
        });
    }

    private void ShowLoanDetail(DealershipTycoon.Sim.Simulation sim)
    {
        var loan = sim.Loans.FirstOrDefault(l => l.Id == _selectedLoan);
        _loanDetail.Text = loan is not null ? LoanDetails.Describe(sim, loan) : "Pick a loan to see its details.";
        _selectedLoanCarId = loan is { Status: LoanStatus.Repossessed } && sim.FindCar(loan.CarId) is not null ? loan.CarId : 0;
        _openRepoCar.Visible = _selectedLoanCarId != 0;
        _selectedLoanBuyerId = loan is not null && sim.State.PeopleRegistry.ContainsKey(loan.BuyerPersonId) ? loan.BuyerPersonId : 0;
        _openBuyerWiki.Visible = _selectedLoanBuyerId != 0;

        bool isOpen = loan is { Status: LoanStatus.Open, Owed: > 0 };
        _grantGraceBtn.Visible = isOpen && loan!.PaymentsMissed > 0;
        _grantGraceBtn.Disabled = loan is { GraceUsed: true };
        _grantGraceBtn.Text = loan is { GraceUsed: true } ? "Grace used" : "Grant grace (+4d)";
        _earlyRepoBtn.Visible = isOpen && loan!.PaymentsMissed >= 1;
        long buyout = isOpen ? StoreLoans.BuyoutValue(loan!) : 0;
        _sellLoanBtn.Visible = isOpen && buyout > 0;
        _sellLoanBtn.Text = $"Sell note ({Ui.Money(buyout)})…";
        _forgiveLoanBtn.Visible = isOpen;
    }

    private void RefreshLoans(DealershipTycoon.Sim.Simulation sim)
    {
        var rules = sim.State.Rules;
        _terms.Text = rules.LendingEnabled
            ? $"Offering loans to {rules.WeakestCredit} credit or better, from {rules.MinDownPercent}% down at {StoreLoans.CurrentApr(sim):P1} APR."
            : "You are not offering store loans.";
        _whoQualifies.Text = rules.LendingEnabled ? PoliciesWindow.WhoQualifies(StoreLoans.ShareWhoQualify(rules.WeakestCredit, rules.MinDownPercent)) : "Turn them on in Store policies.";

        _towLine.Text = sim.FindTowTruck() is { } truck
            ? $"Repossessions: {sim.Describe(truck)} ({truck.Condition}/100 shape) — "
              + (sim.CanDispatchTowTruck(out string why)
                  ? $"ready for same-day pickups (~{Ui.Money(StoreLoans.OwnTruckFee)} fuel)."
                  : $"down ({why}), hiring {Ui.Money(StoreLoans.RepossessionFee)} tow company until fixed.")
            : rules.OwnsTowTruck
                ? $"Repossessions: your own tow truck gets the car back the same day for about {Ui.Money(StoreLoans.OwnTruckFee)}."
                : $"Repossessions: a tow company charges {Ui.Money(StoreLoans.RepossessionFee)} and brings the car back {StoreLoans.HiredTowDays} days later. "
                    + $"Used tow trucks start at {Ui.Money(StoreLoans.RoughTowTruckPrice)} rough / {Ui.Money(StoreLoans.GoodTowTruckPrice)} good in Store policies.";

        var all = sim.Loans;
        var key = (all.Count, sim.Today, all.Sum(l => l.Owed), all.Sum(l => (l.Status == LoanStatus.Open ? l.PaymentsMissed : 0) + (int)l.Status * 100), all.Count(l => l.GraceUsed), _loanFilter.Selected);
        if (ReferenceEquals(sim, _lastSim) && _shownLoans == key) return;
        _shownLoans = key;

        var open = all.Where(l => l.Status is LoanStatus.Open or LoanStatus.Towing).ToList();
        int behind = open.Count(Watching);
        long lost = sim.Ledger.Disposals.Where(d => d.Kind == DisposalKind.WriteOff).Sum(d => d.Invested - d.Price);
        _loanSummary.Text = $"{open.Count} open loan{(open.Count == 1 ? "" : "s")}, {Ui.Money(open.Sum(l => l.Owed))} still owed to you"
            + (behind > 0 ? $", {behind} behind" : "") + ".\n"
            + $"Due in the next {DealershipTycoon.Sim.Economy.CashOutlook.Days} days if everyone pays: {Ui.Money(sim.LoanPaymentsDueWithin(DealershipTycoon.Sim.Economy.CashOutlook.Days))}."
            + (lost > 0 ? $"  Written off so far: {Ui.Money(lost)}." : "");

        var anchor = Ui.CaptureListPosition(_loans);
        _loans.Clear();
        var root = _loans.CreateItem();
        // Open loans first, the late ones at the top, then finished ones, newest first.
        var shown = all.Where(l => MatchesLoanFilter(l, _loanFilter.Selected));
        foreach (var loan in shown.OrderBy(l => l.Status is LoanStatus.Open or LoanStatus.Towing ? 0 : 1).ThenByDescending(l => l.Status == LoanStatus.Towing)
                     .ThenByDescending(l => l.PaymentsMissed).ThenByDescending(l => l.Id))
        {
            var item = _loans.CreateItem(root);
            item.SetMetadata(0, loan.Id);
            if (loan.Id == _selectedLoan) item.Select(0);
            bool isOpen = loan.Status == LoanStatus.Open;
            bool towing = loan.Status == LoanStatus.Towing;
            _loanColumns.Set(item, 0, loan.BuyerName);
            _loanColumns.Set(item, 1, Ui.ShortCarName(loan.CarDescription), tip: loan.CarDescription);
            _loanColumns.Wrap(item, 1);
            _loanColumns.Set(item, 2, $"{loan.Credit} ({loan.BuyerCreditScore})", sortValue: loan.BuyerCreditScore);
            _loanColumns.Set(item, 3, $"{loan.PaymentsMade} of {loan.PaymentsDue}", sortValue: loan.PaymentsMade);
            _loanColumns.Set(item, 4, Ui.Money(loan.Owed), sortValue: loan.Owed);
            int days = loan.NextDueDay - sim.Today;
            _loanColumns.Set(item, 5, !isOpen ? "—" : days <= 0 ? "Today" : days == 1 ? "Tomorrow" : $"{days} days",
                tip: isOpen ? $"{Ui.Money(loan.NextPayment)} due" : "", sortValue: isOpen ? days : null);
            _loanColumns.Set(item, 6, LoanDetails.StatusText(loan),
                towing || isOpen && loan.PaymentsMissed > 0 ? UiTheme.Negative : null);
            if (!isOpen && !towing) for (int column = 0; column < _loans.Columns; column++) item.SetCustomColor(column, UiTheme.Muted);
        }

        Ui.RestoreTableSelection(_loans);
        if (_loans.GetSelected() is null) _selectedLoan = 0;
        ShowLoanDetail(sim);
        _loans.Visible = root.GetFirstChild() is not null;
        _loanGrip.Visible = _loans.Visible;
        _noLoans.Visible = !_loans.Visible;
        _noLoans.Text = all.Count == 0 ? "No store loans yet." : "No loans match this filter. Choose All loans to see every borrower.";
        _loanFilter.Visible = all.Count > 0;
        Ui.RestoreListPosition(_loans, anchor);
    }

    private void RefreshBills()
    {
        var sim = _session.Sim;
        var days = sim.UpcomingBills();
        if (_firstBill == sim.NextBillingDay && days.SequenceEqual(_lastBills) && ReferenceEquals(_lastSim, sim)) return;
        _lastBills = days;
        _firstBill = sim.NextBillingDay;
        int shortage = Enumerable.Range(0, days.Count).FirstOrDefault(i => days[i].CashAfterBills < 0, -1);
        _billSummary.Text = sim.State.Rules.Sandbox ? "Sandbox · bills do not reduce your cash."
            : shortage >= 0 ? $"First projected shortfall · {sim.Calendar.DateOf(_firstBill + shortage).FormatCompact(sim.Calendar.DaysPerMonth)} · {Ui.Money(-days[shortage].CashAfterBills)} needed."
            : $"Bills total {Ui.Money(days.Sum(d => d.Bills))} · Cash left {Ui.Money(days[^1].CashAfterBills)}.";
        _billSummary.Modulate = shortage >= 0 ? UiTheme.Negative : Colors.White;
        _bills.Clear();
        var root = _bills.CreateItem();
        for (int i = 0; i < days.Count; i++)
        {
            var bill = days[i];
            int day = _firstBill + i;
            var date = sim.Calendar.DateOf(day);
            var row = _bills.CreateItem(root);
            row.SetMetadata(0, day);
            _billColumns.Set(row, 0, $"{date.ShortMonthName} {date.DayOfMonth}", tip: date.FormatCompact(sim.Calendar.DaysPerMonth), sortValue: day);
            _billColumns.Set(row, 1, Ui.Money(bill.Wages + bill.Upkeep), tip: $"Wages {Ui.Money(bill.Wages)} · Upkeep and ads {Ui.Money(bill.Upkeep)}", sortValue: bill.Wages + bill.Upkeep);
            _billColumns.Set(row, 2, Ui.Money(bill.Interest), sortValue: bill.Interest);
            _billColumns.Set(row, 3, Ui.Money(bill.LoanPaydowns), sortValue: bill.LoanPaydowns);
            _billColumns.Set(row, 4, Ui.Money(bill.BankLoanPayments), sortValue: bill.BankLoanPayments);
            _billColumns.Set(row, 5, Ui.Money(bill.Bills), sortValue: bill.Bills);
            _billColumns.Set(row, 6, Ui.Money(bill.CashAfterBills), bill.CashAfterBills < 0 ? UiTheme.Negative : UiTheme.Positive, sortValue: bill.CashAfterBills);
            _billColumns.Set(row, 7, Ui.Money(bill.Wages), sortValue: bill.Wages);
            _billColumns.Set(row, 8, Ui.Money(bill.Upkeep), sortValue: bill.Upkeep);
        }
        Ui.RestoreTableSelection(_bills);
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var ledger = sim.Ledger;
        var rules = sim.State.Rules;
        RefreshLoans(sim);
        RefreshCredit(sim);
        RefreshComebacks(sim);

        string health = rules.Bankrupt
            ? "  ·  BANKRUPT — GAME OVER"
            : ledger.DaysNegativeCash > 0 ? $"  ·  {ledger.DaysNegativeCash} days in the red" : string.Empty;
        int complaints = DealershipTycoon.Sim.Systems.Comebacks.ComplaintsThisYear(sim);
        string legal = DealershipTycoon.Sim.Systems.Comebacks.Suspended(sim)
            ? $"  ·  LICENCE SUSPENDED, no customers for {sim.State.LicenceSuspendedUntilDay - sim.Today} more days"
            : complaints > 0 ? $"  ·  {complaints} of {DealershipTycoon.Sim.Systems.Comebacks.ComplaintsForSuspension} complaints this year" : string.Empty;
        _summary.Text = $"Cash {Ui.Money(ledger.Cash)}. Business credit {ledger.CreditScore} ({BankLoans.CreditRating(ledger.CreditScore)}). Car loan {Ui.Money(ledger.FloorplanBalance)} / {Ui.Money(ledger.FloorplanLimit)} ({BankLoans.FloorplanApr(ledger.CreditScore, BankLoans.EffectivePrimeRate(sim)):P1} APR). "
                        + $"Reputation {sim.State.Reputation:P0}{health}{legal}{(rules.EverSandbox ? "  ·  sandbox game" : string.Empty)}";
        _summary.Modulate = rules.Bankrupt || ledger.Cash < 0 ? UiTheme.Negative : Colors.White;

        var outlook = sim.GetCashOutlook();
        if (_activePage == "Upcoming bills") RefreshBills();
        _cashOutlook.Visible = !rules.Sandbox;
        _cashOutlook.Text = $"Next {CashOutlook.Days} days at today's costs · {Ui.Money(outlook.Bills)} in bills\n"
            + $"Wages {Ui.Money(outlook.Wages)} · Upkeep {Ui.Money(outlook.Upkeep)} · Interest {Ui.Money(outlook.Interest)} · Early car-loan payments {Ui.Money(outlook.LoanPaydowns)}"
            + (outlook.BankLoanPayments > 0 ? $" · Bank loan {Ui.Money(outlook.BankLoanPayments)}" : "")
            + $"\nCash after those bills, with no new sales or purchases: {Ui.Money(outlook.CashAfterBills)}."
            + (sim.LoanPaymentsDueWithin(CashOutlook.Days) is > 0 and var due ? $"\nNot counted: {Ui.Money(due)} due from store loans, if everyone pays." : "");
        _cashOutlook.Modulate = outlook.CashAfterBills < 0 ? UiTheme.Negative : UiTheme.Muted;
        RefreshCashRecovery(sim, outlook);

        int month = sim.Calendar.MonthIndexOf(sim.Today);
        if (ReferenceEquals(sim, _lastSim) && month == _shownMonth && ledger.Disposals.Count == _shownDisposals
            && sim.Cars.Count == _shownCars && ledger.Entries.Count == _shownEntries)
        {
            return;
        }

        _lastSim = sim; _shownMonth = month; _shownDisposals = ledger.Disposals.Count; _shownCars = sim.Cars.Count;
        _shownEntries = ledger.Entries.Count;
        var calendar = sim.Calendar;
        int thisMonthIdx = calendar.MonthIndexOf(sim.Today);
        int lastMonthIdx = thisMonthIdx - 1;
        var thisMonth = calendar.MonthDate(thisMonthIdx);
        var lastMonth = calendar.MonthDate(lastMonthIdx);
        bool InMonth(int day, int monthIdx) => calendar.MonthIndexOf(day) == monthIdx;

        foreach (var child in _flows.GetChildren())
        {
            _flows.RemoveChild(child);
            child.QueueFree();
        }

        _flows.AddChild(Ui.Label(string.Empty));
        _flows.AddChild(Ui.Label(thisMonth.FormatMonthYear(), UiTheme.Muted));
        _flows.AddChild(Ui.Label(lastMonthIdx >= 0 ? lastMonth.FormatMonthYear() : "Prior", UiTheme.Muted));
        long totalThis = 0, totalLast = 0;
        foreach (var category in Enum.GetValues<LedgerCategory>())
        {
            long now = ledger.Entries.Where(e => e.Category == category && InMonth(e.DayIndex, thisMonthIdx)).Sum(e => e.Amount);
            long before = lastMonthIdx >= 0
                ? ledger.Entries.Where(e => e.Category == category && InMonth(e.DayIndex, lastMonthIdx)).Sum(e => e.Amount)
                : 0;
            if (now == 0 && before == 0)
            {
                continue;
            }

            totalThis += now;
            totalLast += before;
            _flows.AddChild(Ui.Label(CategoryName(category)));
            _flows.AddChild(MoneyLabel(now));
            _flows.AddChild(MoneyLabel(before));
        }

        _flows.AddChild(Ui.Label("Net change in cash", UiTheme.Accent));
        _flows.AddChild(MoneyLabel(totalThis));
        _flows.AddChild(MoneyLabel(totalLast));

        var monthDisposals = ledger.Disposals.Where(d => InMonth(d.DayIndex, thisMonthIdx)).ToList();
        long carProfit = monthDisposals.Sum(d => d.Profit);
        long runningCosts = DealershipAnalytics.ComputeMonthOperatingCosts(sim, thisMonthIdx);
        long profit = carProfit - runningCosts;
        _headline.Text = $"{thisMonth.FullMonthName} so far: {Ui.SignedMoney(profit)} profit";
        _headline.Modulate = profit >= 0 ? UiTheme.Positive : UiTheme.Negative;
        _headlineDetail.Text = $"Cars out: {monthDisposals.Count(d => d.Kind != DisposalKind.WriteOff)} ({Ui.SignedMoney(carProfit)})  ·  running costs {Ui.Money(runningCosts)}";
        RefreshOverview(sim, thisMonthIdx, lastMonthIdx);
        var retail = monthDisposals.Where(d => d.Kind == DisposalKind.Retail).ToList();
        var wholesale = monthDisposals.Where(d => d.Kind == DisposalKind.Wholesale).ToList();
        var stolen = monthDisposals.Where(d => d.Kind == DisposalKind.Stolen).ToList();
        var auctioned = monthDisposals.Where(d => d.Kind == DisposalKind.Auction).ToList();
        var returned = monthDisposals.Where(d => d.Kind == DisposalKind.Returned).ToList();
        var notesSold = monthDisposals.Where(d => d.IsNoteSale).ToList();
        var written = monthDisposals.Where(d => d.Kind == DisposalKind.WriteOff && !d.IsNoteSale).ToList();
        int lent = retail.Count(d => d.OnStoreLoan);
        _cars.Text =
            $"Sold to customers: {retail.Count}{(lent > 0 ? $" ({lent} on store loans)" : "")}\n"
            + (retail.Count > 0
                ? $"  profit {Ui.SignedMoney(retail.Sum(d => d.Profit))}, about {Ui.Money(retail.Sum(d => d.Profit) / retail.Count)} a car\n"
                  + $"  on the lot {retail.Average(d => d.DaysInStock):0} days on average\n"
                : string.Empty)
            + $"Sold to dealers: {wholesale.Count}{(wholesale.Count > 0 ? $" ({Ui.SignedMoney(wholesale.Sum(d => d.Profit))})" : string.Empty)}\n"
            + $"Sold at auction: {auctioned.Count}{(auctioned.Count > 0 ? $" ({Ui.SignedMoney(auctioned.Sum(d => d.Profit))})" : string.Empty)}\n"
            + $"Returned to the auction: {returned.Count}{(returned.Count > 0 ? $" ({Ui.SignedMoney(returned.Sum(d => d.Profit))})" : string.Empty)}\n"
            + $"Stolen: {stolen.Count}{(stolen.Count > 0 ? $" ({Ui.Money(-stolen.Sum(d => d.Invested))})" : string.Empty)}\n"
            + (written.Count > 0 ? $"Store loans that went bad: {written.Count} ({Ui.SignedMoney(written.Sum(d => d.Profit))})\n" : "")
            + (notesSold.Count > 0 ? $"Store loan notes sold: {notesSold.Count} ({Ui.Money(-notesSold.Sum(d => d.Profit))} discount)\n" : "")
            + $"In stock now: {sim.Cars.Count}";

        _recent.Text = string.Join("\n", ledger.Entries.TakeLast(9).Reverse()
            .Select(e =>
            {
                var d = calendar.DateOf(e.DayIndex);
                return $"{d.ShortMonthName} {d.DayOfMonth}  {Ui.SignedMoney(e.Amount),9}  {e.Memo}";
            }));
    }

    private void RefreshCashRecovery(DealershipTycoon.Sim.Simulation sim, CashOutlook outlook)
    {
        _cashRecoveryCard.Visible = !sim.State.Rules.Sandbox && !sim.State.Rules.Bankrupt && outlook.CashAfterBills < 0;
        if (!_cashRecoveryCard.Visible) return;

        var sale = sim.FindCashRecoverySale(outlook);
        _cashRecoveryCarId = sale?.CarId ?? 0;
        _reviewCashSale.Visible = sale is not null;
        long borrowable = BankLoans.MaxBorrowable(sim);
        _openBankLoans.Visible = !sim.State.Rules.Bankrupt;
        string bankLine = borrowable >= BankLoans.MinLoanAmount
            ? $"Bank loan option: up to {Ui.Money(borrowable)} available in Credit & bank loans."
            : "Bank loan option: none available right now (credit limit reached, low credit score, or defaulted loan).";

        if (sale is not { } quote || sim.FindCar(quote.CarId) is not { } car)
        {
            _cashRecovery.Text = $"No car available for a dealer sale would raise cash after paying its loan.\n{bankLine}";
            return;
        }

        long remaining = outlook.CashAfterBills + quote.CashAfterPayoff;
        _cashRecovery.Text = $"Dealer sale to consider · {sim.Describe(car)}\n"
            + $"Cash today after paying off its car loan {Ui.SignedMoney(quote.CashAfterPayoff)} · Sale profit {Ui.SignedMoney(quote.Profit)}\n"
            + (remaining >= 0 ? "This would cover the estimated cash gap."
                : $"You'd still be short by about {Ui.Money(-remaining)} at the current bill estimate.")
            + $"\n{bankLine}";
    }

    /// <summary>This month against last month, plus what's tied up in stock.</summary>
    private void RefreshOverview(DealershipTycoon.Sim.Simulation sim, int thisMonthIdx, int lastMonthIdx)
    {
        var ledger = sim.Ledger;
        var calendar = sim.Calendar;
        foreach (var child in _overview.GetChildren())
        {
            _overview.RemoveChild(child);
            child.QueueFree();
        }

        IEnumerable<CarDisposal> Out(int m) => ledger.Disposals.Where(d => calendar.MonthIndexOf(d.DayIndex) == m);
        long Spent(int m, params LedgerCategory[] categories) =>
            ledger.Entries.Where(e => categories.Contains(e.Category) && calendar.MonthIndexOf(e.DayIndex) == m).Sum(e => e.Amount);

        string Retail(int m, Func<List<CarDisposal>, string> show)
        {
            var sold = Out(m).Where(d => d.Kind == DisposalKind.Retail).ToList();
            return sold.Count == 0 ? "-" : show(sold);
        }

        string Elsewhere(int m)
        {
            var other = Out(m).Where(d => d.Kind is DisposalKind.Wholesale or DisposalKind.Auction).ToList();
            return other.Count == 0 ? "-" : $"{other.Count} ({Ui.SignedMoney(other.Sum(d => d.Profit))})";
        }

        bool hasLast = lastMonthIdx >= 0;
        void Row(string name, Func<int, string> value)
        {
            _overview.AddChild(Ui.Term(name));
            _overview.AddChild(Ui.Label(value(thisMonthIdx)));
            _overview.AddChild(Ui.Label(hasLast ? value(lastMonthIdx) : "-", UiTheme.Muted));
        }

        _overview.AddChild(Ui.Label(""));
        _overview.AddChild(Ui.Label(calendar.MonthDate(thisMonthIdx).FormatMonthYear(), UiTheme.Muted));
        _overview.AddChild(Ui.Label(hasLast ? calendar.MonthDate(lastMonthIdx).FormatMonthYear() : "", UiTheme.Muted));
        Row("Profit", m => Ui.SignedMoney(DealershipAnalytics.ComputeMonthNetProfit(sim, m)));
        Row("Sold to customers", m => Retail(m, sold => sold.Count.ToString()));
        Row("Profit per car", m => Retail(m, sold => Ui.SignedMoney(sold.Sum(d => d.Profit) / sold.Count)));
        Row("Days to sell", m => Retail(m, sold => $"{sold.Average(d => d.DaysInStock):0}"));
        Row("Sold to dealers / auction", Elsewhere);
        Row("Car loan interest", m => Ui.Money(-Spent(m, LedgerCategory.FloorplanInterest)));
        Row("Comebacks", m => Ui.Money(-Spent(m, LedgerCategory.Comebacks)));
        if (sim.Loans.Count > 0)
        {
            Row("Store loan losses", m => Ui.Money(-Out(m).Where(d => d.Kind == DisposalKind.WriteOff).Sum(d => d.Profit)
                - Spent(m, LedgerCategory.Repossession)));
        }

        Row("Wages and running costs", m => Ui.Money(-Spent(m, LedgerCategory.Wages, LedgerCategory.Utilities, LedgerCategory.Advertising, LedgerCategory.Other)));

        long invested = sim.Cars.Values.Sum(c => c.TotalInvested);
        int aged = sim.Cars.Values.Count(c => c.DaysInStock(sim.Today) >= 30);
        double used = ledger.FloorplanLimit > 0 ? (double)ledger.FloorplanBalance / ledger.FloorplanLimit : 0;
        _stock.Text = $"In stock: {sim.Cars.Count} car{(sim.Cars.Count == 1 ? "" : "s")}, {Ui.Money(invested)} invested"
                      + (aged > 0 ? $", {aged} over 30 days" : "")
                      + $". Car loan {Ui.Money(ledger.FloorplanBalance)} of {Ui.Money(ledger.FloorplanLimit)} ({used:P0}).";
    }

    private static Label MoneyLabel(long amount) =>
        Ui.Label(Ui.SignedMoney(amount), amount < 0 ? UiTheme.Negative : amount > 0 ? UiTheme.Positive : UiTheme.Muted);

    private static string CategoryName(LedgerCategory category) => category switch
    {
        LedgerCategory.CarSales => "Car sales",
        LedgerCategory.CarPurchases => "Car purchases",
        LedgerCategory.AuctionFees => "Auction fees",
        LedgerCategory.FactoryDelivery => "Factory delivery fees",
        LedgerCategory.Wholesale => "Sold to dealers",
        LedgerCategory.Recon => "Repairs",
        LedgerCategory.Wages => "Wages",
        LedgerCategory.Utilities => "Rent and utilities",
        LedgerCategory.FloorplanInterest => "Car loan interest",
        LedgerCategory.FloorplanCurtailment => "Car loan: early paydowns",
        LedgerCategory.FloorplanPayoff => "Car loan paid back",
        LedgerCategory.Construction => "Construction",
        LedgerCategory.DemolitionRefund => "Demolition refunds",
        LedgerCategory.Theft => "Theft (insurance deductible)",
        LedgerCategory.Comebacks => "Comebacks (warranty and goodwill repairs)",
        LedgerCategory.LoanPayments => "Store loan payments",
        LedgerCategory.Repossession => "Repossession fees",
        LedgerCategory.BankLoanProceeds => "Bank loan proceeds",
        LedgerCategory.BankLoanPayments => "Bank loan payments",
        LedgerCategory.Advertising => "Advertising & marketing",
        _ => "Other",
    };
}

/// <summary>The game menu: save, load, start over, quit.</summary>
public partial class GameMenuWindow : HudWindow
{
    public void Bind(GameSession session)
    {
        BuildFrame("Game", new Vector2(320, 0));
        Body.AddChild(UiTheme.Primary(Ui.Button("Save game", () => session.ShowWindow("save"))));
        Body.AddChild(Ui.Button("Load game", () => session.ShowWindow("save"), "Load, rename, or delete saved games"));
        Body.AddChild(Ui.Button("Quicksave (F5)", () => session.RequestAction(GameAction.QuickSave)));
        Body.AddChild(Ui.Button("Quickload (F9)", () => session.RequestAction(GameAction.QuickLoad)));
        Body.AddChild(Ui.Button("Settings", () => session.ShowWindow("settings")));
        Body.AddChild(Ui.Button("Main menu", () => session.RequestAction(GameAction.MainMenu)));
        Body.AddChild(Ui.Button("Quit to desktop", () => session.RequestAction(GameAction.Quit)));
        Body.AddChild(new HSeparator());
        Body.AddChild(Ui.Button("Controls (F1)", () => session.RequestWindow("controls"), "Every key and mouse control"));
        Body.AddChild(UiTheme.Ghost(Ui.Button("Open logs folder", () =>
        {
            string folder = ProjectSettings.GlobalizePath("user://logs");
            Directory.CreateDirectory(folder);
            OS.ShellOpen(folder);
        }, "Open the session log folder to share playtest logs or bug reports")));
        var edgePan = new CheckBox { Text = "Pan when the mouse touches the window edge", FocusMode = FocusModeEnum.None, ButtonPressed = GameSettings.EdgePan };
        edgePan.Toggled += on => GameSettings.EdgePan = on;
        void SyncEdgePan() => edgePan.SetPressedNoSignal(GameSettings.EdgePan);
        edgePan.TreeEntered += () => GameSettings.Changed += SyncEdgePan;
        edgePan.TreeExiting += () => GameSettings.Changed -= SyncEdgePan;
        Body.AddChild(edgePan);
    }

    protected override void Refresh()
    {
    }
}
