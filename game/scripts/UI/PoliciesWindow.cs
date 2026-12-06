using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Every rule that applies to the whole store, in one place: how cars are sold, who gets a store loan, what counts as
/// good enough to put on sale, and the default repairs. Single cars are still changed in Cars.
/// </summary>
public partial class PoliciesWindow : HudWindow
{
    /// <summary>The conditions the owner can set as the bar for new arrivals, worst first.</summary>
    private static readonly (int Min, string Label)[] Standards =
        [(0, "Any condition"), (30, "Rough or better"), (50, "Fair or better"), (70, "Good or better"), (85, "Excellent only")];

    private static readonly ReconPreset[] PresetCycleOrder =
        [ReconPreset.StandardRetail, ReconPreset.QualityBulletproof, ReconPreset.QuickFlip, ReconPreset.ShadyBandAid];

    private static readonly double[] CutoffCycleOrder = [0.25, 0.35, 0.50, 0.70];

    private GameSession _session = null!;
    private CheckBox _tradeIns = null!;
    private CheckBox _sandbox = null!;
    private OptionButton _defaultGuide = null!;
    private SpinBox _goodwill = null!;
    private CheckBox _lending = null!;
    private OptionButton _weakest = null!;
    private SpinBox _minDown = null!;
    private Label _whoQualifies = null!;
    private Label _loanTerms = null!;
    private Label _towText = null!;
    private Button _buyTruck = null!;
    private OptionButton _standard = null!;
    private OptionButton _problems = null!;
    private VBoxContainer _repairsBox = null!;
    private string _repairsSignature = "__init__";

    public void Bind(GameSession session, Action openLoans)
    {
        _session = session;
        BuildFrame("Store policies", new Vector2(640, 0));
        Body.AddChild(Ui.Text("Rules for the whole store. To change one car, open it in Cars.", 600, UiTheme.Muted, 14));

        // Selling.
        var selling = Ui.Section("Selling", true, out var sellingBody);
        _tradeIns = new CheckBox { Text = "Salespeople take trade-ins", FocusMode = FocusModeEnum.None };
        _tradeIns.Toggled += on => _session.Issue(new SetTradeInPolicyCommand(on));
        _defaultGuide = new OptionButton { FocusMode = FocusModeEnum.None };
        _defaultGuide.AddItem("As Is", (int)BuyersGuide.AsIs);
        _defaultGuide.AddItem("30-day warranty", (int)BuyersGuide.Warranty30);
        _defaultGuide.ItemSelected += _ => IssueSalesPolicy();
        _goodwill = Ui.MoneyBox(0, 5_000, 50, Comebacks.DefaultGoodwillLimit);
        _goodwill.ValueChanged += _ => IssueSalesPolicy();
        sellingBody.AddChild(_tradeIns);
        sellingBody.AddChild(Ui.Text("Customers who bring a car in to trade get an offer. Salespeople keep accepted trade-ins for resale. "
            + "The deal window shows how keeping the car or selling it to a dealer affects cash today. With this off, nobody can trade a car in.", 600, UiTheme.Muted, 13));
        sellingBody.AddChild(Ui.Row(8, Ui.Term("Buyers Guide"), Ui.Label("for cars you buy from now on:"), _defaultGuide));
        sellingBody.AddChild(Ui.Text("Change single cars in Cars. A warranty sells for a bit more; you pay for what breaks in the first month.", 600, UiTheme.Muted, 13));
        sellingBody.AddChild(Ui.Row(8, Ui.Label("Help As Is buyers who come back with repairs up to"), _goodwill));
        sellingBody.AddChild(Ui.Text("Above this you refuse and your reputation suffers. Problems you knew about never come back: buyers saw them and paid less.", 600, UiTheme.Muted, 13));
        Body.AddChild(selling);

        // Store loans.
        var loans = Ui.Section("Store loans (Buy Here Pay Here)", true, out var loansBody);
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
        _whoQualifies = Ui.Text("", 600, null, 14);
        _loanTerms = Ui.Text("", 600, UiTheme.Muted, 13);
        loansBody.AddChild(Ui.Text("Sell to buyers the banks turn down and collect the money yourself. While you offer loans, extra shoppers come who need one.", 600, null, 14));
        loansBody.AddChild(_lending);
        loansBody.AddChild(Ui.Row(8, Ui.Label("Weakest credit you'll lend to:"), _weakest));
        loansBody.AddChild(Ui.Row(8, Ui.Label("Smallest down payment:"), _minDown));
        loansBody.AddChild(_whoQualifies);
        loansBody.AddChild(_loanTerms);
        _towText = Ui.Text("", 600, null, 14);
        _buyTruck = UiTheme.Primary(Ui.Button($"Buy a tow truck ({Ui.Money(StoreLoans.TowTruckPrice)})", () => _session.Issue(new BuyTowTruckCommand()),
            "A one-off purchase. Repossessions then cost little and happen the same day"));
        loansBody.AddChild(new HSeparator());
        loansBody.AddChild(Ui.Label("Repossessions", UiTheme.Accent, 16));
        loansBody.AddChild(_towText);
        loansBody.AddChild(_buyTruck);
        loansBody.AddChild(Ui.Text("A car taken back is worn, and now and then it comes back wrecked or stripped: about 1 in 12 from Fair credit, "
            + "1 in 7 from Shaky and 1 in 4 from Bad. Inspect it in the shop to find out what is wrong.", 600, UiTheme.Muted, 13));
        loansBody.AddChild(Ui.Button("Open Money, Store loans", () => { _session.ShowWindow("finances"); openLoans(); },
            "See every loan, who is paying and who is behind"));
        Body.AddChild(loans);

        // New arrivals.
        var arrivals = Ui.Section("New arrivals", true, out var arrivalsBody, "Choose which cars go straight on sale when they arrive");
        _standard = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var (min, label) in Standards) _standard.AddItem(min == 0 ? label : $"{label} ({min}+)");
        _standard.ItemSelected += _ => SetStandard();
        _problems = new OptionButton { FocusMode = FocusModeEnum.None };
        _problems.AddItem("Sell cars with known problems");
        _problems.AddItem("Hold cars with known problems");
        _problems.ItemSelected += _ => SetStandard();
        arrivalsBody.AddChild(Ui.Row(8, Ui.Label("Put on sale if"), _standard, _problems));
        arrivalsBody.AddChild(Ui.Text("Cars below this are held off sale when they arrive. They go on sale by themselves once repairs "
            + "bring them up to it, or put them on sale yourself. Factory-new cars always go on sale.", 600, UiTheme.Muted, 13));
        Body.AddChild(arrivals);

        // Default repairs.
        Body.AddChild(Ui.Section("Default repairs and spending limits", true, out _repairsBox));

        // Sandbox.
        var other = Ui.Section("Game mode", false, out var otherBody);
        _sandbox = new CheckBox { Text = "Sandbox: unlimited cash, no bankruptcy", FocusMode = FocusModeEnum.None };
        _sandbox.Toggled += on => _session.Issue(new SetSandboxCommand(on));
        otherBody.AddChild(_sandbox);
        otherBody.AddChild(Ui.Text("Using sandbox marks this career as a sandbox game, even if you switch it off later.", 600, UiTheme.Muted, 13));
        Body.AddChild(other);
    }

    private void IssueSalesPolicy() =>
        _session.Issue(new SetSalesPolicyCommand((BuyersGuide)_defaultGuide.GetSelectedId(), (long)_goodwill.Value));

    private void IssueLendingPolicy() =>
        _session.Issue(new SetLendingPolicyCommand(_lending.ButtonPressed, (CreditGrade)_weakest.GetSelectedId(), (int)_minDown.Value));

    private void SetStandard() => _session.Issue(new SetArrivalStandardCommand(Standards[_standard.Selected].Min, _problems.Selected == 1));

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var rules = sim.State.Rules;
        _tradeIns.SetPressedNoSignal(rules.AcceptTradeIns);
        _sandbox.SetPressedNoSignal(rules.Sandbox);
        _lending.SetPressedNoSignal(rules.LendingEnabled);
        if (!_goodwill.GetLineEdit().HasFocus() && !_defaultGuide.GetPopup().Visible)
        {
            _defaultGuide.Select(_defaultGuide.GetItemIndex((int)rules.DefaultBuyersGuide));
            _goodwill.SetValueNoSignal(rules.AsIsGoodwillLimit);
        }

        if (!_minDown.GetLineEdit().HasFocus() && !_weakest.GetPopup().Visible)
        {
            _weakest.Select(_weakest.GetItemIndex((int)rules.WeakestCredit));
            _minDown.SetValueNoSignal(rules.MinDownPercent);
        }

        _whoQualifies.Text = WhoQualifies(StoreLoans.ShareWhoQualify(rules.WeakestCredit, rules.MinDownPercent));
        _loanTerms.Text = LoanTermsText();
        _towText.Text = rules.OwnsTowTruck
            ? $"You own a tow truck. A repossession costs about {Ui.Money(StoreLoans.OwnTruckFee)} in fuel and the car is back the same day."
            : $"A tow company charges {Ui.Money(StoreLoans.RepossessionFee)} for each repossession and brings the car back {StoreLoans.HiredTowDays} days later. "
                + $"Your own truck would cost {Ui.Money(StoreLoans.TowTruckPrice)}, once, and pay for itself after about {Math.Ceiling(StoreLoans.TowTruckPrice / (double)(StoreLoans.RepossessionFee - StoreLoans.OwnTruckFee)):0} repossessions.";
        _buyTruck.Visible = !rules.OwnsTowTruck;
        _buyTruck.Disabled = sim.Ledger.Cash < StoreLoans.TowTruckPrice && !rules.Sandbox;
        int shown = Array.FindLastIndex(Standards, s => s.Min <= rules.MinSaleCondition);
        if (!_standard.GetPopup().Visible) _standard.Select(Math.Max(0, shown));
        if (!_problems.GetPopup().Visible) _problems.Select(rules.HoldKnownProblems ? 1 : 0);
        RefreshRepairs();
    }

    /// <summary>The loan rules in one paragraph; the Store loans page in Money shows the same words.</summary>
    internal static string LoanTermsText() =>
        $"The price is your asking price plus {StoreLoans.PriceMarkup:P0}, plus {StoreLoans.FinanceCharge:P0} on the money borrowed, "
        + $"in {StoreLoans.Payments} payments {StoreLoans.DaysBetweenPayments} days apart. The bank is paid for the car the day it leaves. "
        + "Weaker credit stops paying more often; more money down keeps people paying. With nothing down the buyer has nothing to lose by walking away. "
        + $"Miss {StoreLoans.MissesBeforeRepossession} payments and the car is repossessed, if it can be found: a tow company charges {Ui.Money(StoreLoans.RepossessionFee)}, your own truck about {Ui.Money(StoreLoans.OwnTruckFee)}.";

    internal static string WhoQualifies(double share) => share switch
    {
        >= 0.995 => "Every loan shopper can meet these terms.",
        >= 0.95 => "Nearly every loan shopper can meet these terms. The rest are turned away at the door.",
        >= 0.05 => $"About {Math.Round(share * 10, MidpointRounding.AwayFromZero)} in 10 loan shoppers can meet these terms. The rest are turned away at the door.",
        _ => "Hardly any loan shopper can meet these terms.",
    };

    private void RefreshRepairs()
    {
        var policies = _session.Sim.State.ReconPolicies;
        string sig = string.Join(';', policies.Rules.Select(r => $"{r.Band}:{r.Preset}:{r.EnableAutoCutoff}:{r.AutoCutoffMaxPctOfRetail:0.00}"));
        if (sig == _repairsSignature) return;
        _repairsSignature = sig;
        foreach (var child in _repairsBox.GetChildren()) { _repairsBox.RemoveChild(child); child.QueueFree(); }

        _repairsBox.AddChild(Ui.Text("These defaults apply when new repair plans are made. Choose a repair approach and when a mechanic should ask for your approval.", 600, UiTheme.Muted, 13));
        foreach (var rule in policies.Rules)
        {
            var band = rule.Band;
            var preset = new OptionButton { FocusMode = FocusModeEnum.None };
            foreach (var value in PresetCycleOrder)
            {
                preset.AddItem(FormatPreset(value), (int)value);
                if (value == rule.Preset) preset.Select(preset.ItemCount - 1);
            }
            preset.ItemSelected += index => _session.Issue(new SetReconPolicyCommand(band, (ReconPreset)preset.GetItemId((int)index), rule.EnableAutoCutoff, rule.AutoCutoffMaxPctOfRetail));
            var ask = new CheckBox { Text = "Ask before big bills", FocusMode = FocusModeEnum.None, ButtonPressed = rule.EnableAutoCutoff };
            ask.Toggled += enabled => _session.Issue(new SetReconPolicyCommand(band, rule.Preset, enabled, rule.AutoCutoffMaxPctOfRetail));
            var limit = new OptionButton { FocusMode = FocusModeEnum.None, Disabled = !rule.EnableAutoCutoff };
            var percentages = CutoffCycleOrder.Append(rule.AutoCutoffMaxPctOfRetail).Distinct().Order().ToArray();
            foreach (double value in percentages) { limit.AddItem($"Above {value:P0} of car price"); if (value == rule.AutoCutoffMaxPctOfRetail) limit.Select(limit.ItemCount - 1); }
            limit.ItemSelected += index => _session.Issue(new SetReconPolicyCommand(band, rule.Preset, rule.EnableAutoCutoff, percentages[(int)index]));
            string name = band switch { ReconPolicyBand.Budget => "Budget cars (under $4,000)", ReconPolicyBand.Retail => "Mid-priced cars ($4,000 to $10,000)", _ => "Premium cars (over $10,000)" };
            _repairsBox.AddChild(Ui.Column(4, Ui.Label(name, null, 13), preset, ask, limit, new HSeparator()));
        }
    }

    private static string FormatPreset(ReconPreset preset) => preset switch
    {
        ReconPreset.QuickFlip => "Quick and cheap",
        ReconPreset.StandardRetail => "Standard",
        ReconPreset.QualityBulletproof => "Top quality",
        ReconPreset.ShadyBandAid => "Cheapest patch-up",
        _ => preset.ToString(),
    };
}
