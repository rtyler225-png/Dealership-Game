using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Deals;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The deal screen: the customer's offer and mood, your numbers on the car, their trade-in, and offer/counter
/// buttons. They come up a little each round and walk after 3 or 4 rounds, or sooner if pushed too hard.
/// </summary>
public partial class DealWindow : HudWindow
{
    private GameSession _session = null!;
    private Label _offer = null!;
    private Label _reply = null!;
    private Label _round = null!;
    private ProgressBar _mood = null!;
    private StyleBoxFlat _moodFill = null!;
    private Dictionary<string, Label> _car = null!;
    private VBoxContainer _tradeBox = null!;
    private Label _tradeText = null!;
    private readonly Dictionary<TradeInPlan, Button> _tradeChoices = [];
    private Label _tradeOutcome = null!;
    private Label _tradeNumbers = null!;
    private SpinBox _allowance = null!;
    private Button _theirNumber = null!;
    private Button _atAcv = null!;
    private Button _setAllowance = null!;
    private Label _wholeDeal = null!;
    private Label _cashEffect = null!;
    private SpinBox _counter = null!;
    private Button _counterButton = null!;
    private Button _acceptButton = null!;
    private Button _offerWarrantyButton = null!;
    private Button _chipSplit = null!, _chipMinus100 = null!, _chipMinus250 = null!, _chipGuide = null!;
    private Button _dealActions = null!;
    private Button _openBuyerWiki = null!;
    private Control _guidanceCallout = null!;
    private int _dealId;
    private Label _guidance = null!, _tradeHelp = null!, _buyerInfo = null!, _moodWord = null!;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Deal", new Vector2(1030, 0));
        var mainBody = Body;
        var negotiation = Ui.Column(8);
        var side = Ui.Column(8);
        _guidance = Ui.Text("", 420, null, 14);
        _guidanceCallout = Ui.Callout(_guidance, UiTheme.Accent);
        negotiation.AddChild(_guidanceCallout);

        _reply = Ui.Label(string.Empty, Colors.White, 18);
        _buyerInfo = Ui.Text(string.Empty, 340, UiTheme.Muted, 13);
        _buyerInfo.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _openBuyerWiki = Ui.Button("View buyer", () =>
        {
            if (CurrentDeal() is { } deal && _session.Sim.FindPerson(deal.CustomerPersonId)?.Customer is { } buyer
                && _session.Sim.State.PeopleRegistry.ContainsKey(buyer.PersonProfileId))
                _session.FollowLink("deal", "catalog", () => _session.ShowWikiPage("person:" + buyer.PersonProfileId));
        }, "Open this buyer's People Wiki dossier");
        _openBuyerWiki.Visible = false;
        negotiation.AddChild(Ui.Row(8, _buyerInfo, _openBuyerWiki));
        _reply.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _reply.CustomMinimumSize = new Vector2(450, 0);
        _reply.MouseFilter = MouseFilterEnum.Pass;
        _reply.TooltipText = "Double-click to find this customer on the lot.";
        Ui.OnDoubleClick(_reply, _ =>
        {
            if (CurrentDeal() is { } deal) _session.LocatePerson(deal.CustomerPersonId);
        });
        negotiation.AddChild(_reply);

        _offer = Ui.Label(string.Empty, UiTheme.Accent, 24);
        _round = Ui.Label(string.Empty, UiTheme.Muted);
        negotiation.AddChild(Ui.Row(16, Ui.Explain(Ui.Label("Their offer", UiTheme.Muted), "What the customer will pay right now. Counter higher and they may come up a bit, but push too hard and they leave."), _offer, _round));

        _mood = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.01, ShowPercentage = false, CustomMinimumSize = new Vector2(200, 14) };
        _moodFill = UiTheme.Box(UiTheme.Positive, 0, 0);
        _moodFill.SetCornerRadiusAll(4);
        var moodBg = UiTheme.Box(UiTheme.Raised, 0, 0);
        moodBg.SetCornerRadiusAll(4);
        _mood.AddThemeStyleboxOverride("fill", _moodFill);
        _mood.AddThemeStyleboxOverride("background", moodBg);
        _moodWord = Ui.Label(string.Empty, UiTheme.Muted, 13);
        negotiation.AddChild(Ui.Row(10, Ui.Label("Customer mood", UiTheme.Muted), _mood, _moodWord));
        negotiation.AddChild(new HSeparator());

        side.AddChild(Ui.Section("Price details", false, out var priceDetails));
        priceDetails.AddChild(Ui.Facts(out _car, "Asking price", "Guide price", "Cost so far", "Profit at their offer"));
        _car["Profit at their offer"].AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _car["Profit at their offer"].CustomMinimumSize = new Vector2(270, 0);

        _tradeBox = Ui.Column(4);
        _tradeText = Ui.Label();
        _tradeText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tradeText.CustomMinimumSize = new Vector2(460, 0);
        _tradeBox.AddChild(new HSeparator());
        _tradeBox.AddChild(Ui.Label("Trade-in", UiTheme.Accent));
        _tradeBox.AddChild(_tradeText);
        var choices = new GridContainer { Columns = 2 };
        choices.AddThemeConstantOverride("h_separation", 6);
        choices.AddThemeConstantOverride("v_separation", 6);
        var group = new ButtonGroup();
        foreach (var (plan, text, tip) in new[]
        {
            (TradeInPlan.Decline, "Decline trade-in", "Turn it down. Some buyers walk over it."),
            (TradeInPlan.Keep, "Keep trade-in", "Put it on sale if it meets your arrival condition and has no known problems"),
            (TradeInPlan.KeepAndRecon, "Keep and fix up", "Take it and send it to your repair shop right away"),
            (TradeInPlan.Wholesale, "Sell to a dealer", "Take it and sell it straight on to another dealer for quick cash"),
        })
        {
            var button = new Button { Text = text, ToggleMode = true, ButtonGroup = group, FocusMode = FocusModeEnum.None, TooltipText = tip };
            button.Pressed += () => _session.Issue(new SetTradeInCommand(_dealId, plan));
            choices.AddChild(button);
            _tradeChoices[plan] = button;
        }

        _tradeBox.AddChild(choices);
        _tradeHelp = Ui.Text("", 460, UiTheme.Muted, 13);
        _tradeBox.AddChild(_tradeHelp);
        _tradeNumbers = Ui.Label();
        _tradeNumbers.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tradeNumbers.CustomMinimumSize = new Vector2(460, 0);
        _tradeBox.AddChild(_tradeNumbers);
        _allowance = Ui.MoneyBox(0, 1_000_000_000, 1000);
        _allowance.TooltipText = "What you give them for their car, taken off the price";
        _allowance.GetLineEdit().TextSubmitted += _ => SubmitAllowance();
        _setAllowance = Ui.Button("Offer this", SubmitAllowance,
            "Below their number, they'll pay less for your car, and cutting it mid-deal annoys them");
        _theirNumber = Ui.Button("Their number", () => SetAllowance(CurrentDeal()?.CustomerTradeNumber ?? 0),
            "Give them what they think their car is worth");
        _atAcv = Ui.Button("Worth to you", () => SetAllowance(CurrentDeal()?.TradeInAcv ?? 0),
            "Give them what the car is worth to you: about what another dealer would pay");
        _tradeBox.AddChild(Ui.Label("Your offer for their car", UiTheme.Muted, 13));
        _tradeBox.AddChild(Ui.Row(6, _allowance, _setAllowance));
        _tradeBox.AddChild(Ui.Row(6, _theirNumber, _atAcv));
        _tradeOutcome = Ui.Label(string.Empty, UiTheme.Muted);
        _tradeOutcome.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tradeOutcome.CustomMinimumSize = new Vector2(460, 0);
        _tradeBox.AddChild(_tradeOutcome);
        _wholeDeal = Ui.Text("", 450, null, 14);
        negotiation.AddChild(_wholeDeal);
        _cashEffect = Ui.Text("", 450, null, 13);
        negotiation.AddChild(_cashEffect);
        side.AddChild(_tradeBox);

        negotiation.AddChild(new HSeparator());
        _counter = Ui.MoneyBox(1, 1_000_000_000, 1000);
        _counter.GetLineEdit().TextSubmitted += _ => SubmitCounter();
        _counterButton = UiTheme.Primary(Ui.Button("Ask this price", SubmitCounter));
        _acceptButton = Ui.Button("Accept offer", () => _session.Issue(new AcceptOfferCommand(_dealId)));
        _offerWarrantyButton = Ui.Button("Include 30-day warranty", () =>
        {
            _session.Issue(new OfferWarrantyInDealCommand(_dealId));
            _session.Sim.ProcessCommands();
            if (CurrentDeal() is { } d && _counter.Value > d.EffectiveWalkaway)
            {
                _counter.SetValueNoSignal(Math.Max(d.CustomerOffer + 25, (long)_counter.Value));
            }
            Refresh();
        }, "Upgrade this used car from As Is to a 30-day store warranty: lifts buyer mood & willingness to pay.");
        _chipSplit = Ui.Button("Split diff", () => ApplyQuickCounter(split: true), "Counter halfway between their current offer and your asking price.");
        _chipMinus100 = Ui.Button("-$100", () => NudgeCounter(-100), "Drop your counteroffer box by $100.");
        _chipMinus250 = Ui.Button("-$250", () => NudgeCounter(-250), "Drop your counteroffer box by $250.");
        _chipGuide = Ui.Button("Guide", () => ApplyQuickCounter(guide: true), "Set your counteroffer box to the Guide retail price.");
        _dealActions = Ui.ActionsButton(OpenDealMenu);
        negotiation.AddChild(Ui.Label("Your counteroffer", UiTheme.Muted, 13));
        negotiation.AddChild(Ui.Row(8, _counter, _counterButton));
        negotiation.AddChild(Ui.Row(6, _chipSplit, _chipMinus100, _chipMinus250, _chipGuide));
        negotiation.AddChild(Ui.Row(8, _acceptButton, _offerWarrantyButton, _dealActions));
        negotiation.AddChild(Ui.Text("Each counter can move them up, but tests their patience.", 450, UiTheme.Muted, 13));
        mainBody.AddChild(Ui.ListAndDetails(negotiation, side, 515, 530));
    }

    private void ApplyQuickCounter(bool split = false, bool guide = false)
    {
        if (CurrentDeal() is not { } deal || _session.Sim.FindCar(deal.CarId) is not { } car) return;
        long target = guide
            ? _session.Sim.Guide.Retail(car)
            : DealershipTycoon.Sim.Inventory.MarketGuide.RoundTo((deal.CustomerOffer + car.StickerPrice) / 2.0, 25);
        long minUseful = deal.CustomerOffer + 25;
        _counter.SetValueNoSignal(Math.Clamp(Math.Max(target, minUseful), 1, 1_000_000_000));
    }

    private void NudgeCounter(long delta)
    {
        if (CurrentDeal() is not { } deal) return;
        _counter.Apply();
        long minUseful = deal.CustomerOffer + 25;
        long next = Math.Max(minUseful, (long)_counter.Value + delta);
        _counter.SetValueNoSignal(Math.Clamp(next, 1, 1_000_000_000));
    }

    private static string TradeCashNote(long cash, long allowance) =>
        allowance <= 0 ? string.Empty
        : cash >= 0 ? $"  (they pay {Ui.Money(cash)} cash + trade)"
        : $"  (their trade covers it: you owe them {Ui.Money(-cash)})";

    private Deal? CurrentDeal() => _session.Sim.FindDeal(_dealId);

    private void OpenDealMenu(Vector2 position)
    {
        if (CurrentDeal() is not { } deal) return;

        var options = new List<ContextOption>
        {
            new("Open car details", () => CarActions.OpenInCars(_session, deal.CarId, "deal")),
            new("View car & history in Wiki", () => _session.FollowLink("deal", "catalog", () => _session.ShowWikiPage("car:" + deal.CarId))),
            new("Show customer on lot", () => _session.LocatePerson(deal.CustomerPersonId)),
        };
        if (_session.Sim.FindPerson(deal.CustomerPersonId)?.Customer is { } buyer
            && _session.Sim.State.PeopleRegistry.ContainsKey(buyer.PersonProfileId))
            options.Add(new("View buyer in Wiki", () => _session.FollowLink("deal", "catalog", () => _session.ShowWikiPage("person:" + buyer.PersonProfileId))));
        options.Add(new("Walk away…", () => _session.Issue(new WalkAwayCommand(deal.Id)),
            Confirmation: "End negotiations with this customer?"));
        _session.ShowContextMenu(position, options);
    }

    private void SubmitCounter()
    {
        _counter.Apply();
        _session.Issue(new CounterOfferCommand(_dealId, (long)_counter.Value));
    }

    private void SubmitAllowance()
    {
        _allowance.Apply();
        SetAllowance((long)_allowance.Value);
    }

    private void SetAllowance(long allowance)
    {
        _session.Issue(new SetTradeAllowanceCommand(_dealId, allowance));
        _session.Sim.ProcessCommands();
        if (CurrentDeal() is { } deal)
        {
            _allowance.SetValueNoSignal(deal.TradeInAllowance);
        }

        Refresh();
    }

    /// <summary>Takes over a deal and shows it.</summary>
    public void Show(int dealId)
    {
        _dealId = dealId;
        _session.Issue(new TakeOverDealCommand(dealId));
        _session.Sim.ProcessCommands();
        if (_session.Sim.FindDeal(dealId) is { } deal && _session.Sim.FindCar(deal.CarId) is { } car)
        {
            _counter.Value = car.StickerPrice;
            _allowance.SetValueNoSignal(deal.TradeInAllowance);
        }

        Refresh();
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (sim.FindDeal(_dealId) is not { } deal)
        {
            _reply.Text = "This deal is finished.";
            _guidance.Text = "The negotiation is over. You can close this window.";
            _guidanceCallout.Visible = true;
            _openBuyerWiki.Visible = false;
            SetButtons(false);
            return;
        }

        var car = sim.FindCar(deal.CarId);
        TitleLabel.Text = car is null ? "Deal" : $"Deal: {sim.Describe(car)}";
        if (sim.FindPerson(deal.CustomerPersonId)?.Customer is { } buyer)
        {
            int age = buyer.BirthYear > 0 ? Math.Max(18, sim.Clock.CurrentDate.Year - buyer.BirthYear) : 32;
            string returningNote = sim.State.PeopleRegistry.TryGetValue(buyer.PersonProfileId, out var prior) && prior.OwnershipHistory.Count > 0
                ? $"  ·  Returning buyer ({prior.OwnershipHistory.Count} prior car{(prior.OwnershipHistory.Count == 1 ? "" : "s")})"
                : "";
            string cityNote = buyer.CityCitizenId > 0 && sim.City.FindCitizen(buyer.CityCitizenId) is { } citizen
                ? $" · Local mood {citizen.DealershipSentiment * 100:+0;-0;0}"
                : "";
            _buyerInfo.Visible = true;
            _buyerInfo.Text = $"{buyer.Name}, age {age} · {buyer.Occupation} ({buyer.Hometown}) · {Ui.Money(buyer.AnnualIncome)}/yr · Credit {buyer.CreditScore}{cityNote}{returningNote}";
            _openBuyerWiki.Visible = sim.State.PeopleRegistry.ContainsKey(buyer.PersonProfileId);
        }
        else
        {
            _buyerInfo.Visible = false;
            _openBuyerWiki.Visible = false;
        }
        _reply.Text = deal.Status switch
        {
            DealStatus.Agreed => $"\"{deal.LastReply}\"  Sold at {Ui.Money(deal.AgreedPrice)}: they're signing now.",
            DealStatus.WalkedAway => $"\"{deal.LastReply}\"  They're leaving.",
            _ => $"\"{deal.LastReply ?? $"I was thinking {Ui.Money(deal.CustomerOffer)}."}\"",
        };
        _offer.Text = Ui.Money(deal.CustomerOffer);
        _round.Text = $"Round {Math.Min(deal.Round + 1, deal.MaxRounds)} of {deal.MaxRounds}";
        _guidance.Text = deal.Status != DealStatus.Open ? "This negotiation has ended."
            : deal.Mood < .3 ? "Close to walking. Take the offer or risk one more counter."
            : deal.HasTradeIn ? "Trade terms are on the right."
            : "";
        _acceptButton.Text = $"Accept {Ui.Money(deal.CustomerOffer)}";
        _mood.Value = deal.Mood;
        var moodColor = deal.Mood < 0.3 ? UiTheme.Negative : deal.Mood < 0.55 ? UiTheme.Accent : UiTheme.Positive;
        _moodFill.BgColor = moodColor;
        _moodWord.Text = deal.Mood >= 0.8 ? "Delighted"
            : deal.Mood >= 0.6 ? "Pleased"
            : deal.Mood >= 0.4 ? "Cautious"
            : deal.Mood >= 0.25 ? "Impatient"
            : "About to walk";
        _moodWord.Modulate = moodColor;

        _cashEffect.Visible = car is not null && deal.Status != DealStatus.WalkedAway;
        if (car is not null)
        {
            long allowance = deal.TradeInAccepted ? deal.TradeInAllowance : 0;
            long profit = deal.CustomerOffer - car.TotalInvested;
            _wholeDeal.Text = $"Profit at their offer: {Ui.SignedMoney(profit)}.";
            _wholeDeal.Modulate = profit >= 0 ? UiTheme.Positive : UiTheme.Negative;
            _car["Asking price"].Text = Ui.Money(car.StickerPrice);
            _car["Guide price"].Text = Ui.Money(sim.Guide.Retail(car));
            _car["Cost so far"].Text = Ui.Money(car.TotalInvested);
            _car["Profit at their offer"].Text = Ui.SignedMoney(profit) + TradeCashNote(deal.CustomerOffer - allowance + deal.TradeInPayoff, allowance);
            _car["Profit at their offer"].Modulate = profit >= 0 ? UiTheme.Positive : UiTheme.Negative;
            long price = deal.Status == DealStatus.Agreed ? deal.AgreedPrice : deal.CustomerOffer;
            long cash = sim.EstimateCashFromDeal(car, deal, price, deal.TradeInPlan);
            string tradeNote = deal.TradeInAccepted ? " and trade-in" : string.Empty;
            _cashEffect.Text = car.FloorplanOwed > 0
                ? $"Cash change after the car loan{tradeNote}: {Ui.SignedMoney(cash)}."
                : deal.TradeInAccepted
                    ? $"Cash change after the trade-in: {Ui.SignedMoney(cash)}."
                    : $"Cash from this sale: {Ui.SignedMoney(cash)}.";
            if (!sim.State.Rules.Sandbox && sim.Ledger.Cash + cash < 0)
                _cashEffect.Text += $" Cash after signing would be {Ui.Money(sim.Ledger.Cash + cash)}.";
            if (deal.HasTradeIn)
            {
                long cashIfKept = sim.EstimateCashFromDeal(car, deal, price, TradeInPlan.Keep);
                long cashIfWholesaled = sim.EstimateCashFromDeal(car, deal, price, TradeInPlan.Wholesale);
                _cashEffect.Text += $"\nKeep the trade {Ui.SignedMoney(cashIfKept)}. Sell it to a dealer {Ui.SignedMoney(cashIfWholesaled)}.";
            }
            _cashEffect.Modulate = cash < 0 ? UiTheme.Negative : UiTheme.Muted;
        }

        var trade = deal.HasTradeIn ? sim.FindAnyCar(deal.TradeInCarId) : null;
        _tradeBox.Visible = trade is not null;
        if (trade is null && deal.Status == DealStatus.Open)
            _guidance.Text = string.IsNullOrEmpty(_guidance.Text) ? "No trade-in is included." : _guidance.Text + " No trade-in is included.";
        _guidanceCallout.Visible = !string.IsNullOrEmpty(_guidance.Text);
        if (trade is not null)
        {
            var issues = trade.KnownDefects.Select(d => _session.Content.Defects.TryGet(d.DefectId, out var def) ? def.Name : d.DefectId).ToList();
            _tradeText.Text = $"{sim.Describe(trade)}, {Ui.Miles(trade.DisplayedMileage)}, condition {trade.Condition}\n"
                              + $"Problems spotted: {(issues.Count == 0 ? "none" : string.Join(", ", issues))}  ·  guide price {Ui.Money(sim.Guide.Retail(trade))}";
            string loan = deal.TradeInPayoff <= 0
                ? "Paid off."
                : deal.TradeUpsideDown
                    ? $"They still owe {Ui.Money(deal.TradeInPayoff)} on it: more than it's worth, by {Ui.Money(deal.TradeInPayoff - deal.TradeInAcv)}."
                    : $"They still owe {Ui.Money(deal.TradeInPayoff)} on it (you pay off their bank out of your offer).";
            _tradeNumbers.Text = $"Worth to you {Ui.Money(deal.TradeInAcv)}  ·  they want {Ui.Money(deal.CustomerTradeNumber)}  ·  you're offering {Ui.Money(deal.TradeInAllowance)}\n{loan}";
            foreach (var (plan, button) in _tradeChoices)
            {
                button.SetPressedNoSignal(plan == deal.TradeInPlan);
            }

            _tradeHelp.Text = sim.CanRecon
                ? "Choose what happens to their car if this deal closes. Keep and fix up sends it straight to your shop."
                : "Keep and fix up needs a repair shop with a lift, a toolbox and a mechanic. Other trade choices are available.";
            _tradeChoices[TradeInPlan.KeepAndRecon].Disabled = deal.Status != DealStatus.Open || !sim.CanRecon;
            _tradeChoices[TradeInPlan.KeepAndRecon].TooltipText = sim.CanRecon
                ? "Take it and send it to your repair shop right away"
                : "Needs a repair shop (a room with a lift and a toolbox) and a mechanic";
            long wholesale = sim.Guide.Wholesale(trade);
            long shortBy = deal.CustomerTradeNumber - deal.TradeInAllowance;
            long underwater = deal.TradeInPayoff - deal.TradeInAllowance;
            string feeling = !deal.TradeInAccepted
                ? string.Empty
                : (shortBy > 0 ? $" {Ui.Money(shortBy)} under their number: they'll knock some of it off what they pay for the car." : " They're happy with the number.")
                  + (underwater > 0 ? $" They have to cover {Ui.Money(underwater)} still owed on top of the price." : string.Empty);
            _tradeOutcome.Text = deal.TradeInPlan switch
            {
                TradeInPlan.Decline => deal.TradeInPayoff > 0
                    ? "They keep their car (and their loan) and pay the full price in cash."
                    : "They keep their car and pay the full price in cash.",
                TradeInPlan.Wholesale => $"Another dealer pays {Ui.Money(wholesale)} for it: {Ui.SignedMoney(wholesale - deal.TradeInAllowance)} compared with your offer.",
                TradeInPlan.KeepAndRecon => "It goes on the lot and into the repair shop.",
                _ => sim.MeetsSaleStandard(trade) ? "It goes on sale once it's in a For sale space."
                    : "It will be held off sale under your arrival standard.",
            } + feeling;

            if (car is not null)
            {
                long carProfit = deal.CustomerOffer - car.TotalInvested;
                long tradeProfit = deal.TradeInPlan switch
                {
                    TradeInPlan.Decline => 0,
                    TradeInPlan.Wholesale => wholesale - deal.TradeInAllowance,
                    _ => deal.TradeInAcv - deal.TradeInAllowance,
                };
                long whole = carProfit + tradeProfit;
                _wholeDeal.Text = deal.TradeInAccepted
                    ? $"Whole deal at their offer: your car {Ui.SignedMoney(carProfit)}, their car {Ui.SignedMoney(tradeProfit)} = {Ui.SignedMoney(whole)}"
                    : $"Whole deal at their offer: {Ui.SignedMoney(carProfit)}";
                _wholeDeal.Modulate = whole >= 0 ? UiTheme.Positive : UiTheme.Negative;
            }
        }

        SetButtons(deal.Status == DealStatus.Open);
    }

    private void SetButtons(bool enabled)
    {
        _counter.Editable = enabled;
        _counterButton.Disabled = !enabled;
        _acceptButton.Disabled = !enabled;
        _chipSplit.Disabled = !enabled;
        _chipMinus100.Disabled = !enabled;
        _chipMinus250.Disabled = !enabled;
        _chipGuide.Disabled = !enabled;
        var deal = CurrentDeal();
        var car = deal is not null ? _session.Sim.FindCar(deal.CarId) : null;
        bool canOfferWarranty = enabled && deal is { WarrantyOfferedInDeal: false }
            && car is { IsFactoryNew: false, BuyersGuide: DealershipTycoon.Sim.Inventory.BuyersGuide.AsIs };
        _offerWarrantyButton.Visible = deal is { WarrantyOfferedInDeal: false } && car is { IsFactoryNew: false, BuyersGuide: DealershipTycoon.Sim.Inventory.BuyersGuide.AsIs };
        _offerWarrantyButton.Disabled = !canOfferWarranty;
        _dealActions.Disabled = !enabled;
        bool tradeTerms = enabled && deal is { TradeInAccepted: true };
        _allowance.Editable = tradeTerms;
        _setAllowance.Disabled = !tradeTerms;
        _theirNumber.Disabled = !tradeTerms;
        _atAcv.Disabled = !tradeTerms;
        foreach (var (plan, button) in _tradeChoices)
        {
            button.Disabled = !enabled || (plan == TradeInPlan.KeepAndRecon && !_session.Sim.CanRecon);
        }
    }
}

/// <summary>Bottom-left list of deals being negotiated right now, each with a button to step in.</summary>
public partial class DealsTray : PanelContainer
{
    private GameSession _session = null!;
    private VBoxContainer _list = null!;
    private string _shown = string.Empty;

    public event Action<int>? TakeOver;
    public event Action<int>? OpenPrivateOffer;

    public void Bind(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        _list = Ui.Column(4);
        AddChild(Ui.Column(4, UiTheme.Caption("Deals in progress"), _list));
        Visible = false;
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        var sim = _session.Sim;
        var deals = sim.OpenDeals.Where(d => sim.FindCar(d.CarId) is not null).ToList();
        var privateOffers = sim.OpenPrivateOffers.Where(o => sim.FindAnyCar(o.CarId) is not null).ToList();
        string key = string.Join(';', deals.Select(d => $"{d.Id}{d.PlayerControlled}"))
            + "|" + string.Join(';', privateOffers.Select(o => $"{o.Id}:{o.AskingPrice}:{o.PlayerControlled}:{o.SalespersonId}:{sim.State.Rules.AutoBuyPrivateCars && sim.HasSalesStaffOnShift}"));
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        Visible = deals.Count > 0 || privateOffers.Count > 0;
        foreach (var child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        foreach (var offer in privateOffers)
        {
            int offerId = offer.Id;
            var car = sim.FindAnyCar(offer.CarId)!;
            bool automatic = sim.State.Rules.AutoBuyPrivateCars && sim.HasSalesStaffOnShift && !offer.PlayerControlled;
            var tag = Ui.Label(automatic ? (sim.FindStaff(offer.SalespersonId)?.Name ?? "Waiting for staff") : "Seller:", UiTheme.Positive);
            tag.AddThemeFontSizeOverride("font_size", 14);
            var label = Ui.Label($"{sim.Describe(car)} (asking {Ui.Money(offer.AskingPrice)})");
            label.AddThemeFontSizeOverride("font_size", 14);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var row = Ui.Row(8, tag, label, UiTheme.Primary(Ui.Button(automatic ? "Take over" : "Meet", () => OpenPrivateOffer?.Invoke(offerId), "Appraise and negotiate to buy this seller's car")));
            row.MouseFilter = MouseFilterEnum.Stop;
            Ui.OnContextClick(row, position => _session.ShowContextMenu(row.GetGlobalTransformWithCanvas() * position,
            [
                new("Meet seller (Appraise / Offer)", () => OpenPrivateOffer?.Invoke(offerId)),
                new("Show seller on lot", () => _session.LocatePerson(offer.SellerPersonId)),
            ]));
            _list.AddChild(row);
        }

        foreach (var deal in deals)
        {
            string seller = sim.Staff.FirstOrDefault(s => s.PersonId == deal.SalespersonPersonId)?.Name.Split(' ')[0] ?? "Staff";
            int id = deal.Id;
            var sellerLabel = Ui.Label($"{seller}:");
            sellerLabel.AddThemeFontSizeOverride("font_size", 14);
            sellerLabel.MouseFilter = MouseFilterEnum.Pass;
            Ui.OnDoubleClick(sellerLabel, _ => _session.LocatePerson(deal.SalespersonPersonId));
            var label = Ui.Label($"{sim.Describe(sim.FindCar(deal.CarId)!)}{(deal.HasTradeIn ? " + trade" : string.Empty)}");
            label.AddThemeFontSizeOverride("font_size", 14);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.MouseFilter = MouseFilterEnum.Pass;
            Ui.OnDoubleClick(label, _ => CarActions.OpenInCars(_session, deal.CarId));
            var row = Ui.Row(8, sellerLabel, label, UiTheme.Primary(Ui.Button(deal.PlayerControlled ? "Open" : "Take over", () => TakeOver?.Invoke(id), "Negotiate this deal yourself")));
            row.MouseFilter = MouseFilterEnum.Stop;
            Ui.OnContextClick(row, position => _session.ShowContextMenu(row.GetGlobalTransformWithCanvas() * position,
            [
                new(deal.PlayerControlled ? "Open deal" : "Take over deal", () => TakeOver?.Invoke(id)),
                new("Open car details", () => CarActions.OpenInCars(_session, deal.CarId, "deal")),
                new("Show customer on lot", () => _session.LocatePerson(deal.CustomerPersonId)),
            ]));
            _list.AddChild(row);
        }
    }
}
