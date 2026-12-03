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
    private SpinBox _counter = null!;
    private Button _counterButton = null!;
    private Button _acceptButton = null!;
    private Button _walkButton = null!;
    private int _dealId;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Deal", new Vector2(520, 0));

        _reply = Ui.Label(string.Empty, Colors.White, 18);
        _reply.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _reply.CustomMinimumSize = new Vector2(480, 0);
        Body.AddChild(_reply);

        _offer = Ui.Label(string.Empty, UiTheme.Accent, 24);
        _round = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(Ui.Row(16, Ui.Explain(Ui.Label("Their offer", UiTheme.Muted), "What the customer will pay right now. Counter higher and they may come up a bit, but push too hard and they leave."), _offer, _round));

        _mood = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.01, ShowPercentage = false, CustomMinimumSize = new Vector2(200, 14) };
        Body.AddChild(Ui.Row(10, Ui.Label("Customer mood", UiTheme.Muted), _mood));
        Body.AddChild(new HSeparator());

        Body.AddChild(Ui.Facts(out _car, "Asking price", "Guide price", "Cost so far", "Profit at their offer"));

        _tradeBox = Ui.Column(4);
        _tradeText = Ui.Label();
        _tradeText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tradeText.CustomMinimumSize = new Vector2(480, 0);
        _tradeBox.AddChild(new HSeparator());
        _tradeBox.AddChild(Ui.Label("Trade-in", UiTheme.Accent));
        _tradeBox.AddChild(_tradeText);
        var choices = Ui.Row(4);
        var group = new ButtonGroup();
        foreach (var (plan, text, tip) in new[]
        {
            (TradeInPlan.Decline, "Decline", "Turn it down. Some buyers walk over it."),
            (TradeInPlan.Keep, "Keep it", "Take it and put it on the lot for sale"),
            (TradeInPlan.KeepAndRecon, "Keep + fix up", "Take it and send it to your repair shop right away"),
            (TradeInPlan.Wholesale, "Sell to a dealer", "Take it and sell it straight on to another dealer for quick cash"),
        })
        {
            var button = new Button { Text = text, ToggleMode = true, ButtonGroup = group, FocusMode = FocusModeEnum.None, TooltipText = tip };
            button.Pressed += () => _session.Issue(new SetTradeInCommand(_dealId, plan));
            choices.AddChild(button);
            _tradeChoices[plan] = button;
        }

        _tradeBox.AddChild(choices);
        _tradeNumbers = Ui.Label();
        _tradeNumbers.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tradeNumbers.CustomMinimumSize = new Vector2(480, 0);
        _tradeBox.AddChild(_tradeNumbers);
        _allowance = Ui.MoneyBox(0, 100_000, 25, 1000);
        _allowance.TooltipText = "What you give them for their car, taken off the price";
        _allowance.GetLineEdit().TextSubmitted += _ =>
        {
            _allowance.Apply();
            SetAllowance((long)_allowance.Value);
        };
        _setAllowance = Ui.Button("Offer this", () => SetAllowance((long)_allowance.Value),
            "Below their number, they'll pay less for your car, and cutting it mid-deal annoys them");
        _theirNumber = Ui.Button("Their number", () => SetAllowance(CurrentDeal()?.CustomerTradeNumber ?? 0),
            "Give them what they think their car is worth");
        _atAcv = Ui.Button("Worth to you", () => SetAllowance(CurrentDeal()?.TradeInAcv ?? 0),
            "Give them what the car is worth to you: about what another dealer would pay");
        _tradeBox.AddChild(Ui.Row(6, Ui.Explain(Ui.Label("Your offer", UiTheme.Muted), "What you give them for their car. It comes off what they pay for yours."), _allowance, _setAllowance, _theirNumber, _atAcv));
        _tradeOutcome = Ui.Label(string.Empty, UiTheme.Muted);
        _tradeOutcome.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tradeOutcome.CustomMinimumSize = new Vector2(480, 0);
        _tradeBox.AddChild(_tradeOutcome);
        _wholeDeal = Ui.Label();
        _tradeBox.AddChild(_wholeDeal);
        Body.AddChild(_tradeBox);

        Body.AddChild(new HSeparator());
        _counter = Ui.MoneyBox(100, 100_000, 25, 1000);
        _counter.GetLineEdit().TextSubmitted += _ =>
        {
            _counter.Apply();
            _session.Issue(new CounterOfferCommand(_dealId, (long)_counter.Value));
        };
        _counterButton = UiTheme.Primary(Ui.Button("Counter", () => _session.Issue(new CounterOfferCommand(_dealId, (long)_counter.Value))));
        _acceptButton = Ui.Button("Accept offer", () => _session.Issue(new AcceptOfferCommand(_dealId)));
        _walkButton = Ui.Button("Walk away", () => _session.Issue(new WalkAwayCommand(_dealId)));
        Body.AddChild(Ui.Row(8, _counter, _counterButton, _acceptButton, _walkButton));
    }

    private static string TradeCashNote(long cash, long allowance) =>
        allowance <= 0 ? string.Empty
        : cash >= 0 ? $"  (they pay {Ui.Money(cash)} cash + trade)"
        : $"  (their trade covers it: you owe them {Ui.Money(-cash)})";

    private Deal? CurrentDeal() => _session.Sim.FindDeal(_dealId);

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
            SetButtons(false);
            return;
        }

        var car = sim.FindCar(deal.CarId);
        TitleLabel.Text = car is null ? "Deal" : $"Deal: {sim.Describe(car)}";
        _reply.Text = deal.Status switch
        {
            DealStatus.Agreed => $"\"{deal.LastReply}\"  Sold at {Ui.Money(deal.AgreedPrice)}: they're signing now.",
            DealStatus.WalkedAway => $"\"{deal.LastReply}\"  They're leaving.",
            _ => $"\"{deal.LastReply ?? $"I was thinking {Ui.Money(deal.CustomerOffer)}."}\"",
        };
        _offer.Text = Ui.Money(deal.CustomerOffer);
        _round.Text = $"round {Math.Min(deal.Round + 1, deal.MaxRounds)} of {deal.MaxRounds}";
        _mood.Value = deal.Mood;
        _mood.Modulate = deal.Mood < 0.3 ? UiTheme.Negative : deal.Mood < 0.55 ? UiTheme.Accent : UiTheme.Positive;

        if (car is not null)
        {
            long allowance = deal.TradeInAccepted ? deal.TradeInAllowance : 0;
            long profit = deal.CustomerOffer - car.TotalInvested;
            _car["Asking price"].Text = Ui.Money(car.StickerPrice);
            _car["Guide price"].Text = Ui.Money(sim.Guide.Retail(car));
            _car["Cost so far"].Text = Ui.Money(car.TotalInvested);
            _car["Profit at their offer"].Text = Ui.SignedMoney(profit) + TradeCashNote(deal.CustomerOffer - allowance + deal.TradeInPayoff, allowance);
            _car["Profit at their offer"].Modulate = profit >= 0 ? UiTheme.Positive : UiTheme.Negative;
        }

        var trade = deal.HasTradeIn ? sim.FindAnyCar(deal.TradeInCarId) : null;
        _tradeBox.Visible = trade is not null;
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
                TradeInPlan.Decline => "They keep their car (and their loan) and pay the full price in cash.",
                TradeInPlan.Wholesale => $"Another dealer pays {Ui.Money(wholesale)} for it: {Ui.SignedMoney(wholesale - deal.TradeInAllowance)} compared with your offer.",
                TradeInPlan.KeepAndRecon => "It goes on the lot and into the repair shop.",
                _ => "It goes on the lot, priced at guide.",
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
        _counterButton.Disabled = !enabled;
        _acceptButton.Disabled = !enabled;
        _walkButton.Disabled = !enabled;
        bool tradeTerms = enabled && CurrentDeal() is { TradeInAccepted: true };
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
        string key = string.Join(';', deals.Select(d => $"{d.Id}{d.PlayerControlled}"));
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        Visible = deals.Count > 0;
        foreach (var child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        foreach (var deal in deals)
        {
            string seller = sim.Staff.FirstOrDefault(s => s.PersonId == deal.SalespersonPersonId)?.Name.Split(' ')[0] ?? "Staff";
            int id = deal.Id;
            var label = Ui.Label($"{seller}: {sim.Describe(sim.FindCar(deal.CarId)!)}{(deal.HasTradeIn ? " + trade" : string.Empty)}");
            label.AddThemeFontSizeOverride("font_size", 14);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _list.AddChild(Ui.Row(8, label, UiTheme.Primary(Ui.Button(deal.PlayerControlled ? "Open" : "Take over", () => TakeOver?.Invoke(id), "Negotiate this deal yourself"))));
        }
    }
}
