using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Screen for negotiating an outright cash purchase from a walk-in private seller.
/// Lets the player appraise the car with the best available staff member, inspect known problems
/// and title history, pick Keep / Keep &amp; fix up / Sell to a dealer, and haggle or decline.
/// </summary>
public partial class PrivateOfferWindow : HudWindow
{
    private const float SideWidth = 420;
    private GameSession _session = null!;
    private int _offerId;

    private Label _sellerBio = null!;
    private Button _sellerWiki = null!;
    private Label _reply = null!;
    private Label _asking = null!;
    private Label _round = null!;
    private PanelContainer _rivalBanner = null!;
    private Label _rivalText = null!;
    private ProgressBar _mood = null!;
    private StyleBoxFlat _moodFill = null!;
    private Label _moodWord = null!;
    private readonly Dictionary<TradeInPlan, Button> _planButtons = [];
    private Label _planSummary = null!;
    private SpinBox _offerBox = null!;
    private Button _offerButton = null!;
    private Button _delegate = null!;
    private Button _declineButton = null!;
    private Button _openCarButton = null!;
    private Button _closeButton = null!;
    private VBoxContainer _negotiateBox = null!;
    private VBoxContainer _doneBox = null!;
    private Label _blockLabel = null!;

    private Label _carTitle = null!;
    private Button _carWiki = null!;
    private Label _carSub = null!;
    private CarSideView _picture = null!;
    private Dictionary<string, Label> _facts = null!;
    private Label _history = null!;
    private Label _problems = null!;
    private Button _appraiseButton = null!;
    private Label _appraisedBadge = null!;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Private seller", new Vector2(980, 0));

        _sellerBio = Ui.Text(string.Empty, 320, UiTheme.Muted, 13);
        _sellerBio.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _sellerWiki = Ui.Button("View seller", () =>
        {
            if (CurrentOffer() is { } offer && _session.Sim.State.PeopleRegistry.ContainsKey(offer.PersonProfileId))
                _session.FollowLink("private_offer", "catalog", () => _session.ShowWikiPage("person:" + offer.PersonProfileId));
        }, "Open this seller's People Wiki dossier");

        _reply = Ui.Text(string.Empty, 430, Colors.White, 17);
        _reply.MouseFilter = MouseFilterEnum.Pass;
        _reply.TooltipText = "Double-click to find this seller on the lot.";
        Ui.OnDoubleClick(_reply, _ =>
        {
            if (CurrentOffer() is { } offer) _session.LocatePerson(offer.SellerPersonId);
        });

        _asking = Ui.Label(string.Empty, UiTheme.Accent, 24);
        _round = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _rivalText = Ui.Text(string.Empty, 400, UiTheme.Accent, 13);
        _rivalBanner = Ui.Callout(_rivalText, UiTheme.Accent);
        _rivalBanner.Visible = false;

        _mood = new ProgressBar { MinValue = 0, MaxValue = 1, Step = 0.01, ShowPercentage = false, CustomMinimumSize = new Vector2(180, 14) };
        _moodFill = UiTheme.Box(UiTheme.Positive, 0, 0);
        _moodFill.SetCornerRadiusAll(4);
        var moodBg = UiTheme.Box(UiTheme.Raised, 0, 0);
        moodBg.SetCornerRadiusAll(4);
        _mood.AddThemeStyleboxOverride("fill", _moodFill);
        _mood.AddThemeStyleboxOverride("background", moodBg);
        _moodWord = Ui.Label(string.Empty, UiTheme.Muted, 13);

        var planRow = new HBoxContainer();
        planRow.AddThemeConstantOverride("separation", 6);
        var planGroup = new ButtonGroup();
        foreach (var (plan, label, tip) in new[]
        {
            (TradeInPlan.Keep, "Keep on lot", "Pay cash and park it on your lot (owned outright, no floorplan loan)."),
            (TradeInPlan.KeepAndRecon, "Keep & fix up", "Pay cash and send it straight to your repair shop."),
            (TradeInPlan.Wholesale, "Sell to a dealer", "Pay cash and flip it immediately to a wholesaler."),
        })
        {
            var btn = new Button { Text = label, ToggleMode = true, ButtonGroup = planGroup, FocusMode = FocusModeEnum.None, TooltipText = tip };
            btn.Pressed += () => _session.Issue(new SetPrivateOfferPlanCommand(_offerId, plan));
            planRow.AddChild(btn);
            _planButtons[plan] = btn;
        }
        _planSummary = Ui.Text(string.Empty, 430, UiTheme.Muted, 13);

        _offerBox = Ui.MoneyBox(25, 1_000_000_000, 1000);
        _offerBox.UpdateOnTextChanged = true;
        _offerBox.ValueChanged += _ => RefreshPlanSummary();
        _offerBox.GetLineEdit().TextSubmitted += _ => SubmitOffer();
        _offerButton = UiTheme.Primary(Ui.Button("Make offer", SubmitOffer, "Make an all-cash purchase offer."));
        _declineButton = Ui.Button("Decline & send away", () =>
        {
            _session.Issue(new DeclinePrivateOfferCommand(_offerId));
            _session.Sim.ProcessCommands();
            Refresh();
        }, "Politely pass on this car.");
        _blockLabel = Ui.Text(string.Empty, 430, UiTheme.Negative, 13);
        _blockLabel.Visible = false;

        var chips = Ui.WrappingRow(6,
            Ui.Button("Dealer value", () => SetChipValue(offer => _session.Sim.FindAnyCar(offer.CarId) is { } c ? _session.Sim.Guide.AuctionWholesale(c) : offer.AskingPrice)),
            Ui.Button("Split diff", () => SetChipValue(offer =>
            {
                var c = _session.Sim.FindAnyCar(offer.CarId);
                long w = c is not null ? _session.Sim.Guide.AuctionWholesale(c) : offer.AskingPrice;
                return MarketGuide.RoundTo((w + offer.AskingPrice) / 2.0, 25);
            })),
            Ui.Button("Match ask", () => SetChipValue(offer => offer.AskingPrice)),
            Ui.Button("-$100", () => SetChipValue(_ => Math.Max(25, (long)_offerBox.Value - 100))));

        _delegate = Ui.Button("Hand back to sales staff", () =>
        {
            _session.Issue(new ControlPrivateOfferCommand(_offerId, false));
            Close();
        }, "Resume automatic negotiation. Staff keep the car if they buy it.");
        _negotiateBox = Ui.Column(8,
            Ui.Label("If you buy this car:", UiTheme.Muted, 13),
            planRow,
            _planSummary,
            new HSeparator(),
            Ui.Label("Your all-cash offer", UiTheme.Muted, 13),
            Ui.Row(8, _offerBox, _offerButton),
            chips,
            _blockLabel,
            Ui.WrappingRow(8, _declineButton, _delegate));

        _openCarButton = UiTheme.Primary(Ui.Button("Open bought car", () =>
        {
            if (CurrentOffer() is { Status: PrivateOfferStatus.Accepted } offer && _session.Sim.FindCar(offer.CarId) is not null)
                CarActions.OpenInCars(_session, offer.CarId);
        }));
        _closeButton = Ui.Button("Close", Close);
        _doneBox = Ui.Column(8, Ui.Row(8, _openCarButton, _closeButton));
        _doneBox.Visible = false;

        var left = Ui.Column(8,
            Ui.Row(8, _sellerBio, _sellerWiki),
            _reply,
            Ui.Row(14, Ui.Label("Asking", UiTheme.Muted), _asking, _round),
            _rivalBanner,
            Ui.Row(10, Ui.Label("Seller mood", UiTheme.Muted), _mood, _moodWord),
            new HSeparator(),
            _negotiateBox,
            _doneBox);

        _carTitle = Ui.Text(string.Empty, 220, UiTheme.Accent, 18);
        _carTitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _carWiki = Ui.Button("Wiki", () =>
        {
            if (CurrentOffer() is { } offer)
                _session.FollowLink("private_offer", "catalog", () => _session.ShowWikiPage("car:" + offer.CarId));
        }, "View this car's specs & history in the World Wiki");
        _carSub = Ui.Text(string.Empty, SideWidth, UiTheme.Muted, 13);
        _picture = new CarSideView { CustomMinimumSize = new Vector2(0, 82) };
        var facts = Ui.Facts(out _facts, "VIN", "Suits", "Prior owners", "Guide retail", "Dealer value", "Est. spread");
        foreach (var lbl in _facts.Values)
        {
            lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        }
        _history = Ui.Text(string.Empty, SideWidth, UiTheme.Muted, 12);
        _problems = Ui.Text(string.Empty, SideWidth, null, 13);
        _appraiseButton = UiTheme.Primary(Ui.Button("Appraise car", () =>
        {
            _session.Issue(new AppraisePrivateOfferCommand(_offerId));
            _session.Sim.ProcessCommands();
            Refresh();
        }));
        _appraisedBadge = Ui.Text(string.Empty, SideWidth, UiTheme.Positive, 13);
        _appraisedBadge.Visible = false;

        var right = Ui.Column(6,
            Ui.Row(8, _carTitle, _carWiki),
            _carSub,
            _picture,
            facts,
            _history,
            Ui.Label("Known problems", UiTheme.Muted, 13),
            _problems,
            _appraiseButton,
            _appraisedBadge);

        Body.AddChild(Ui.ListAndDetails(left, right, SideWidth + 24, 520));
    }

    public void Show(int offerId)
    {
        _offerId = offerId;
        if (CurrentOffer() is { } offer && _session.Sim.FindAnyCar(offer.CarId) is { } car)
        {
            if (offer.Status == PrivateOfferStatus.Open)
                _session.Issue(new ControlPrivateOfferCommand(offer.Id, true));
            long initial = Math.Max(25, Math.Min(offer.AskingPrice, _session.Sim.Guide.AuctionWholesale(car)));
            _offerBox.SetValueNoSignal(initial);
        }
        Refresh();
    }

    private PrivatePurchaseOffer? CurrentOffer() => _session.Sim.FindPrivateOffer(_offerId);

    private void SetChipValue(Func<PrivatePurchaseOffer, long> compute)
    {
        if (CurrentOffer() is not { } offer) return;
        _offerBox.SetValueNoSignal(Math.Clamp(compute(offer), 25, 1_000_000_000));
        RefreshPlanSummary();
    }

    private void SubmitOffer()
    {
        _offerBox.Apply();
        _session.Issue(new OfferPrivatePurchaseCommand(_offerId, (long)_offerBox.Value));
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private void RefreshPlanSummary()
    {
        var offer = CurrentOffer();
        if (offer is null || _session.Sim.FindAnyCar(offer.CarId) is not { } car)
        {
            _planSummary.Text = string.Empty;
            return;
        }

        long amount = (long)_offerBox.Value;
        long wholesale = _session.Sim.Guide.Wholesale(car);
        long retail = _session.Sim.Guide.Retail(car);
        _planSummary.Text = offer.AcquisitionPlan switch
        {
            TradeInPlan.Wholesale => $"Cash out {Ui.Money(amount)} · instant dealer flip {Ui.Money(wholesale)} ({Ui.SignedMoney(wholesale - amount)})",
            TradeInPlan.KeepAndRecon => $"Cash out {Ui.Money(amount)} (no car loan) · goes straight to Repairs. Guide retail {Ui.Money(retail)}.",
            _ => $"Cash out {Ui.Money(amount)} (no car loan) · guide retail {Ui.Money(retail)} ({Ui.SignedMoney(retail - amount)} spread before repairs).",
        };
    }

    protected override void Refresh()
    {
        var offer = CurrentOffer();
        if (offer is null)
        {
            _negotiateBox.Visible = false;
            _doneBox.Visible = true;
            _openCarButton.Visible = false;
            _reply.Text = "This seller has already left.";
            return;
        }

        var sim = _session.Sim;
        var car = sim.FindAnyCar(offer.CarId);
        int age = offer.BirthYear > 0 ? Math.Max(18, sim.Clock.CurrentDate.Year - offer.BirthYear) : 0;
        string ageText = age > 0 ? $", age {age}" : string.Empty;
        _sellerBio.Text = $"{offer.SellerName}{ageText} · {offer.Occupation} ({offer.Hometown})";
        _sellerWiki.Visible = sim.State.PeopleRegistry.ContainsKey(offer.PersonProfileId);
        _reply.Text = offer.LastReply;
        _asking.Text = Ui.Money(offer.AskingPrice);
        _round.Text = $"Round {offer.Round + (offer.Status == PrivateOfferStatus.Open ? 1 : 0)} of {offer.MaxRounds}";

        _rivalBanner.Visible = offer.RivalOffer > 0;
        if (_rivalBanner.Visible)
        {
            _rivalText.Text = $"Competing offer: {offer.RivalDealerName} offered {Ui.Money(offer.RivalOffer)}.";
        }

        _mood.Value = offer.Mood;
        (_moodWord.Text, _moodFill.BgColor) = offer.Mood switch
        {
            >= 0.70 => ("Friendly", UiTheme.Positive),
            >= 0.40 => ("Wary", UiTheme.Mixed),
            _ => ("About to walk", UiTheme.Negative),
        };

        bool isOpen = offer.Status == PrivateOfferStatus.Open;
        _delegate.Visible = sim.State.Rules.AutoBuyPrivateCars;
        _negotiateBox.Visible = isOpen;
        _doneBox.Visible = !isOpen;
        _openCarButton.Visible = offer.Status == PrivateOfferStatus.Accepted && sim.FindCar(offer.CarId) is not null;

        if (isOpen)
        {
            foreach (var (plan, btn) in _planButtons)
            {
                btn.SetPressedNoSignal(offer.AcquisitionPlan == plan);
                btn.Disabled = plan == TradeInPlan.KeepAndRecon && !sim.CanRecon;
            }

            long amount = (long)_offerBox.Value;
            string? block = sim.State.Rules.Bankrupt ? "Buying is frozen."
                : !sim.CanAfford(amount) ? $"Need {Ui.Money(amount)} cash to buy outright."
                : offer.AcquisitionPlan != TradeInPlan.Wholesale && sim.ParkingRoom == 0 ? Simulation.NoParkingRoom
                : null;
            _blockLabel.Visible = block is not null;
            _blockLabel.Text = block ?? string.Empty;
            Ui.Allow(_offerButton, block, "Make an all-cash purchase offer.");
            RefreshPlanSummary();
        }

        if (car is null)
        {
            _carTitle.Text = "Vehicle unavailable";
            _carWiki.Visible = false;
            return;
        }

        var content = _session.Content;
        var model = sim.GetModelInfo(car.ModelId);
        string paint = content.PaintColors.TryGet(car.PaintId, out var p) ? p.Name : car.PaintId;
        string body = content.BodyTypes.TryGet(model.BodyType, out var b) ? b.Name : model.BodyType;
        _carTitle.Text = sim.Describe(car);
        _carWiki.Visible = true;
        _carSub.Text = $"{paint} {body.ToLowerInvariant()}  ·  {Ui.Miles(car.DisplayedMileage)}  ·  {car.TitleBrand} title";
        _picture.Show(model.BodyType, p is not null ? Color.FromHtml(p.Hex) : Colors.Gray);

        long wholesale = sim.Guide.AuctionWholesale(car);
        long retail = sim.Guide.Retail(car);
        long spread = retail - offer.AskingPrice;
        int owners = Math.Max(1, car.TitleHistory.Count > 0 ? car.TitleHistory.Count : car.OwnerHistory.Count);
        string segId = sim.Guide.SegmentIdFor(car);
        _facts["VIN"].Text = string.IsNullOrEmpty(car.Vin) ? "—" : car.Vin;
        _facts["Suits"].Text = content.Segments.TryGet(segId, out var seg) ? $"{seg.Name} buyers" : segId;
        _facts["Prior owners"].Text = (owners == 1 ? "1 prior owner" : $"{owners} prior owners") + $" · {car.TitleBrand}";
        _facts["Prior owners"].Modulate = car.TitleBrand is "Rebuilt" or "Flood history" or "Salvage"
            ? UiTheme.Negative
            : car.TitleBrand != "Clean" ? UiTheme.Accent : Colors.White;
        _facts["Guide retail"].Text = Ui.Money(retail);
        _facts["Dealer value"].Text = Ui.Money(wholesale);
        _facts["Est. spread"].Text = $"{Ui.SignedMoney(spread)} vs asking";
        _facts["Est. spread"].Modulate = spread >= 300 ? UiTheme.Positive : spread >= 0 ? UiTheme.Accent : UiTheme.Negative;

        _history.Visible = car.TitleHistory.Count > 0;
        if (_history.Visible)
        {
            _history.Text = "Owner log: " + string.Join(" | ", car.TitleHistory.Select(t =>
            {
                string m = t.MilesDriven > 0 ? $"+{Ui.Miles(t.MilesDriven)}" : $"{t.FromYear}";
                return $"{t.OwnerName} ({m}): {(string.IsNullOrEmpty(t.IncidentSummary) ? t.Event : t.IncidentSummary)}";
            }));
        }

        var lines = car.KnownDefects
            .Select(d => content.Defects.TryGet(d.DefectId, out var def) ? $"• {def.Name} (~{Ui.Money(def.RepairCost)})" : $"• {d.DefectId}")
            .Concat(car.ObservedSymptoms.Select(s => $"• {(content.Symptoms.TryGet(s, out var sym) ? sym.Name : s)} (noticed)"))
            .ToList();
        _problems.Text = (lines.Count == 0 ? "None spotted." : string.Join("\n", lines))
            + (offer.Appraised ? string.Empty : "\nNot appraised yet — hidden problems may be present.");

        _appraiseButton.Visible = isOpen && !offer.Appraised;
        if (_appraiseButton.Visible)
        {
            var (label, _) = sim.BestAppraiser();
            _appraiseButton.Text = $"Appraise car ({label})";
            _appraiseButton.TooltipText = "Check this car over before making an offer using your best available on-shift staff member.";
        }

        _appraisedBadge.Visible = offer.Appraised;
        if (_appraisedBadge.Visible)
        {
            _appraisedBadge.Text = $"Appraised by {offer.AppraiserSummary} · "
                + $"{offer.DefectsSpottedOnAppraisal} problem{(offer.DefectsSpottedOnAppraisal == 1 ? "" : "s")}, "
                + $"{offer.SymptomsSpottedOnAppraisal} symptom{(offer.SymptomsSpottedOnAppraisal == 1 ? "" : "s")} found.";
        }
    }
}
