using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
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
    private Label _headline = null!;
    private Label _headlineDetail = null!;
    private GridContainer _flows = null!;
    private Label _cars = null!;
    private Label _recent = null!;
    private CheckBox _tradeIns = null!;
    private CheckBox _sandbox = null!;
    private int _shownEntries = -1;

    private int _shownMonth = -1, _shownDisposals = -1, _shownCars = -1;
    private DealershipTycoon.Sim.Simulation? _lastSim;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Money", new Vector2(960, 0));
        _headline = Ui.Label("", UiTheme.Positive, 23);
        _headlineDetail = Ui.Text("", 920, UiTheme.Muted, 14);
        _summary = Ui.Text("", 920, null, 14);
        Body.AddChild(Ui.Column(6, _headline, _headlineDetail, _summary));
        var topics = Ui.List(["Look at"], [205], new Vector2(220, 400));
        var root = topics.CreateItem();
        var details = Ui.Column(8);
        var pages = new Dictionary<string, Control>();
        void Page(string title, params Control[] controls)
        {
            var page = Ui.Column(8, controls); pages[title] = page; details.AddChild(page);
            var item = topics.CreateItem(root); item.SetText(0, title); item.SetMetadata(0, title);
        }
        Page("Overview", Ui.Label("Are you making money?", UiTheme.Accent, 20),
            Ui.Text("Profit counts money made or lost on cars that have left your store, minus running costs. Cars still on the lot and buildings are things you own.", 650, null, 14),
            Ui.Callout(Ui.Text("Cash is what you can spend now. Profit and cash differ: buying stock, construction and paying back car loans change cash too. Choose Cash in and out to see where it went.", 620, null, 14), UiTheme.Accent));
        _flows = new GridContainer { Columns = 3 }; _flows.AddThemeConstantOverride("h_separation", 24);
        Page("Cash in and out", Ui.Label("Cash in and out", UiTheme.Accent, 20), _flows);
        _cars = Ui.Text("", 650, null, 14);
        Page("Cars sold", Ui.Label("Cars this month", UiTheme.Accent, 20), _cars);
        _recent = Ui.Text("", 650, null, 14);
        Page("Recent payments", Ui.Label("Recent payments", UiTheme.Accent, 20), _recent);
        _tradeIns = new CheckBox { Text = "Salespeople take trade-ins", FocusMode = FocusModeEnum.None };
        _tradeIns.Toggled += on => _session.Issue(new SetTradeInPolicyCommand(on));
        _sandbox = new CheckBox { Text = "Sandbox: unlimited cash, no bankruptcy", FocusMode = FocusModeEnum.None };
        _sandbox.Toggled += on => _session.Issue(new SetSandboxCommand(on));
        Page("Store policies", Ui.Label("Store policies", UiTheme.Accent, 20), _tradeIns,
            Ui.Text("When enabled, salespeople can accept customers' cars as part of a sale.", 650, UiTheme.Muted, 13), _sandbox,
            Ui.Text("Using sandbox marks this career as a sandbox game, even if you switch it off later.", 650, UiTheme.Muted, 13));
        void ShowPage(string title) { foreach (var page in pages) page.Value.Visible = page.Key == title; }
        topics.ItemSelected += () => { if (topics.GetSelected() is { } item) ShowPage(item.GetMetadata(0).AsString()); };
        string firstPage = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--money-page="))?.Split('=', 2)[1] ?? "Overview";
        if (!pages.ContainsKey(firstPage)) firstPage = "Overview";
        for (var item = root.GetFirstChild(); item is not null; item = item.GetNext())
            if (item.GetMetadata(0).AsString() == firstPage) item.Select(0);
        ShowPage(firstPage);
        Body.AddChild(Ui.ListAndDetails(topics, details, 690, 440));
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var ledger = sim.Ledger;
        var rules = sim.State.Rules;
        _tradeIns.SetPressedNoSignal(rules.AcceptTradeIns);
        _sandbox.SetPressedNoSignal(rules.Sandbox);

        string health = rules.Bankrupt
            ? "  ·  BANKRUPT"
            : ledger.DaysNegativeCash > 0 ? $"  ·  {ledger.DaysNegativeCash} days in the red" : string.Empty;
        _summary.Text = $"Cash {Ui.Money(ledger.Cash)}. Car loan {Ui.Money(ledger.FloorplanBalance)}. Available to borrow: {Ui.Money(ledger.FloorplanAvailable)}. "
                        + $"Reputation {sim.State.Reputation:P0}{health}{(rules.EverSandbox ? "  ·  sandbox game" : string.Empty)}";
        _summary.Modulate = rules.Bankrupt || ledger.Cash < 0 ? UiTheme.Negative : Colors.White;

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
                        && InMonth(e.DayIndex, thisMonthIdx))
            .Sum(e => e.Amount);
        long profit = carProfit + running;
        _headline.Text = $"{thisMonth.FullMonthName} so far: {Ui.SignedMoney(profit)} profit";
        _headline.Modulate = profit >= 0 ? UiTheme.Positive : UiTheme.Negative;
        _headlineDetail.Text = $"{monthDisposals.Count} car{(monthDisposals.Count == 1 ? string.Empty : "s")} gone ({Ui.SignedMoney(carProfit)} after what they cost you)"
                               + $"  ·  wages, rent and running costs {Ui.Money(running)}";
        var retail = monthDisposals.Where(d => d.Kind == DisposalKind.Retail).ToList();
        var wholesale = monthDisposals.Where(d => d.Kind == DisposalKind.Wholesale).ToList();
        var stolen = monthDisposals.Where(d => d.Kind == DisposalKind.Stolen).ToList();
        var auctioned = monthDisposals.Where(d => d.Kind == DisposalKind.Auction).ToList();
        var returned = monthDisposals.Where(d => d.Kind == DisposalKind.Returned).ToList();
        _cars.Text =
            $"Sold to customers: {retail.Count}\n"
            + (retail.Count > 0
                ? $"  profit {Ui.SignedMoney(retail.Sum(d => d.Profit))}, about {Ui.Money(retail.Sum(d => d.Profit) / retail.Count)} a car\n"
                  + $"  on the lot {retail.Average(d => d.DaysInStock):0} days on average\n"
                : string.Empty)
            + $"Sold to dealers: {wholesale.Count}{(wholesale.Count > 0 ? $" ({Ui.SignedMoney(wholesale.Sum(d => d.Profit))})" : string.Empty)}\n"
            + $"Sold at auction: {auctioned.Count}{(auctioned.Count > 0 ? $" ({Ui.SignedMoney(auctioned.Sum(d => d.Profit))})" : string.Empty)}\n"
            + $"Returned to the auction: {returned.Count}{(returned.Count > 0 ? $" ({Ui.SignedMoney(returned.Sum(d => d.Profit))})" : string.Empty)}\n"
            + $"Stolen: {stolen.Count}{(stolen.Count > 0 ? $" ({Ui.Money(-stolen.Sum(d => d.Invested))})" : string.Empty)}\n"
            + $"In stock now: {sim.Cars.Count}";

        _recent.Text = string.Join("\n", ledger.Entries.TakeLast(9).Reverse()
            .Select(e =>
            {
                var d = calendar.DateOf(e.DayIndex);
                return $"{d.ShortMonthName} {d.DayOfMonth}  {Ui.SignedMoney(e.Amount),9}  {e.Memo}";
            }));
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
        _ => "Other",
    };
}

/// <summary>The game menu: save, load, start over, quit.</summary>
public partial class GameMenuWindow : HudWindow
{
    public void Bind(GameSession session)
    {
        BuildFrame("Game", new Vector2(320, 0));
        Body.AddChild(Ui.Button("Quicksave (F5)", () => session.RequestAction(GameAction.QuickSave)));
        Body.AddChild(Ui.Button("Quickload (F9)", () => session.RequestAction(GameAction.QuickLoad)));
        Body.AddChild(Ui.Button("New game", () => session.RequestAction(GameAction.NewGame), "Start the scenario over"));
        Body.AddChild(Ui.Button("New game with a demo store", () => session.RequestAction(GameAction.NewDemoGame), "A ready-made dealership with stock and staff"));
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
