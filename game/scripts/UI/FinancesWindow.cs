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

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Money", new Vector2(820, 540));

        // The headline answers "am I making money?" before any table.
        _headline = Ui.Label(string.Empty, UiTheme.Positive, 24);
        Body.AddChild(_headline);
        _headlineDetail = Ui.Explain(Ui.Label(string.Empty, UiTheme.Muted, 14),
            "Profit counts cars you got rid of (sold, sold to a dealer or at auction, returned or stolen) minus what each "
            + "one cost you, then takes off wages, rent and other running costs. Buildings and cars still on the lot aren't "
            + "counted: they're things you own, not money lost.");
        Body.AddChild(_headlineDetail);
        _summary = Ui.Label(string.Empty, UiTheme.Muted, 14);
        Body.AddChild(_summary);
        Body.AddChild(new HSeparator());

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 40);
        Body.AddChild(columns);

        _flows = new GridContainer { Columns = 3 };
        _flows.AddThemeConstantOverride("h_separation", 24);
        columns.AddChild(Ui.Column(4, Ui.Explain(Ui.Label("Cash in and out", UiTheme.Accent), "Every dollar that came in or went out, by kind. Buying a car with the car loan doesn't cost cash until it sells and you pay the bank back."), _flows));

        _cars = Ui.Label();
        _recent = Ui.Label(string.Empty, UiTheme.Muted);
        columns.AddChild(Ui.Column(4, Ui.Label("Cars this month", UiTheme.Accent), _cars, Ui.Spacer(), Ui.Label("Recent", UiTheme.Accent), _recent));

        Body.AddChild(new HSeparator());
        _tradeIns = new CheckBox { Text = "Salespeople take trade-ins", FocusMode = FocusModeEnum.None };
        _tradeIns.Toggled += on => _session.Issue(new SetTradeInPolicyCommand(on));
        _sandbox = new CheckBox { Text = "Sandbox: unlimited cash, no bankruptcy", FocusMode = FocusModeEnum.None };
        _sandbox.Toggled += on => _session.Issue(new SetSandboxCommand(on));
        Body.AddChild(Ui.Row(30, _tradeIns, _sandbox));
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
        _summary.Text = $"Cash {Ui.Money(ledger.Cash)}  ·  Car loan {Ui.Money(ledger.FloorplanBalance)} (can borrow up to {Ui.Money(ledger.FloorplanLimit)})  ·  "
                        + $"Reputation {sim.State.Reputation:P0}{health}{(rules.EverSandbox ? "  ·  sandbox game" : string.Empty)}";
        _summary.Modulate = rules.Bankrupt || ledger.Cash < 0 ? UiTheme.Negative : Colors.White;

        if (ledger.Entries.Count == _shownEntries)
        {
            return;
        }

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
                return $"{d.ShortMonthName} {d.DayOfMonth}  {Ui.SignedMoney(e.Amount),9}  {Truncate(e.Memo, 34)}";
            }));
    }

    private static Label MoneyLabel(long amount) =>
        Ui.Label(Ui.SignedMoney(amount), amount < 0 ? UiTheme.Negative : amount > 0 ? UiTheme.Positive : UiTheme.Muted);

    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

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
