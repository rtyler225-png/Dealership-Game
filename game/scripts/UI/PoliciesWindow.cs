using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Deals;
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

    private static readonly int[] MileLimits = [0, 100_000, 150_000, 200_000];

    private static readonly double[] CutoffCycleOrder = [0.25, 0.35, 0.50, 0.70];

    private GameSession _session = null!;
    private CheckBox _privateBuying = null!;
    private CheckBox _tradeIns = null!;
    private VBoxContainer _tradeBox = null!;
    private SpinBox _offer = null!;
    private OptionButton _minCondition = null!;
    private OptionButton _maxMiles = null!;
    private CheckBox _refuseUpsideDown = null!;
    private OptionButton _defaultGuide = null!;
    private SpinBox _defaultMarkup = null!;
    private SpinBox _staffDiscount = null!;
    private CheckBox _autoMarkdown = null!;
    private SpinBox _startAge = null!, _interval = null!, _cutPercent = null!, _minimumGross = null!;
    private Label _markdownPreview = null!;
    private SpinBox _dealerAge = null!, _dealerGross = null!, _dealerLimit = null!, _keepDisplay = null!;
    private Label _dealerPreview = null!, _dealerActive = null!;
    private Button _toggleDealerSales = null!;
    private SpinBox _goodwill = null!;
    private CheckBox _lending = null!;
    private OptionButton _weakest = null!;
    private SpinBox _minDown = null!;
    private SpinBox _storeApr = null!;
    private Label _whoQualifies = null!;
    private Label _loanTerms = null!;
    private OptionButton _loanExampleCar = null!;
    private GridContainer _loanComparison = null!;
    private Dictionary<string, Label> _loanFacts = null!;
    private Label _loanExampleNote = null!;
    private (int Id, string Name)[] _loanExamples = [];
    private Label _towText = null!;
    private Button _buyRoughTruck = null!;
    private Button _buyTruck = null!;
    private Button _inspectTruck = null!;
    private OptionButton _standard = null!;
    private OptionButton _problems = null!;
    private CheckBox _useBuyingRule = null!, _requireInspection = null!, _avoidProblems = null!;
    private SpinBox _auctionAge = null!, _auctionMiles = null!;
    private OptionButton _auctionGrade = null!;
    private Label _auctionPreview = null!;
    private VBoxContainer _repairsBox = null!;
    private string _repairsSignature = "__init__";
    private readonly Dictionary<ReconPolicyBand, (CheckBox Review, SpinBox Minimum)> _repairLimits = [];
    private Label _marketingSummary = null!;
    private VBoxContainer _activeCampaignsBox = null!;
    private OptionButton _flyerDistrict = null!;
    private Button _btnBillboard = null!, _btnRadio = null!, _btnBlowout = null!, _btnFlyers = null!;
    private string _marketingSignature = "__init__";
    private bool _applying;
    private readonly Dictionary<string, Action> _openTab = new(StringComparer.Ordinal);
    private string _activeTab = "Selling";

    public void Bind(GameSession session, Action openLoans)
    {
        _session = session;
        BuildFrame("Store policies", new Vector2(660, 0));
        Body.AddChild(Ui.Text("Rules for the whole store. To change one car, open it in Cars.", 620, UiTheme.Muted, 14));

        var group = new ButtonGroup();
        var tabs = Ui.Row(2);
        var pages = new List<VBoxContainer>();
        VBoxContainer Page(string name, string tooltip)
        {
            var page = Ui.Column(8);
            page.Visible = pages.Count == 0;
            var tab = UiTheme.Tab(new Button { Text = name, TooltipText = tooltip, ButtonGroup = group });
            if (pages.Count == 0) tab.SetPressedNoSignal(true);
            int index = pages.Count;
            void Open()
            {
                CommitInputs();
                _activeTab = name;
                tab.ButtonPressed = true;
                for (int i = 0; i < pages.Count; i++) pages[i].Visible = i == index;
            }
            tab.Pressed += Open;
            _openTab[name] = Open;
            tabs.AddChild(tab);
            pages.Add(page);
            Body.AddChild(page);
            return page;
        }

        Body.AddChild(tabs);
        Body.MoveChild(tabs, 1);

        // Selling: what buyers are promised.
        var selling = Page("Selling", "The promises you make buyers");
        _defaultGuide = new OptionButton { FocusMode = FocusModeEnum.None };
        _defaultGuide.AddItem("As Is", (int)BuyersGuide.AsIs);
        _defaultGuide.AddItem("30-day warranty", (int)BuyersGuide.Warranty30);
        _defaultGuide.ItemSelected += _ => IssueSalesPolicy();
        _goodwill = Ui.MoneyBox(0, 1_000_000, Comebacks.DefaultGoodwillLimit);
        _goodwill.ValueChanged += _ => IssueSalesPolicy(applyPending: false);
        _goodwill.GetLineEdit().TextChanged += text =>
        {
            if (_applying || !_goodwill.GetLineEdit().HasFocus()) return;
            if (!long.TryParse(text.Trim(), out long amount) || amount < 0) return;
            _session.Issue(new SetSalesPolicyCommand((BuyersGuide)_defaultGuide.GetSelectedId(), amount));
            _session.Sim.ProcessCommands();
        };
        selling.AddChild(Ui.Label("Buyers Guide", UiTheme.Accent, 16));
        selling.AddChild(Ui.Row(8, Ui.Label("Cars you buy from now on are sold:"), _defaultGuide));
        selling.AddChild(Ui.Text("Change single cars in Cars. A warranty sells for a bit more; you pay for what breaks in the first month.", 620, UiTheme.Muted, 13));
        selling.AddChild(new HSeparator());
        _defaultMarkup = new NumberBox
        {
            MinValue = -99, MaxValue = 10_000, Step = 1, AllowGreater = true,
            Value = 8, Suffix = "%", CustomMinimumSize = new Vector2(96, 0), SelectAllOnFocus = true,
            TooltipText = "Default asking price above the retail guide on newly acquired auction cars, trade-ins and repossessions.",
        };
        _defaultMarkup.ValueChanged += pct =>
        {
            if (_applying) return;
            _session.Issue(new SetDefaultMarkupCommand(pct / 100.0));
            _session.Sim.ProcessCommands();
        };
        _defaultMarkup.GetLineEdit().TextChanged += text =>
        {
            if (_applying || !_defaultMarkup.GetLineEdit().HasFocus()) return;
            if (!double.TryParse(text.Trim(), out double pct) || !double.IsFinite(pct) || pct < -99 || pct > 10_000) return;
            _session.Issue(new SetDefaultMarkupCommand(pct / 100.0));
            _session.Sim.ProcessCommands();
        };
        var applyAllBtn = Ui.Button("Apply to current stock", () =>
        {
            ApplyIfFocused(_defaultMarkup);
            CarActions.PriceEveryCar(_session, _defaultMarkup.Value / 100.0);
        }, "Reprice all current lot stock to the retail guide plus this markup");
        selling.AddChild(Ui.Label("Default pricing", UiTheme.Accent, 16));
        selling.AddChild(Ui.Row(8, Ui.Label("Price new arrivals at guide +"), _defaultMarkup, applyAllBtn));
        selling.AddChild(Ui.Text("Applies automatically to new auction buys, trade-ins and repossessed cars as they arrive.", 620, UiTheme.Muted, 13));
        _staffDiscount = new NumberBox
        {
            Name = "StaffDiscount", MinValue = 0, MaxValue = 50, Suffix = "%", SelectAllOnFocus = true,
            CustomMinimumSize = new Vector2(96, 0), TooltipText = "Set to zero for firm asking prices. Your own offers and in-house financing are separate.",
        };
        void SetDiscount(int? percent)
        {
            if (_applying) return;
            _session.Issue(new SetStaffDiscountCommand(percent));
            _session.Sim.ProcessCommands();
            Refresh();
        }
        _staffDiscount.ValueChanged += pct => SetDiscount((int)pct);
        selling.AddChild(Ui.WrappingRow(8, Ui.Label("Maximum staff discount"), _staffDiscount,
            Ui.Button("Reset staff discount", () => { CommitInputs(); SetDiscount(null); })));
        selling.AddChild(Ui.Text("Staff keep at least $100 gross or the higher markdown minimum once it applies. If you post a lower price, staff can sell at that price without further discounts. See Staff minimum in Cars.", 620, UiTheme.Muted, 13));
        _autoMarkdown = new CheckBox { Text = "Automatically lower prices on aging used cars" };
        selling.AddChild(Ui.WrappingRow(6, _autoMarkdown, Ui.Button("View automation history", () =>
            session.FollowLink("policies", "catalog", () => session.ShowWikiPage("db:WorldLog:Inventory%20automation")))));
        selling.AddChild(Ui.Section("Markdown schedule and profit protection", false, out var schedule));
        SpinBox Field(int max, string suffix) => new NumberBox
        {
            MinValue = 1, MaxValue = max, Suffix = suffix, SelectAllOnFocus = true,
            CustomMinimumSize = new Vector2(110, 0),
        };
        _startAge = Field(3650, "days");
        _interval = Field(365, "days");
        _cutPercent = Field(100, "%");
        _minimumGross = Ui.MoneyBox(0, 1_000_000, 500, allowGreater: false);
        schedule.AddChild(Ui.WrappingRow(6, Ui.Label("First cut after"), _startAge, Ui.Label("then every"), _interval));
        schedule.AddChild(Ui.WrappingRow(6, Ui.Label("Cut sticker by"), _cutPercent, Ui.Label("Minimum gross"), _minimumGross));
        _markdownPreview = Ui.Text("", 580, UiTheme.Accent, 14);
        schedule.AddChild(_markdownPreview);
        schedule.AddChild(Ui.Button("Review price cuts", () => session.FollowLink("policies", "inventory", session.ShowMarkdownReview)));
        schedule.AddChild(Ui.Text("At midnight, only used cars on display and for sale qualify. Active deals skip that review. Missed cuts never stack. Gross is the price less purchase cost, auction fees, repairs and interest. From the first review age, staff respect this minimum unless the posted price is already lower.", 580, UiTheme.Muted, 13));
        _autoMarkdown.Toggled += _ => IssueMarkdownPolicy();
        foreach (var box in new[] { _startAge, _interval, _cutPercent, _minimumGross })
            box.ValueChanged += _ => IssueMarkdownPolicy();
        _dealerActive = Ui.Text("", 580, UiTheme.Accent, 14);
        selling.AddChild(_dealerActive);
        selling.AddChild(Ui.Section("Automatic dealer sales", false, out var dealer));
        _dealerAge = Field(3650, "days");
        _dealerLimit = Field(100, "");
        _keepDisplay = Field(10_000, "cars");
        _keepDisplay.MinValue = 0;
        _keepDisplay.Name = "KeepUsedDisplay";
        _keepDisplay.TooltipText = "Zero disables the minimum. Counts used cars on sale without an active shopper, including protected cars. Manual sales are separate.";
        _dealerGross = Ui.MoneyBox(-1_000_000, 1_000_000, 0, allowGreater: false);
        _dealerGross.CustomMinimumSize = new Vector2(155, 0);
        _dealerPreview = Ui.Text("", 580, UiTheme.Accent, 14);
        _toggleDealerSales = Ui.Button("Enable automatic dealer sales", () =>
        {
            CommitInputs();
            var rule = _session.Sim.State.Rules.AutoWholesale;
            SaveDealerRule(rule with { Enabled = !rule.Enabled });
        });
        dealer.AddChild(Ui.WrappingRow(6, Ui.Label("Minimum age"), _dealerAge, Ui.Label("Daily limit"), _dealerLimit));
        dealer.AddChild(Ui.Row(6, Ui.Label("Minimum gross per car"), _dealerGross));
        dealer.AddChild(Ui.Row(6, Ui.Label("Keep on display for shoppers"), _keepDisplay, Ui.Label("0 = no minimum", UiTheme.Muted, 13)));
        dealer.AddChild(Ui.Text("At midnight, sell the oldest eligible used cars on display first. A negative minimum allows a loss. Offers must cover the remaining loan. Cars with shoppers, repairs or dealer sale protection stay. Stop automatic sales to change these limits.", 580, UiTheme.Muted, 13));
        dealer.AddChild(_dealerPreview);
        dealer.AddChild(Ui.WrappingRow(6, Ui.Button("Review cars", () => session.FollowLink("policies", "inventory", session.ShowDealerReview)), _toggleDealerSales));
        foreach (var field in new[] { _dealerAge, _dealerLimit, _dealerGross, _keepDisplay })
            field.ValueChanged += _ =>
            {
                if (!_applying && !_session.Sim.State.Rules.AutoWholesale.Enabled)
                    SaveDealerRule(new WholesalePolicy(false, (int)_dealerAge.Value, (long)_dealerGross.Value, (int)_dealerLimit.Value, (int)_keepDisplay.Value));
            };
        selling.AddChild(new HSeparator());
        selling.AddChild(Ui.Label("Comebacks", UiTheme.Accent, 16));
        selling.AddChild(Ui.Row(8, Ui.Label("Help As Is buyers who come back with repairs up to"), _goodwill));
        selling.AddChild(Ui.Text("Above this you refuse and your reputation suffers. Problems you knew about never come back: buyers saw them and paid less.", 620, UiTheme.Muted, 13));

        // Trade-ins.
        var trades = Page("Trade-ins", "What you offer for a customer's old car, and which cars you refuse");
        _tradeIns = new CheckBox { Text = "Take trade-ins", FocusMode = FocusModeEnum.None };
        _tradeIns.Toggled += on => _session.Issue(new SetTradeInPolicyCommand(on));
        trades.AddChild(_tradeIns);
        trades.AddChild(Ui.Text("About a third of buyers bring a car to trade. With this off, nobody can trade a car in.", 620, UiTheme.Muted, 13));
        _tradeBox = Ui.Column(8);
        trades.AddChild(_tradeBox);
        _offer = new NumberBox { MinValue = Simulation.MinTradeInOfferPercent, MaxValue = Simulation.MaxTradeInOfferPercent, AllowGreater = true, Suffix = "%", CustomMinimumSize = new Vector2(100, 0), SelectAllOnFocus = true };
        _minCondition = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var (min, label) in Standards) _minCondition.AddItem(min == 0 ? "Anything" : $"{label} ({min}+)", min);
        _maxMiles = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (int miles in MileLimits) _maxMiles.AddItem(miles == 0 ? "Any mileage" : $"Up to {Ui.Miles(miles)}", miles);
        _refuseUpsideDown = new CheckBox { Text = "Turn down cars that still owe more than they are worth", FocusMode = FocusModeEnum.None };
        _offer.ValueChanged += _ => IssueTradeTerms(applyPending: false);
        _offer.GetLineEdit().TextChanged += text =>
        {
            if (_applying || !_offer.GetLineEdit().HasFocus()) return;
            if (!double.TryParse(text.Trim(), out double pct)) return;
            int offer = (int)Math.Round(pct);
            if (offer < Simulation.MinTradeInOfferPercent || offer > Simulation.MaxTradeInOfferPercent) return;
            _session.Issue(new SetTradeInTermsCommand(offer,
                _minCondition.GetSelectedId(), _maxMiles.GetSelectedId(), _refuseUpsideDown.ButtonPressed));
            _session.Sim.ProcessCommands();
        };
        _minCondition.ItemSelected += _ => IssueTradeTerms();
        _maxMiles.ItemSelected += _ => IssueTradeTerms();
        _refuseUpsideDown.Toggled += _ => IssueTradeTerms();
        _tradeBox.AddChild(Ui.Label("What you offer", UiTheme.Accent, 16));
        _tradeBox.AddChild(Ui.Row(8, Ui.Label("Offer"), _offer, Ui.Label("of the car's trade-in guide value")));
        _tradeBox.AddChild(Ui.Text("Customers think their car is worth about 10% more than the guide. A low offer widens the gap; a deal can still lose a buyer who thinks you're stingy. You can change the offer on any single deal.", 620, UiTheme.Muted, 13));
        _tradeBox.AddChild(new HSeparator());
        _tradeBox.AddChild(Ui.Text("Accepted trades follow your Buying arrival standard (condition floor and known-problem rule). Cars below it are held off sale.", 620, UiTheme.Muted, 13));
        _tradeBox.AddChild(Ui.Row(8, Ui.Button("Review arrival standard", () => ShowTab("Buying"))));
        _tradeBox.AddChild(new HSeparator());
        _tradeBox.AddChild(Ui.Label("Cars you turn down", UiTheme.Accent, 16));
        _tradeBox.AddChild(Ui.Row(8, Ui.Label("Take cars in"), _minCondition, Ui.Label("condition or better")));
        _tradeBox.AddChild(Ui.Row(8, Ui.Label("Mileage:"), _maxMiles));
        _tradeBox.AddChild(_refuseUpsideDown);
        _tradeBox.AddChild(Ui.Text("A turned-down trade is declined at the door, and some buyers walk over it.", 620, UiTheme.Muted, 13));

        // Store loans.
        var loansBody = Page("Store loans", "Buy Here Pay Here: lend to buyers the banks turn down");
        _lending = new CheckBox { Text = "Offer store loans", FocusMode = FocusModeEnum.None };
        _lending.Toggled += _ => IssueLendingPolicy();
        _weakest = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var grade in Enum.GetValues<CreditGrade>()) _weakest.AddItem(grade.ToString(), (int)grade);
        _weakest.ItemSelected += _ => IssueLendingPolicy();
        _minDown = new NumberBox
        {
            MinValue = StoreLoans.MinDownPercent, MaxValue = StoreLoans.MaxDownPercent,
            Value = StoreLoans.DefaultDownPercent, Suffix = "%", CustomMinimumSize = new Vector2(100, 0), SelectAllOnFocus = true,
        };
        _minDown.ValueChanged += _ => IssueLendingPolicy(applyPending: false);
        _minDown.GetLineEdit().TextChanged += text =>
        {
            if (_applying || !_minDown.GetLineEdit().HasFocus()) return;
            if (!double.TryParse(text.Trim(), out double pct)) return;
            int down = (int)Math.Round(pct);
            if (down < StoreLoans.MinDownPercent || down > StoreLoans.MaxDownPercent) return;
            _session.Issue(new SetLendingPolicyCommand(_lending.ButtonPressed, (CreditGrade)_weakest.GetSelectedId(), down));
            _session.Sim.ProcessCommands();
            Refresh();
        };
        _storeApr = new NumberBox
        {
            MinValue = 0, MaxValue = StoreLoans.MaxApr * 100, Step = 0.1, AllowGreater = true,
            Suffix = "%", CustomMinimumSize = new Vector2(115, 0), SelectAllOnFocus = true,
            TooltipText = "Annual percentage rate for new in-house loans (uncapped). Extreme rates drive most buyers away, though a few desperate shoppers will still sign.",
        };
        _storeApr.ValueChanged += percent =>
        {
            if (_applying) return;
            _session.Issue(new SetStoreLoanAprCommand(percent / 100));
            _session.Sim.ProcessCommands();
            Refresh();
        };
        _storeApr.GetLineEdit().TextChanged += text =>
        {
            if (_applying || !_storeApr.GetLineEdit().HasFocus()) return;
            if (!double.TryParse(text.Trim(), out double percent) || !double.IsFinite(percent) || percent < 0) return;
            double apr = Math.Min(StoreLoans.MaxApr, percent / 100.0);
            _session.Issue(new SetStoreLoanAprCommand(apr));
            _session.Sim.ProcessCommands();
            Refresh();
        };
        _whoQualifies = Ui.Text("", 620, null, 14);
        _loanTerms = Ui.Text("", 620, UiTheme.Muted, 13);
        loansBody.AddChild(Ui.Text("Sell to buyers the banks turn down and collect the money yourself. While you offer loans, extra shoppers come who need one.", 620, null, 14));
        loansBody.AddChild(_lending);
        loansBody.AddChild(Ui.Row(8, Ui.Label("Weakest credit you'll lend to:"), _weakest));
        loansBody.AddChild(Ui.Row(8, Ui.Label("Smallest down payment:"), _minDown));
        loansBody.AddChild(Ui.Row(8, Ui.Label("In-house APR"), _storeApr));
        loansBody.AddChild(_whoQualifies);
        loansBody.AddChild(_loanTerms);
        var examples = Ui.Section("Compare cash and a store loan", true, out var exampleBody,
            "Compare the cash you get today with the payments you may collect on one car");
        _loanExampleCar = new OptionButton { FocusMode = FocusModeEnum.None };
        _loanExampleCar.ItemSelected += _ => RefreshLoanExample(_session.Sim);
        _loanComparison = Ui.Facts(out _loanFacts, "Car loan payoff", "Cash sale at asking price", "Store loan cash today", "Store loan payments later", "Store loan total if paid");
        _loanExampleNote = Ui.Text("", 620, UiTheme.Muted, 13);
        exampleBody.AddChild(_loanExampleCar);
        exampleBody.AddChild(_loanComparison);
        exampleBody.AddChild(_loanExampleNote);
        loansBody.AddChild(examples);
        _towText = Ui.Text("", 620, null, 14);
        _buyRoughTruck = Ui.Button($"Buy rough tow truck ({Ui.Money(StoreLoans.RoughTowTruckPrice)})", () => _session.Issue(new BuyTowTruckCommand(false)),
            "An older high-mile truck. Works now, though worn parts may need shop repairs later");
        _buyTruck = UiTheme.Primary(Ui.Button($"Buy good tow truck ({Ui.Money(StoreLoans.GoodTowTruckPrice)})", () => _session.Issue(new BuyTowTruckCommand(true)),
            "A well-kept used truck. Repossessions cost about $50 and finish the same day"));
        _inspectTruck = Ui.Button("Inspect tow truck in Cars", () =>
        {
            if (_session.Sim.FindTowTruck() is { } truck) CarActions.OpenInCars(_session, truck.Id, "policies");
        });
        loansBody.AddChild(new HSeparator());
        loansBody.AddChild(Ui.Label("Repossessions", UiTheme.Accent, 16));
        loansBody.AddChild(_towText);
        loansBody.AddChild(Ui.Row(8, _buyRoughTruck, _buyTruck, _inspectTruck));
        loansBody.AddChild(Ui.Text("A car taken back is worn, and now and then it comes back wrecked or stripped: about 1 in 12 from Fair credit, "
            + "1 in 7 from Shaky and 1 in 4 from Bad. Inspect it in the shop to find out what is wrong.", 620, UiTheme.Muted, 13));
        loansBody.AddChild(Ui.Button("Open Money, Store loans", () => _session.FollowLink("policies", "finances", () =>
            {
                _session.ShowWindow("finances");
                openLoans();
            }),
            "See every loan, who is paying and who is behind"));

        // New arrivals.
        var arrivalsBody = Page("Buying", "Auction buying criteria and which arrivals go straight on sale");
        _privateBuying = new CheckBox { Text = "Let salespeople buy from walk-in sellers", FocusMode = FocusModeEnum.None };
        _privateBuying.Toggled += enabled => _session.Issue(new SetPrivateBuyingCommand(enabled));
        arrivalsBody.AddChild(_privateBuying);
        arrivalsBody.AddChild(Ui.Text("Free salespeople appraise cars and offer up to dealer value. They require a parking space, your arrival standard and enough cash for seven days of bills. Open a seller's offer to take over.", 620, UiTheme.Muted, 13));
        _standard = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var (min, label) in Standards) _standard.AddItem(min == 0 ? label : $"{label} ({min}+)");
        _standard.ItemSelected += _ => SetStandard();
        _problems = new OptionButton { FocusMode = FocusModeEnum.None };
        _problems.AddItem("Sell cars with known problems");
        _problems.AddItem("Hold cars with known problems");
        _problems.ItemSelected += _ => SetStandard();
        arrivalsBody.AddChild(Ui.Label("New arrivals", UiTheme.Accent, 16));
        arrivalsBody.AddChild(Ui.Row(8, Ui.Label("Put on sale if"), _standard, _problems));
        arrivalsBody.AddChild(Ui.Text("Cars below this are held off sale when they arrive (including trade-ins). They go on sale by themselves once repairs "
            + "bring them up to it, or put them on sale yourself. Factory-new cars always go on sale.", 620, UiTheme.Muted, 13));
        arrivalsBody.AddChild(new HSeparator());
        arrivalsBody.AddChild(Ui.Label("Auction buying criteria", UiTheme.Accent, 16));
        _useBuyingRule = new CheckBox { Text = "Apply criteria to batch bids" };
        _auctionAge = Field(150, "years");
        _auctionAge.MinValue = 0;
        _auctionMiles = Field(9_999_999, "mi");
        _auctionMiles.MinValue = 0;
        _auctionMiles.CustomMinimumSize = new Vector2(140, 0);
        _auctionGrade = new OptionButton();
        _auctionGrade.AddItem("Any grade", 0);
        for (int half = 2; half <= 10; half++)
            _auctionGrade.AddItem((half / 2.0).ToString("0.0", Ui.Culture) + " or higher", half);
        _requireInspection = new CheckBox { Text = "Require inspection" };
        _avoidProblems = new CheckBox { Text = "Exclude known problems and symptoms" };
        _auctionPreview = Ui.Text("", 600, UiTheme.Accent, 14);
        arrivalsBody.AddChild(_useBuyingRule);
        arrivalsBody.AddChild(Ui.WrappingRow(8, Ui.Label("Max age"), _auctionAge, Ui.Label("Max displayed mileage"), _auctionMiles));
        arrivalsBody.AddChild(Ui.WrappingRow(8, Ui.Label("Auction grade"), _auctionGrade, _requireInspection));
        arrivalsBody.AddChild(_avoidProblems);
        arrivalsBody.AddChild(Ui.Text("Zero removes an age or mileage limit. Five-digit odometers can roll over. Live bids and individual max bids remain manual. Inspections cost extra.", 600, UiTheme.Muted, 13));
        arrivalsBody.AddChild(_auctionPreview);
        arrivalsBody.AddChild(Ui.Button("Open Auction", () => session.FollowLink("policies", "auction", () => session.ShowWindow("auction"))));
        foreach (var toggle in new[] { _useBuyingRule, _requireInspection, _avoidProblems })
            toggle.Toggled += _ => IssueBuyingRule();
        _auctionGrade.ItemSelected += _ => IssueBuyingRule();
        _auctionAge.ValueChanged += _ => IssueBuyingRule();
        _auctionMiles.ValueChanged += _ => IssueBuyingRule();

        // Default repairs.
        var repairs = Page("Repairs", "The repair approach and spending limits new repair plans start from");
        _repairsBox = repairs;

        // Marketing & Advertising.
        var marketing = Page("Marketing", "Advertise across the metro corridor and target city districts");
        _marketingSummary = Ui.Text("", 620, UiTheme.TextPrimary, 14);
        marketing.AddChild(Ui.Label("Local Advertising & Campaigns", UiTheme.Accent, 16));
        marketing.AddChild(_marketingSummary);
        marketing.AddChild(Ui.Label("Active campaigns", UiTheme.Accent, 14));
        _activeCampaignsBox = Ui.Column(4);
        marketing.AddChild(_activeCampaignsBox);
        marketing.AddChild(new HSeparator());
        marketing.AddChild(Ui.Label("Launch a campaign", UiTheme.Accent, 14));
        _btnBillboard = Ui.Button("Highway Billboard ($85/day · +15% traffic)", () => _session.Issue(new StartCampaignCommand(MarketingCampaignKind.HighwayBillboard)));
        _btnRadio = Ui.Button("Radio & Newspaper ($160/day · +24% traffic)", () => _session.Issue(new StartCampaignCommand(MarketingCampaignKind.RadioNewspaper)));
        _btnBlowout = UiTheme.Primary(Ui.Button("Weekend Blowout ($240/day · 3d · +38%)", () => _session.Issue(new StartCampaignCommand(MarketingCampaignKind.WeekendBlowout))));
        _flyerDistrict = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(180, 0) };
        _btnFlyers = Ui.Button("Send District Flyers ($95/day · 7d)", () =>
        {
            if (_flyerDistrict.Selected >= 0 && _flyerDistrict.Selected < _session.Sim.City.Districts.Count)
            {
                string distId = _session.Sim.City.Districts[_flyerDistrict.Selected].Id;
                _session.Issue(new StartCampaignCommand(MarketingCampaignKind.DistrictFlyers, distId));
            }
        }, "Boost shopper turnout and goodwill specifically in the chosen district for 7 days.");
        marketing.AddChild(_btnBillboard);
        marketing.AddChild(_btnRadio);
        marketing.AddChild(_btnBlowout);
        marketing.AddChild(Ui.Row(8, Ui.Label("District:"), _flyerDistrict, _btnFlyers));
        marketing.AddChild(Ui.Button("Open City & Demographics charts", () => _session.FollowLink("policies", "analytics", () => _session.ShowAnalyticsTab(4))));

        Closed += CommitInputs;
        VisibilityChanged += () => { if (!Visible) CommitInputs(); };
    }

    public void ShowTab(string name)
    {
        if (_openTab.TryGetValue(name, out var open)) open();
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        string tab = _activeTab;
        return () => ShowTab(tab);
    }

    private void ApplyIfFocused(SpinBox box)
    {
        if (!box.GetLineEdit().HasFocus()) return;
        _applying = true;
        box.Apply();
        _applying = false;
    }

    private void CommitInputs()
    {
        foreach (var (_, minimum) in _repairLimits.Values)
        {
            if (!minimum.GetLineEdit().HasFocus()) continue;
            minimum.Apply();
            minimum.GetLineEdit().ReleaseFocus();
        }
        foreach (var box in new[] { _offer, _goodwill, _defaultMarkup, _staffDiscount, _minDown, _storeApr, _startAge, _interval, _cutPercent, _minimumGross, _auctionAge, _auctionMiles, _dealerAge, _dealerGross, _dealerLimit, _keepDisplay })
        {
            if (!box.GetLineEdit().HasFocus()) continue;
            box.Apply();
            box.GetLineEdit().ReleaseFocus();
        }
    }

    private void SaveDealerRule(WholesalePolicy rule)
    {
        _session.Issue(new SetWholesalePolicyCommand(rule));
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void IssueBuyingRule()
    {
        if (_applying) return;
        _session.Issue(new SetAuctionBuyingRuleCommand(new AuctionBuyingRule(_useBuyingRule.ButtonPressed,
            (int)_auctionAge.Value, (int)_auctionMiles.Value, _auctionGrade.GetSelectedId() / 2.0,
            _requireInspection.ButtonPressed, _avoidProblems.ButtonPressed)));
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void IssueMarkdownPolicy()
    {
        if (_applying) return;
        _session.Issue(new SetMarkdownPolicyCommand(new MarkdownPolicy(_autoMarkdown.ButtonPressed,
            (int)_startAge.Value, (int)_interval.Value, (int)_cutPercent.Value, (long)_minimumGross.Value)));
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void IssueTradeTerms(bool applyPending = true)
    {
        if (_applying) return;
        if (applyPending) ApplyIfFocused(_offer);
        _session.Issue(new SetTradeInTermsCommand((int)_offer.Value,
            _minCondition.GetSelectedId(), _maxMiles.GetSelectedId(), _refuseUpsideDown.ButtonPressed));
    }

    private void IssueSalesPolicy(bool applyPending = true)
    {
        if (_applying) return;
        if (applyPending) ApplyIfFocused(_goodwill);
        _session.Issue(new SetSalesPolicyCommand((BuyersGuide)_defaultGuide.GetSelectedId(), (long)_goodwill.Value));
    }

    private void IssueLendingPolicy(bool applyPending = true)
    {
        if (_applying) return;
        if (applyPending) ApplyIfFocused(_minDown);
        _session.Issue(new SetLendingPolicyCommand(_lending.ButtonPressed, (CreditGrade)_weakest.GetSelectedId(), (int)_minDown.Value));
    }

    private void SetStandard() => _session.Issue(new SetArrivalStandardCommand(Standards[_standard.Selected].Min, _problems.Selected == 1));

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var rules = sim.State.Rules;
        _privateBuying.SetPressedNoSignal(rules.AutoBuyPrivateCars);
        _tradeIns.SetPressedNoSignal(rules.AcceptTradeIns);
        _tradeBox.Visible = rules.AcceptTradeIns;
        if (!_offer.GetLineEdit().HasFocus() && !_minCondition.GetPopup().Visible && !_maxMiles.GetPopup().Visible)
        {
            _offer.SetValueNoSignal(rules.TradeInOfferPercent);
            _minCondition.Select(Math.Max(0, Array.FindLastIndex(Standards, st => st.Min <= rules.TradeInMinCondition)));
            _maxMiles.Select(Math.Max(0, Array.FindLastIndex(MileLimits, m => rules.TradeInMaxMiles == 0 ? m == 0 : m != 0 && m <= rules.TradeInMaxMiles)));
            _refuseUpsideDown.SetPressedNoSignal(rules.RefuseUpsideDownTradeIns);
        }

        _lending.SetPressedNoSignal(rules.LendingEnabled);
        if (!_staffDiscount.GetLineEdit().HasFocus()) _staffDiscount.SetValueNoSignal((double)(sim.StaffDiscountRate * 100));
        var dealerRule = rules.AutoWholesale;
        _dealerActive.Visible = dealerRule.Enabled;
        _dealerActive.Text = $"Automatic dealer sales on · {dealerRule.StartDays}+ days · up to {dealerRule.DailyLimit} per day · minimum gross {Ui.SignedMoney(dealerRule.MinimumGross)}"
            + (dealerRule.KeepOnDisplay > 0 ? $" · keep {dealerRule.KeepOnDisplay} on display" : "");
        _toggleDealerSales.Text = dealerRule.Enabled ? "Stop automatic dealer sales" : "Enable automatic dealer sales";
        _dealerAge.Editable = _dealerLimit.Editable = _dealerGross.Editable = _keepDisplay.Editable = !dealerRule.Enabled;
        if (!_keepDisplay.GetLineEdit().HasFocus()) _keepDisplay.SetValueNoSignal(dealerRule.KeepOnDisplay);
        if (!_dealerAge.GetLineEdit().HasFocus()) _dealerAge.SetValueNoSignal(dealerRule.StartDays);
        if (!_dealerLimit.GetLineEdit().HasFocus()) _dealerLimit.SetValueNoSignal(dealerRule.DailyLimit);
        if (!_dealerGross.GetLineEdit().HasFocus()) _dealerGross.SetValueNoSignal(dealerRule.MinimumGross);
        if (_dealerPreview.IsVisibleInTree())
        {
            var sales = sim.PreviewDealerSales();
            int display = sim.AvailableUsedDisplay();
            _dealerPreview.Text = (dealerRule.Enabled ? "Next midnight" : "If enabled") +
                $" at current offers · {sales.Count} {(sales.Count == 1 ? "car" : "cars")} · gross {Ui.SignedMoney(sales.Sum(s => s.Profit))} · cash after payoff {Ui.SignedMoney(sales.Sum(s => s.CashAfterPayoff))}."
                + $" Used cars available to shoppers now {display} → after sales {display - sales.Count}. Offers and availability can change.";
        }
        var markdown = rules.Markdowns;
        _autoMarkdown.SetPressedNoSignal(markdown.Enabled);
        if (!_startAge.GetLineEdit().HasFocus()) _startAge.SetValueNoSignal(markdown.StartDays);
        if (!_interval.GetLineEdit().HasFocus()) _interval.SetValueNoSignal(markdown.IntervalDays);
        if (!_cutPercent.GetLineEdit().HasFocus()) _cutPercent.SetValueNoSignal(markdown.CutPercent);
        if (!_minimumGross.GetLineEdit().HasFocus()) _minimumGross.SetValueNoSignal(markdown.MinimumGross);
        if (_markdownPreview.IsVisibleInTree())
        {
            int day = sim.Clock.Tick % DealershipTycoon.Sim.Core.SimTime.TicksPerDay == 0 ? sim.Today : sim.Today + 1;
            var preview = sim.PreviewMarkdowns(day);
            _markdownPreview.Text = (markdown.Enabled ? "Next midnight" : "If enabled") +
                $" with projected interest and current availability, {preview.Count} used {(preview.Count == 1 ? "car" : "cars")} would drop by {Ui.Money(preview.Reduction)} in total.";
        }
        if (!_goodwill.GetLineEdit().HasFocus() && !_defaultGuide.GetPopup().Visible)
        {
            _defaultGuide.Select(_defaultGuide.GetItemIndex((int)rules.DefaultBuyersGuide));
            _goodwill.SetValueNoSignal(rules.AsIsGoodwillLimit);
        }
        if (!_defaultMarkup.GetLineEdit().HasFocus())
        {
            _defaultMarkup.SetValueNoSignal(Math.Round(sim.EffectiveDefaultMarkup * 100.0, 1));
        }

        if (!_minDown.GetLineEdit().HasFocus() && !_weakest.GetPopup().Visible)
        {
            _weakest.Select(_weakest.GetItemIndex((int)rules.WeakestCredit));
            _minDown.SetValueNoSignal(rules.MinDownPercent);
        }

        _whoQualifies.Text = WhoQualifies(StoreLoans.ShareWhoQualify(rules.WeakestCredit, rules.MinDownPercent));
        double apr = StoreLoans.CurrentApr(sim);
        if (!_storeApr.GetLineEdit().HasFocus()) _storeApr.SetValueNoSignal(apr * 100);
        _loanTerms.Text = LoanTermsText(apr);
        RefreshLoanExample(sim);
        var truck = sim.FindTowTruck();
        bool hasTruck = truck is not null || rules.OwnsTowTruck;
        string whyDown = string.Empty;
        bool truckReady = hasTruck && sim.CanDispatchTowTruck(out whyDown);
        _towText.Text = hasTruck
            ? (truck is null
                ? $"You own a tow truck. A repossession costs about {Ui.Money(StoreLoans.OwnTruckFee)} in fuel and returns the car the same day."
                : $"Owned tow truck: {sim.Describe(truck)} ({truck.Condition}/100 shape). "
                  + (truckReady
                      ? $"Ready for same-day repossessions (~{Ui.Money(StoreLoans.OwnTruckFee)} fuel/trip)."
                      : $"Currently unavailable ({whyDown}) — repossessions fall back to the {Ui.Money(StoreLoans.RepossessionFee)} tow company until fixed."))
            : $"A tow company charges {Ui.Money(StoreLoans.RepossessionFee)} for each repossession and brings the car back {StoreLoans.HiredTowDays} days later. "
                + $"Buy a real used truck as a lot vehicle: rough ({Ui.Money(StoreLoans.RoughTowTruckPrice)}) or good ({Ui.Money(StoreLoans.GoodTowTruckPrice)}).";
        _buyRoughTruck.Visible = !hasTruck;
        _buyRoughTruck.Disabled = sim.Ledger.Cash < StoreLoans.RoughTowTruckPrice && !rules.Sandbox;
        _buyTruck.Visible = !hasTruck;
        _buyTruck.Disabled = sim.Ledger.Cash < StoreLoans.GoodTowTruckPrice && !rules.Sandbox;
        _inspectTruck.Visible = truck is not null;
        int shown = Array.FindLastIndex(Standards, s => s.Min <= rules.MinSaleCondition);
        if (!_standard.GetPopup().Visible) _standard.Select(Math.Max(0, shown));
        if (!_problems.GetPopup().Visible) _problems.Select(rules.HoldKnownProblems ? 1 : 0);
        var buying = rules.AuctionBuying;
        _useBuyingRule.SetPressedNoSignal(buying.Enabled);
        _requireInspection.SetPressedNoSignal(buying.RequireInspection);
        _avoidProblems.SetPressedNoSignal(buying.AvoidProblems);
        if (!_auctionAge.GetLineEdit().HasFocus()) _auctionAge.SetValueNoSignal(buying.MaxAge);
        if (!_auctionMiles.GetLineEdit().HasFocus()) _auctionMiles.SetValueNoSignal(buying.MaxMiles);
        if (!_auctionGrade.GetPopup().Visible) _auctionGrade.Select(_auctionGrade.GetItemIndex((int)(2 * buying.MinGrade)));
        if (_auctionPreview.IsVisibleInTree())
        {
            var previewRule = buying with { Enabled = true };
            int matches = 0, pending = 0;
            foreach (var lot in sim.State.Auction.Lots)
            {
                if (lot.Status != LotStatus.Open || sim.FindAnyCar(lot.CarId) is not { } car
                    || previewRule.Block(lot, car, sim.Clock.CurrentDate.Year, beforeInspection: true) is not null) continue;
                if (buying.RequireInspection && !lot.Inspected) pending++;
                else matches++;
            }
            _auctionPreview.Text = (buying.Enabled ? "Current auction" : "If enabled") +
                $" · {matches} match now · {pending} need inspection. Bid limits apply separately.";
        }
        RefreshRepairs();
        RefreshMarketing(sim);
    }

    private void RefreshLoanExample(Simulation sim)
    {
        var cars = sim.Cars.Values.Where(sim.IsForSale).OrderBy(car => car.Id)
            .Select(car => (car.Id, sim.Describe(car))).ToArray();
        if (!_loanExampleCar.GetPopup().Visible && !_loanExamples.SequenceEqual(cars))
        {
            int previous = _loanExampleCar.GetSelectedId();
            _loanExamples = cars;
            _loanExampleCar.Clear();
            foreach (var (id, name) in _loanExamples) _loanExampleCar.AddItem(name, id);
            int index = _loanExampleCar.GetItemIndex(previous);
            if (index < 0) index = _loanExampleCar.GetItemIndex(_session.SelectedCarId);
            if (cars.Length > 0) _loanExampleCar.Select(Math.Max(0, index));
        }

        var car = sim.FindCar(_loanExampleCar.GetSelectedId());
        _loanExampleCar.Visible = cars.Length > 0;
        _loanComparison.Visible = car is not null && sim.IsForSale(car);
        if (car is null || !_loanComparison.Visible)
        {
            _loanExampleNote.Text = "Put a car on sale to compare the cash and store-loan proceeds.";
            _loanExampleNote.Modulate = UiTheme.Muted;
            return;
        }

        var rules = sim.State.Rules;
        var terms = StoreLoans.Quote(sim, car.StickerPrice);
        long cash = terms.CashAfterPayoff(car.FloorplanOwed);
        long retailCash = car.StickerPrice - car.FloorplanOwed;
        _loanFacts["Car loan payoff"].Text = Ui.Money(car.FloorplanOwed);
        _loanFacts["Cash sale at asking price"].Text = $"{Ui.SignedMoney(retailCash)} after payoff";
        _loanFacts["Store loan cash today"].Text = $"{Ui.SignedMoney(cash)} after payoff ({Ui.Money(terms.DownPayment)} down)";
        _loanFacts["Store loan cash today"].Modulate = cash < 0 ? UiTheme.Negative : UiTheme.TextPrimary;
        _loanFacts["Store loan payments later"].Text = $"{terms.Payments} payments of about {Ui.Money(terms.Payment)} at {terms.Apr:P1} APR ({Ui.Money(terms.Financed)} total)";
        _loanFacts["Store loan total if paid"].Text = $"{Ui.SignedMoney(terms.Total - car.FloorplanOwed)} after payoff";
        long cashShortfall = rules.Sandbox ? 0 : Math.Max(0, -cash - sim.Ledger.Cash);
        _loanExampleNote.Text = $"At these terms, about {terms.StopChanceFor(rules.WeakestCredit):P0} of {rules.WeakestCredit}-credit borrowers stop paying before the loan is paid off."
            + (terms.Apr > StoreLoans.PredatoryAprThreshold
                ? $"\nPredatory rate: most shoppers walk out, while ~{StoreLoans.PredatoryAcceptChance(rules.WeakestCredit, StoreLoans.DefaultScoreFor(rules.WeakestCredit), terms.Apr):P1} of {rules.WeakestCredit}-credit buyers still bite."
                : "")
            + (cashShortfall > 0 ? $"\nYou need {Ui.Money(cashShortfall)} more cash to write this loan today." : "");
        _loanExampleNote.Modulate = cashShortfall > 0 ? UiTheme.Negative : terms.Apr > StoreLoans.PredatoryAprThreshold ? UiTheme.Accent : UiTheme.Muted;
    }

    internal static string LoanTermsText(double apr) =>
        $"The sale price is your asking price plus {StoreLoans.PriceMarkup:P0}. The buyer repays the amount borrowed at {apr:P1} APR "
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
        if (sig == _repairsSignature)
        {
            foreach (var rule in policies.Rules)
            {
                var (review, minimum) = _repairLimits[rule.Band];
                review.SetPressedNoSignal(rule.ReviewLowAdvantage);
                if (!minimum.GetLineEdit().HasFocus()) minimum.SetValueNoSignal(rule.MinimumAdvantage);
            }
            return;
        }
        _repairsSignature = sig;
        _repairLimits.Clear();
        foreach (var child in _repairsBox.GetChildren()) { _repairsBox.RemoveChild(child); child.QueueFree(); }

        _repairsBox.AddChild(Ui.Text("New inspections pause before ordering parts if either enabled rule applies. Repair advantage is the extra gross over the better of selling as-is at guide or selling to a dealer. Set $0 to review only repairs that lose ground.", 620, UiTheme.Muted, 13));
        foreach (var rule in policies.Rules)
        {
            var band = rule.Band;
            var preset = new OptionButton { FocusMode = FocusModeEnum.None };
            foreach (var value in PresetCycleOrder)
            {
                preset.AddItem(FormatPreset(value), (int)value);
                if (value == rule.Preset) preset.Select(preset.ItemCount - 1);
            }
            preset.ItemSelected += index =>
            {
                var current = _session.Sim.State.ReconPolicies.Rules.First(r => r.Band == band);
                _session.Issue(new SetReconPolicyCommand(band, (ReconPreset)preset.GetItemId((int)index), current.EnableAutoCutoff, current.AutoCutoffMaxPctOfRetail));
            };
            var ask = new CheckBox { Text = "Ask before big bills", FocusMode = FocusModeEnum.None, ButtonPressed = rule.EnableAutoCutoff };
            ask.Toggled += enabled =>
            {
                var current = _session.Sim.State.ReconPolicies.Rules.First(r => r.Band == band);
                _session.Issue(new SetReconPolicyCommand(band, current.Preset, enabled, current.AutoCutoffMaxPctOfRetail));
            };
            var limit = new OptionButton { FocusMode = FocusModeEnum.None, Disabled = !rule.EnableAutoCutoff };
            var percentages = CutoffCycleOrder.Append(rule.AutoCutoffMaxPctOfRetail).Distinct().Order().ToArray();
            foreach (double value in percentages) { limit.AddItem($"Above {value:P0} of car price"); if (value == rule.AutoCutoffMaxPctOfRetail) limit.Select(limit.ItemCount - 1); }
            limit.ItemSelected += index =>
            {
                var current = _session.Sim.State.ReconPolicies.Rules.First(r => r.Band == band);
                _session.Issue(new SetReconPolicyCommand(band, current.Preset, current.EnableAutoCutoff, percentages[(int)index]));
            };
            string name = band switch { ReconPolicyBand.Budget => "Budget cars (under $4,000)", ReconPolicyBand.Retail => "Mid-priced cars ($4,000 to $10,000)", _ => "Premium cars (over $10,000)" };
            var review = new CheckBox { Text = "Ask if repair advantage is below", FocusMode = FocusModeEnum.None, ButtonPressed = rule.ReviewLowAdvantage };
            var minimum = Ui.MoneyBox(0, ReconPolicyRule.MaxAdvantage, rule.MinimumAdvantage, allowGreater: false);
            minimum.CustomMinimumSize = new Vector2(155, 0);
            minimum.Name = $"RepairMinimum{band}";
            _repairLimits[band] = (review, minimum);
            void ChangeReview() => _session.Issue(new SetRepairReviewCommand(band, review.ButtonPressed, (long)minimum.Value));
            review.Toggled += _ => ChangeReview();
            minimum.ValueChanged += _ => ChangeReview();
            _repairsBox.AddChild(Ui.Column(4, Ui.Label(name, UiTheme.Accent, 14), preset, Ui.Row(8, ask, limit),
                Ui.Row(8, review, minimum), new HSeparator()));
        }
    }

    private void RefreshMarketing(Simulation sim)
    {
        var city = sim.City;
        if (_flyerDistrict.ItemCount != city.Districts.Count)
        {
            _flyerDistrict.Clear();
            foreach (var d in city.Districts) _flyerDistrict.AddItem($"{d.Name} ({d.DistanceKm:0.0} km)");
        }

        long dailyCost = CitySystem.DailyAdvertisingCost(sim);
        double trafficHr = CitySystem.CurrentRoadTrafficPerHour(sim);
        double adLift = city.Districts.Count > 0
            ? city.Campaigns.Where(c => c.Active).Sum(c => CitySystem.CampaignSpec(c.Kind).ArrivalBoost)
            : 0;
        double effectiveLift = Math.Min(0.65, adLift);
        _marketingSummary.Text =
            $"Live road traffic: {trafficHr:0} vehicles/hr · Current ad boost: +{effectiveLift:P0} walk-ins · Daily ad spend: {Ui.Money(dailyCost)}/day.\n"
            + "Highway billboards build steady walk-ins; radio lifts mood across the city; flyers concentrate on one district for 7 days; blowouts run hard for 3 days.";

        string selectedDist = _flyerDistrict.Selected >= 0 && _flyerDistrict.Selected < city.Districts.Count
            ? city.Districts[_flyerDistrict.Selected].Id : "";
        _btnBillboard.Disabled = city.Campaigns.Any(c => c.Active && c.Kind == MarketingCampaignKind.HighwayBillboard);
        _btnRadio.Disabled = city.Campaigns.Any(c => c.Active && c.Kind == MarketingCampaignKind.RadioNewspaper);
        _btnBlowout.Disabled = city.Campaigns.Any(c => c.Active && c.Kind == MarketingCampaignKind.WeekendBlowout);
        _btnFlyers.Disabled = string.IsNullOrEmpty(selectedDist)
            || city.Campaigns.Any(c => c.Active && c.Kind == MarketingCampaignKind.DistrictFlyers && c.TargetDistrictId == selectedDist);

        string sig = sim.Today + "|" + string.Join(';', city.Campaigns.Select(c => $"{c.Id}:{c.Kind}:{c.TargetDistrictId}:{c.EndDay}:{c.Active}"));
        if (sig == _marketingSignature) return;
        _marketingSignature = sig;

        foreach (var child in _activeCampaignsBox.GetChildren())
        {
            _activeCampaignsBox.RemoveChild(child);
            child.QueueFree();
        }

        var active = city.Campaigns.Where(c => c.Active).ToList();
        if (active.Count == 0)
        {
            _activeCampaignsBox.AddChild(Ui.Text("No campaigns running right now.", 600, UiTheme.Muted, 13));
            return;
        }

        foreach (var ad in active)
        {
            var spec = CitySystem.CampaignSpec(ad.Kind);
            string dist = string.IsNullOrEmpty(ad.TargetDistrictId) ? "" : $" ({city.FindDistrict(ad.TargetDistrictId)?.Name ?? ad.TargetDistrictId})";
            string duration = ad.EndDay < 0 ? "Ongoing subscription" : $"{Math.Max(1, ad.EndDay - sim.Today)}d remaining";
            var label = Ui.Label($"{spec.Name}{dist} — {Ui.Money(ad.DailyCost)}/day · +{spec.ArrivalBoost:P0} walk-ins · {duration}", UiTheme.TextPrimary, 13);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            int id = ad.Id;
            var cancel = Ui.Button("Cancel", () => _session.Issue(new CancelCampaignCommand(id)));
            _activeCampaignsBox.AddChild(Ui.Row(8, label, cancel));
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
