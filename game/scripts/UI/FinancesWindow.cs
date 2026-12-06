using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Monthly money: cash in and out by category for this month and last, how the cars sold did, recent
/// transactions, and store policies (trade-ins, sandbox).
/// </summary>
public partial class FinancesWindow : HudWindow
{
    private GameSession _session = null!;
    private Label _summary = null!;
    private Label _cashOutlook = null!;
    private Label _headline = null!;
    private Label _headlineDetail = null!;
    private GridContainer _flows = null!;
    private GridContainer _overview = null!;
    private Label _stock = null!;
    private Label _cars = null!;
    private Label _recent = null!;
    private CheckBox _tradeIns = null!;
    private CheckBox _sandbox = null!;
    private OptionButton _defaultGuide = null!;
    private SpinBox _goodwill = null!;
    private int _shownEntries = -1;

    private int _shownMonth = -1, _shownDisposals = -1, _shownCars = -1;
    private CheckBox _lending = null!;
    private OptionButton _weakest = null!;
    private SpinBox _minDown = null!;
    private Label _loanSummary = null!;
    private Label _whoQualifies = null!;
    private Label _noLoans = null!;
    private Tree _loans = null!;
    private (int Count, int Day, long Owed, int Missed)? _shownLoans;
    private Action _showLoanPage = () => { };
    private DealershipTycoon.Sim.Simulation? _lastSim;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Money", new Vector2(960, 0));
        _headline = Ui.Label("", UiTheme.Positive, 23);
        _headlineDetail = Ui.Text("", 920, UiTheme.Muted, 14);
        _summary = Ui.Text("", 920, null, 14);
        Body.AddChild(Ui.Column(6, _headline, _headlineDetail, _summary));
        var topics = Ui.List(["Look at"], [205], new Vector2(220, 400), sortable: false);
        var root = topics.CreateItem();
        var details = Ui.Column(8);
        var pages = new Dictionary<string, Control>();
        void Page(string title, params Control[] controls)
        {
            var page = Ui.Column(8, controls); pages[title] = page; details.AddChild(page);
            var item = topics.CreateItem(root); item.SetText(0, title); item.SetMetadata(0, title);
        }
        _overview = new GridContainer { Columns = 3 }; _overview.AddThemeConstantOverride("h_separation", 28);
        _overview.AddThemeConstantOverride("v_separation", 4);
        _cashOutlook = Ui.Text("", 650, null, 14);
        _stock = Ui.Text("", 650, null, 14);
        Page("Overview", _cashOutlook, Ui.Label("This month at a glance", UiTheme.Accent, 20), _overview, new HSeparator(), _stock,
            Ui.Text("Profit is counted when a car leaves the store. Construction and paying down the car loan move cash but not profit: see Cash in and out. A store loan counts in full on the day of the sale; what never arrives is written off.", 650, UiTheme.Muted, 13));
        _flows = new GridContainer { Columns = 3 }; _flows.AddThemeConstantOverride("h_separation", 24);
        Page("Cash in and out", Ui.Label("Cash in and out", UiTheme.Accent, 20), _flows);
        _cars = Ui.Text("", 650, null, 14);
        Page("Cars sold", Ui.Label("Cars this month", UiTheme.Accent, 20), _cars);
        _recent = Ui.Text("", 650, null, 14);
        Page("Recent payments", Ui.Label("Recent payments", UiTheme.Accent, 20), _recent);
        _lending = new CheckBox { Text = "Offer store loans", FocusMode = FocusModeEnum.None };
        _lending.Toggled += _ => IssueLendingPolicy();
        _weakest = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var grade in Enum.GetValues<CreditGrade>()) _weakest.AddItem(grade.ToString(), (int)grade);
        _weakest.ItemSelected += _ => IssueLendingPolicy();
        _minDown = new SpinBox
        {
            MinValue = StoreLoans.MinDownPercent, MaxValue = StoreLoans.MaxDownPercent, Step = 1, CustomArrowStep = 5,
            Value = StoreLoans.DefaultDownPercent, Suffix = "%", CustomMinimumSize = new Vector2(100, 0), SelectAllOnFocus = true,
        };
        _minDown.ValueChanged += _ => IssueLendingPolicy();
        _loanSummary = Ui.Text("", 650, null, 14);
        _whoQualifies = Ui.Text("", 650, null, 14);
        _loans = Ui.List(["Buyer", "Car", "Credit", "Paid", "Owed", "Next", "Status"], [118, 150, 58, 48, 70, 70, 120], new Vector2(650, 190));
        ListSorter.SortByValue(_loans, 5);
        _noLoans = Ui.Text("No store loans yet.", 650, UiTheme.Muted, 13);
        Page("Store loans", Ui.Label("Store loans", UiTheme.Accent, 20),
            Ui.Text("Sell to buyers the banks turn down and collect the money yourself (Buy Here Pay Here). While you offer loans, extra shoppers come who need one.", 650, null, 14),
            _lending,
            Ui.Row(8, Ui.Label("Weakest credit you'll lend to:"), _weakest, Ui.Label("Smallest down payment:"), _minDown),
            _whoQualifies,
            Ui.Text($"The price is your asking price plus {StoreLoans.PriceMarkup:P0}, plus {StoreLoans.FinanceCharge:P0} on the money borrowed, "
                + $"in {StoreLoans.Payments} payments {StoreLoans.DaysBetweenPayments} days apart. The bank is paid for the car the day it leaves. "
                + $"Weaker credit stops paying more often; more money down keeps people paying. Miss {StoreLoans.MissesBeforeRepossession} payments "
                + $"and the car is repossessed for {Ui.Money(StoreLoans.RepossessionFee)}, if it can be found.", 650, UiTheme.Muted, 13),
            new HSeparator(), _loanSummary, _noLoans, _loans);
        _tradeIns = new CheckBox { Text = "Salespeople take trade-ins", FocusMode = FocusModeEnum.None };
        _tradeIns.Toggled += on => _session.Issue(new SetTradeInPolicyCommand(on));
        _sandbox = new CheckBox { Text = "Sandbox: unlimited cash, no bankruptcy", FocusMode = FocusModeEnum.None };
        _sandbox.Toggled += on => _session.Issue(new SetSandboxCommand(on));
        _defaultGuide = new OptionButton { FocusMode = FocusModeEnum.None };
        _defaultGuide.AddItem("As Is", (int)BuyersGuide.AsIs);
        _defaultGuide.AddItem("30-day warranty", (int)BuyersGuide.Warranty30);
        _defaultGuide.ItemSelected += _ => IssueSalesPolicy();
        _goodwill = Ui.MoneyBox(0, 5_000, 50, DealershipTycoon.Sim.Systems.Comebacks.DefaultGoodwillLimit);
        _goodwill.ValueChanged += _ => IssueSalesPolicy();
        Page("Store policies", Ui.Label("Store policies", UiTheme.Accent, 20), _tradeIns,
            Ui.Text("Salespeople keep accepted trade-ins for resale. The deal window shows how keeping the car or selling it to a dealer affects cash today.", 650, UiTheme.Muted, 13),
            Ui.Row(8, Ui.Term("Buyers Guide"), Ui.Label("for cars you buy from now on:"), _defaultGuide),
            Ui.Text("Change single cars in Cars. A warranty sells for a bit more; you pay for what breaks in the first month.", 650, UiTheme.Muted, 13),
            Ui.Row(8, Ui.Label("Help As Is buyers who come back with repairs up to"), _goodwill),
            Ui.Text("Above this you refuse and your reputation suffers. Problems you knew about never come back: buyers saw them and paid less.", 650, UiTheme.Muted, 13),
            _sandbox,
            Ui.Text("Using sandbox marks this career as a sandbox game, even if you switch it off later.", 650, UiTheme.Muted, 13));
        void ShowPage(string title) { foreach (var page in pages) page.Value.Visible = page.Key == title; }
        topics.ItemSelected += () => { if (topics.GetSelected() is { } item) ShowPage(item.GetMetadata(0).AsString()); };
        _showLoanPage = () =>
        {
            for (var item = root.GetFirstChild(); item is not null; item = item.GetNext())
                if (item.GetMetadata(0).AsString() == "Store loans") item.Select(0);
            ShowPage("Store loans");
        };
        Ui.OnTextRowContextClick(topics, (title, position) =>
        {
            var options = new List<ContextOption> { new("Open " + title, () =>
            {
                for (var item = root.GetFirstChild(); item is not null; item = item.GetNext())
                    if (item.GetMetadata(0).AsString() == title) item.Select(0);
                ShowPage(title);
            }) };
            string? report = title switch { "Recent payments" => _recent.Text, "Cars sold" => _cars.Text, "Overview" => _summary.Text, _ => null };
            if (!string.IsNullOrWhiteSpace(report))
                options.Add(new("Copy " + (title == "Overview" ? "summary" : "report"), () => DisplayServer.ClipboardSet(report)));
            session.ShowContextMenu(position, options);
        });
        string firstPage = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--money-page="))?.Split('=', 2)[1] ?? "Overview";
        if (!pages.ContainsKey(firstPage)) firstPage = "Overview";
        for (var item = root.GetFirstChild(); item is not null; item = item.GetNext())
            if (item.GetMetadata(0).AsString() == firstPage) item.Select(0);
        ShowPage(firstPage);
        Body.AddChild(Ui.ListAndDetails(topics, details, 690, 440));
    }

    /// <summary>Opens the Store loans page, for a message about a loan.</summary>
    public void ShowLoans() => _showLoanPage();

    private void IssueLendingPolicy() =>
        _session.Issue(new SetLendingPolicyCommand(_lending.ButtonPressed, (CreditGrade)_weakest.GetSelectedId(), (int)_minDown.Value));

    private void RefreshLoans(DealershipTycoon.Sim.Simulation sim)
    {
        var rules = sim.State.Rules;
        _lending.SetPressedNoSignal(rules.LendingEnabled);
        if (!_minDown.GetLineEdit().HasFocus())
        {
            _weakest.Select(_weakest.GetItemIndex((int)rules.WeakestCredit));
            _minDown.SetValueNoSignal(rules.MinDownPercent);
        }

        _whoQualifies.Text = WhoQualifies(StoreLoans.ShareWhoQualify(rules.WeakestCredit, rules.MinDownPercent));

        var all = sim.Loans;
        var key = (all.Count, sim.Today, all.Sum(l => l.Owed), all.Sum(l => l.Status == LoanStatus.Open ? l.PaymentsMissed : 0));
        if (ReferenceEquals(sim, _lastSim) && _shownLoans == key) return;
        _shownLoans = key;

        var open = all.Where(l => l.Status == LoanStatus.Open).ToList();
        int behind = open.Count(l => l.PaymentsMissed > 0);
        long lost = sim.Ledger.Disposals.Where(d => d.Kind == DisposalKind.WriteOff).Sum(d => d.Invested - d.Price);
        _loanSummary.Text = $"{open.Count} open loan{(open.Count == 1 ? "" : "s")}, {Ui.Money(open.Sum(l => l.Owed))} still owed to you"
            + (behind > 0 ? $", {behind} behind" : "") + ".\n"
            + $"Due in the next {DealershipTycoon.Sim.Economy.CashOutlook.Days} days if everyone pays: {Ui.Money(sim.LoanPaymentsDueWithin(DealershipTycoon.Sim.Economy.CashOutlook.Days))}."
            + (lost > 0 ? $"  Written off so far: {Ui.Money(lost)}." : "");

        var anchor = Ui.CaptureListPosition(_loans);
        _loans.Clear();
        var root = _loans.CreateItem();
        // Open loans first, the late ones at the top, then finished ones, newest first.
        foreach (var loan in all.OrderBy(l => l.Status != LoanStatus.Open).ThenByDescending(l => l.PaymentsMissed).ThenByDescending(l => l.Id))
        {
            var item = _loans.CreateItem(root);
            bool isOpen = loan.Status == LoanStatus.Open;
            item.SetText(0, loan.BuyerName);
            item.SetText(1, Ui.ShortCarName(loan.CarDescription));
            item.SetTooltipText(1, loan.CarDescription);
            item.SetText(2, loan.Credit.ToString());
            item.SetText(3, $"{loan.PaymentsMade} of {loan.PaymentsDue}");
            item.SetText(4, Ui.Money(loan.Owed));
            int days = loan.NextDueDay - sim.Today;
            item.SetText(5, !isOpen ? "—" : days <= 1 ? "Tomorrow" : $"{days} days");
            item.SetMetadata(5, isOpen ? days : int.MaxValue);
            item.SetTooltipText(5, isOpen ? $"{Ui.Money(loan.NextPayment)} due" : "");
            item.SetText(6, loan.Status switch
            {
                LoanStatus.PaidOff => "Paid off",
                LoanStatus.Repossessed => "Repossessed",
                LoanStatus.Lost => "Car not found",
                _ => loan.PaymentsMissed > 0 ? $"Missed {loan.PaymentsMissed}" : "Paying",
            });
            if (isOpen && loan.PaymentsMissed > 0) item.SetCustomColor(6, UiTheme.Negative);
            else if (!isOpen) for (int column = 0; column < _loans.Columns; column++) item.SetCustomColor(column, UiTheme.Muted);
        }

        _loans.Visible = all.Count > 0;
        _noLoans.Visible = all.Count == 0;
        Ui.RestoreListPosition(_loans, anchor);
    }

    private static string WhoQualifies(double share) => share switch
    {
        >= 0.995 => "Every loan shopper can meet these terms.",
        >= 0.95 => "Nearly every loan shopper can meet these terms. The rest are turned away at the door.",
        >= 0.05 => $"About {Math.Round(share * 10, MidpointRounding.AwayFromZero)} in 10 loan shoppers can meet these terms. The rest are turned away at the door.",
        _ => "Hardly any loan shopper can meet these terms.",
    };

    private void IssueSalesPolicy() =>
        _session.Issue(new SetSalesPolicyCommand((BuyersGuide)_defaultGuide.GetSelectedId(), (long)_goodwill.Value));

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var ledger = sim.Ledger;
        var rules = sim.State.Rules;
        _tradeIns.SetPressedNoSignal(rules.AcceptTradeIns);
        _sandbox.SetPressedNoSignal(rules.Sandbox);
        if (!_goodwill.GetLineEdit().HasFocus())
        {
            _defaultGuide.Select(_defaultGuide.GetItemIndex((int)rules.DefaultBuyersGuide));
            _goodwill.SetValueNoSignal(rules.AsIsGoodwillLimit);
        }

        RefreshLoans(sim);

        string health = rules.Bankrupt
            ? "  ·  BANKRUPT: no more customers"
            : ledger.DaysNegativeCash > 0 ? $"  ·  {ledger.DaysNegativeCash} days in the red" : string.Empty;
        int complaints = DealershipTycoon.Sim.Systems.Comebacks.ComplaintsThisYear(sim);
        string legal = DealershipTycoon.Sim.Systems.Comebacks.Suspended(sim)
            ? $"  ·  LICENCE SUSPENDED, no customers for {sim.State.LicenceSuspendedUntilDay - sim.Today} more days"
            : complaints > 0 ? $"  ·  {complaints} of {DealershipTycoon.Sim.Systems.Comebacks.ComplaintsForSuspension} complaints this year" : string.Empty;
        _summary.Text = $"Cash {Ui.Money(ledger.Cash)}. Car loan {Ui.Money(ledger.FloorplanBalance)}. Available to borrow: {Ui.Money(ledger.FloorplanAvailable)}. "
                        + $"Reputation {sim.State.Reputation:P0}{health}{legal}{(rules.EverSandbox ? "  ·  sandbox game" : string.Empty)}";
        _summary.Modulate = rules.Bankrupt || ledger.Cash < 0 ? UiTheme.Negative : Colors.White;

        var outlook = sim.GetCashOutlook();
        _cashOutlook.Visible = !rules.Sandbox;
        _cashOutlook.Text = $"Next {CashOutlook.Days} days at today's costs · {Ui.Money(outlook.Bills)} in bills\n"
            + $"Wages {Ui.Money(outlook.Wages)} · Upkeep {Ui.Money(outlook.Upkeep)} · Interest {Ui.Money(outlook.Interest)} · Early car-loan payments {Ui.Money(outlook.LoanPaydowns)}\n"
            + $"Cash after those bills, with no new sales or purchases: {Ui.Money(outlook.CashAfterBills)}."
            + (sim.LoanPaymentsDueWithin(CashOutlook.Days) is > 0 and var due ? $"\nNot counted: {Ui.Money(due)} due from store loans, if everyone pays." : "");
        _cashOutlook.Modulate = outlook.CashAfterBills < 0 ? UiTheme.Negative : UiTheme.Muted;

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
        long running = ledger.Entries
            .Where(e => e.Category is LedgerCategory.Wages or LedgerCategory.Utilities or LedgerCategory.Theft or LedgerCategory.Other
                            or LedgerCategory.Comebacks or LedgerCategory.Repossession
                        && InMonth(e.DayIndex, thisMonthIdx))
            .Sum(e => e.Amount);
        long profit = carProfit + running;
        _headline.Text = $"{thisMonth.FullMonthName} so far: {Ui.SignedMoney(profit)} profit";
        _headline.Modulate = profit >= 0 ? UiTheme.Positive : UiTheme.Negative;
        _headlineDetail.Text = $"Cars out: {monthDisposals.Count(d => d.Kind != DisposalKind.WriteOff)} ({Ui.SignedMoney(carProfit)})  ·  running costs {Ui.Money(running)}";
        RefreshOverview(sim, thisMonthIdx, lastMonthIdx);
        var retail = monthDisposals.Where(d => d.Kind == DisposalKind.Retail).ToList();
        var wholesale = monthDisposals.Where(d => d.Kind == DisposalKind.Wholesale).ToList();
        var stolen = monthDisposals.Where(d => d.Kind == DisposalKind.Stolen).ToList();
        var auctioned = monthDisposals.Where(d => d.Kind == DisposalKind.Auction).ToList();
        var returned = monthDisposals.Where(d => d.Kind == DisposalKind.Returned).ToList();
        var written = monthDisposals.Where(d => d.Kind == DisposalKind.WriteOff).ToList();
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
            + $"In stock now: {sim.Cars.Count}";

        _recent.Text = string.Join("\n", ledger.Entries.TakeLast(9).Reverse()
            .Select(e =>
            {
                var d = calendar.DateOf(e.DayIndex);
                return $"{d.ShortMonthName} {d.DayOfMonth}  {Ui.SignedMoney(e.Amount),9}  {e.Memo}";
            }));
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
        long Profit(int m) => Out(m).Sum(d => d.Profit)
            + Spent(m, LedgerCategory.Wages, LedgerCategory.Utilities, LedgerCategory.Theft, LedgerCategory.Other, LedgerCategory.Comebacks,
                LedgerCategory.Repossession);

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
        Row("Profit", m => Ui.SignedMoney(Profit(m)));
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

        Row("Wages and running costs", m => Ui.Money(-Spent(m, LedgerCategory.Wages, LedgerCategory.Utilities, LedgerCategory.Other)));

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
        Body.AddChild(Ui.Button("Quicksave (F5)", () => session.RequestAction(GameAction.QuickSave)));
        Body.AddChild(Ui.Button("Quickload (F9)", () => session.RequestAction(GameAction.QuickLoad)));
        Body.AddChild(Ui.Button("Settings", () => session.ShowWindow("settings")));
        Body.AddChild(Ui.Button("Main menu", () => session.RequestAction(GameAction.MainMenu)));
        Body.AddChild(Ui.Button("Quit to desktop", () => session.RequestAction(GameAction.Quit)));
        Body.AddChild(new HSeparator());
        Body.AddChild(Ui.Button("Controls (F1)", () => session.RequestWindow("controls"), "Every key and mouse control"));
        var edgePan = new CheckBox { Text = "Pan when the mouse touches the window edge", FocusMode = FocusModeEnum.None, ButtonPressed = GameSettings.EdgePan };
        edgePan.Toggled += on => GameSettings.EdgePan = on;
        Body.AddChild(edgePan);
    }

    protected override void Refresh()
    {
    }
}
