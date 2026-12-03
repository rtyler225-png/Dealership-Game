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
        Body.AddChild(Ui.Row(16, Ui.Label("Their offer", UiTheme.Muted), _offer, _round));

        _mood = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.01, ShowPercentage = false, CustomMinimumSize = new Vector2(200, 14) };
        Body.AddChild(Ui.Row(10, Ui.Label("Customer mood", UiTheme.Muted), _mood));
        Body.AddChild(new HSeparator());

        Body.AddChild(Ui.Facts(out _car, "Sticker", "Guide (retail)", "You've put in", "Profit at their offer"));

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
            (TradeInPlan.KeepAndRecon, "Keep + recon", "Take it and queue it for recon right away"),
            (TradeInPlan.Wholesale, "Wholesale it", "Take it and sell it straight on to a wholesaler"),
        })
        {
            var button = new Button { Text = text, ToggleMode = true, ButtonGroup = group, FocusMode = FocusModeEnum.None, TooltipText = tip };
            button.Pressed += () => _session.Issue(new SetTradeInCommand(_dealId, plan));
            choices.AddChild(button);
            _tradeChoices[plan] = button;
        }

        _tradeBox.AddChild(choices);
        _tradeOutcome = Ui.Label(string.Empty, UiTheme.Muted);
        _tradeBox.AddChild(_tradeOutcome);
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

    /// <summary>Takes over a deal and shows it.</summary>
    public void Show(int dealId)
    {
        _dealId = dealId;
        _session.Issue(new TakeOverDealCommand(dealId));
        _session.Sim.ProcessCommands();
        if (_session.Sim.FindDeal(dealId) is { } deal && _session.Sim.FindCar(deal.CarId) is { } car)
        {
            _counter.Value = car.StickerPrice;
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
            _car["Sticker"].Text = Ui.Money(car.StickerPrice);
            _car["Guide (retail)"].Text = Ui.Money(sim.Guide.Retail(car));
            _car["You've put in"].Text = Ui.Money(car.TotalInvested);
            _car["Profit at their offer"].Text = Ui.SignedMoney(profit) + (allowance > 0 ? $"  (they pay {Ui.Money(deal.CustomerOffer - allowance)} cash + trade)" : string.Empty);
            _car["Profit at their offer"].Modulate = profit >= 0 ? UiTheme.Positive : UiTheme.Negative;
        }

        var trade = deal.HasTradeIn ? sim.FindAnyCar(deal.TradeInCarId) : null;
        _tradeBox.Visible = trade is not null;
        if (trade is not null)
        {
            var issues = trade.KnownDefects.Select(d => _session.Content.Defects.TryGet(d.DefectId, out var def) ? def.Name : d.DefectId).ToList();
            _tradeText.Text = $"{sim.Describe(trade)}, {Ui.Miles(trade.DisplayedMileage)}, condition {trade.Condition}\n"
                              + $"Issues spotted: {(issues.Count == 0 ? "none" : string.Join(", ", issues))}\n"
                              + $"Allowance {Ui.Money(deal.TradeInAllowance)}  ·  book retail {Ui.Money(sim.Guide.Retail(trade))}";
            foreach (var (plan, button) in _tradeChoices)
            {
                button.SetPressedNoSignal(plan == deal.TradeInPlan);
            }

            _tradeChoices[TradeInPlan.KeepAndRecon].Disabled = deal.Status != DealStatus.Open || !sim.CanRecon;
            _tradeChoices[TradeInPlan.KeepAndRecon].TooltipText = sim.CanRecon
                ? "Take it and queue it for recon right away"
                : "Needs a recon bay (lift + toolbox) and a recon tech";
            long wholesale = sim.Guide.Wholesale(trade);
            _tradeOutcome.Text = deal.TradeInPlan switch
            {
                TradeInPlan.Decline => "They keep their car and pay the full price in cash.",
                TradeInPlan.Wholesale => $"A wholesaler pays {Ui.Money(wholesale)} for it: {Ui.SignedMoney(wholesale - deal.TradeInAllowance)} against the allowance.",
                TradeInPlan.KeepAndRecon => "It goes on the lot and into the recon queue.",
                _ => "It goes on the lot, priced at guide.",
            };
        }

        SetButtons(deal.Status == DealStatus.Open);
    }

    private void SetButtons(bool enabled)
    {
        _counterButton.Disabled = !enabled;
        _acceptButton.Disabled = !enabled;
        _walkButton.Disabled = !enabled;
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
