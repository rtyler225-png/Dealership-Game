using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// A car's card, summary first. The top answers the questions every player has (what is it, what's it cost me,
/// what's it worth, what would I make, what should I do with it) in plain words, with the price controls and the
/// one or two actions that matter. "More ▸" opens everything else: specs, the 7 system bars and 30 parts, the cost
/// breakdown, the fix-or-sell estimate, specialist shops and auction selling.
/// </summary>
public partial class CarCard : HudWindow
{
    private static readonly (VehicleSystem System, string Label)[] SystemLabels =
    [
        (VehicleSystem.EngineCore, "Engine"),
        (VehicleSystem.FuelIgnitionExhaust, "Fuel & Exhaust"),
        (VehicleSystem.Cooling, "Cooling"),
        (VehicleSystem.TransmissionDrivetrain, "Transmission"),
        (VehicleSystem.ChassisBrakesTires, "Brakes & Tires"),
        (VehicleSystem.ElectricalHvac, "Electrical & A/C"),
        (VehicleSystem.BodyFrameInterior, "Body & Interior"),
    ];

    private sealed record SystemRow(ProgressBar Bar, Label Pct);
    private sealed record PartRow(Label Name, Label Health, Label Status);

    private GameSession _session = null!;
    private Label _subtitle = null!;
    private Label _specs = null!;
    private Label _orphanBadge = null!;
    private Label _lotStatus = null!;
    private CarSideView _picture = null!;
    private Label _sticker = null!;
    private Dictionary<string, Label> _summary = null!;
    private Label _nextStep = null!;
    private Label _issues = null!;
    private Dictionary<string, Label> _facts = null!;
    private Dictionary<string, Label> _money = null!;
    private readonly Dictionary<VehicleSystem, SystemRow> _systemRows = [];
    private Label _systemsNote = null!;
    private Button _partsToggle = null!;
    private ScrollContainer _partsScroll = null!;
    private readonly List<PartRow> _partRows = [];
    private bool _partsExpanded;
    private PanelContainer _approvalBanner = null!;
    private Label _approvalLabel = null!;
    private Label _roiSummary = null!;
    private Button _jumpStart = null!;
    private Button _recon = null!;
    private Button _deepTeardown = null!;
    private Button _wholesale = null!;
    private readonly Dictionary<string, Button> _subletButtons = [];
    private ScrollContainer _scroll = null!;
    private bool _scrollToBottom;
    private Button _moreToggle = null!;
    private VBoxContainer _more = null!;
    private bool _moreOpen;
    private Button _auctionReserve = null!;
    private Button _auctionNoReserve = null!;
    private Button _withdraw = null!;
    private Button _arbitrate = null!;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Car", new Vector2(376, 0));
        Closed += () => _session.SelectCar(0);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(356, 480),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _scroll = scroll;
        _scrollToBottom = OS.GetCmdlineUserArgs().Contains("--card-bottom");
        _moreOpen = OS.GetCmdlineUserArgs().Contains("--card-more");
        Body.AddChild(scroll);

        var content = Ui.Column(6);
        content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(content);

        // ---- Summary: what it is, what it costs you, what it's worth, what to do. ----
        _subtitle = Ui.Label(string.Empty, UiTheme.Muted, 14);
        _subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _subtitle.CustomMinimumSize = new Vector2(336, 0);
        content.AddChild(_subtitle);

        _picture = new CarSideView();
        content.AddChild(_picture);

        _lotStatus = Ui.Label(string.Empty, UiTheme.Negative, 13);
        _lotStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _lotStatus.CustomMinimumSize = new Vector2(336, 0);
        _lotStatus.Visible = false;
        content.AddChild(_lotStatus);

        _sticker = Ui.Label(string.Empty, Colors.White, 22);
        content.AddChild(Ui.Row(10, Ui.Term("Asking price"), _sticker));
        content.AddChild(Ui.Row(4,
            Ui.Button("-500", () => Nudge(-500)),
            Ui.Button("-100", () => Nudge(-100)),
            Ui.Button("+100", () => Nudge(100)),
            Ui.Button("+500", () => Nudge(500)),
            Ui.Button("Price at guide", SetToGuide, "Set the asking price to the guide price: a fair price most customers accept")));
        content.AddChild(Ui.Facts(out _summary, "Cost so far", "Guide price", "Profit at asking"));

        _nextStep = Ui.Label(string.Empty, UiTheme.Accent, 14);
        _nextStep.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _nextStep.CustomMinimumSize = new Vector2(336, 0);
        content.AddChild(_nextStep);

        _recon = UiTheme.Primary(Ui.Button("Fix it up", () => _session.Issue(new SendToReconCommand(_session.SelectedCarId, false)),
            Glossary.Explain("Fix it up")));
        _jumpStart = Ui.Button("Jump-start", () => _session.Issue(new JumpStartCarCommand(_session.SelectedCarId)),
            "Jump-start the dead battery so customers can test drive it");
        _wholesale = Ui.Button("Sell to a dealer", () => _session.Issue(new WholesaleCarCommand(_session.SelectedCarId)),
            Glossary.Explain("Dealer price"));
        _withdraw = Ui.Button("Bring it back", () => _session.Issue(new WithdrawConsignmentCommand(_session.SelectedCarId)),
            "Take it out of the auction and put it back on your lot");
        content.AddChild(Ui.Row(6, _recon, _jumpStart, _wholesale, _withdraw));

        _arbitrate = UiTheme.Primary(Ui.Button("Return it", () => _session.Issue(new FileArbitrationCommand(_session.SelectedCarId))));
        _arbitrate.AddThemeFontSizeOverride("font_size", 13);
        content.AddChild(_arbitrate);

        _approvalBanner = new PanelContainer { Visible = false };
        var bannerStyle = UiTheme.Box(UiTheme.Raised, 8, 6);
        bannerStyle.BorderColor = UiTheme.Accent;
        bannerStyle.SetBorderWidthAll(1);
        _approvalBanner.AddThemeStyleboxOverride("panel", bannerStyle);
        _approvalLabel = Ui.Label(string.Empty, UiTheme.Accent, 13);
        _approvalLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _approvalLabel.CustomMinimumSize = new Vector2(320, 0);
        _approvalBanner.AddChild(Ui.Column(4,
            _approvalLabel,
            Ui.Row(6,
                Ui.Button("Approve repairs", () => _session.Issue(new ApproveReconPlanCommand(_session.SelectedCarId)), "Pay for the repairs and let the mechanic finish"),
                Ui.Button("Open the Shop (K)", () => _session.RequestWindow("recon"), "Choose which repairs to do, part by part"))));
        content.AddChild(_approvalBanner);

        content.AddChild(Ui.Label("Known problems", UiTheme.Muted, 13));
        _issues = Ui.Label();
        _issues.AddThemeFontSizeOverride("font_size", 13);
        _issues.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _issues.CustomMinimumSize = new Vector2(336, 0);
        content.AddChild(_issues);

        // ---- More: everything for players who want the details. ----
        _moreToggle = UiTheme.Ghost(Ui.Button(string.Empty, ToggleMore, "Specs, part-by-part health, the full cost breakdown, specialists and auction selling"));
        _moreToggle.Alignment = HorizontalAlignment.Left;
        content.AddChild(_moreToggle);
        _more = Ui.Column(6);
        content.AddChild(_more);

        _specs = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _specs.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _specs.CustomMinimumSize = new Vector2(336, 0);
        _more.AddChild(_specs);

        _orphanBadge = Ui.Explain(Ui.Label("Maker went out of business: parts are scarce", UiTheme.Accent, 13),
            "Cars from defunct makers are worth less, and parts take longer to find.");
        _orphanBadge.Visible = false;
        _more.AddChild(_orphanBadge);

        _more.AddChild(Ui.Facts(out _facts, "Car type", "Mileage", "Condition", "Days on lot", "Where"));
        _more.AddChild(new HSeparator());

        _more.AddChild(Ui.Explain(Ui.Label("Health by system", UiTheme.Muted, 13),
            "What your mechanic has checked. \"?\" means nobody has looked yet: fix the car up to find out."));
        var sysGrid = new GridContainer { Columns = 3 };
        sysGrid.AddThemeConstantOverride("h_separation", 8);
        sysGrid.AddThemeConstantOverride("v_separation", 4);
        foreach (var (sys, labelText) in SystemLabels)
        {
            var name = Ui.Label(labelText, null, 13);
            name.CustomMinimumSize = new Vector2(126, 0);
            var bar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 100,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(150, 12),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            var pct = Ui.Label("100%", null, 13);
            pct.CustomMinimumSize = new Vector2(40, 0);
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            sysGrid.AddChild(name);
            sysGrid.AddChild(bar);
            sysGrid.AddChild(pct);
            _systemRows[sys] = new SystemRow(bar, pct);
        }

        _more.AddChild(sysGrid);
        _systemsNote = Ui.Label(string.Empty, UiTheme.Muted, 12);
        _more.AddChild(_systemsNote);

        _partsToggle = Ui.Button("All 30 parts ▸", ToggleParts, "Every part your mechanic has looked at");
        _more.AddChild(_partsToggle);

        _partsScroll = new ScrollContainer
        {
            Visible = false,
            CustomMinimumSize = new Vector2(338, 175),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        var partGrid = new GridContainer { Columns = 3 };
        partGrid.AddThemeConstantOverride("h_separation", 6);
        partGrid.AddThemeConstantOverride("v_separation", 2);
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var n = Ui.Label(string.Empty, null, 12);
            n.CustomMinimumSize = new Vector2(165, 0);
            var h = Ui.Label(string.Empty, null, 12);
            h.CustomMinimumSize = new Vector2(34, 0);
            var s = Ui.Label(string.Empty, UiTheme.Muted, 12);
            partGrid.AddChild(n);
            partGrid.AddChild(h);
            partGrid.AddChild(s);
            _partRows.Add(new PartRow(n, h, s));
        }

        _partsScroll.AddChild(partGrid);
        _more.AddChild(_partsScroll);
        _more.AddChild(new HSeparator());

        _more.AddChild(Ui.Label("Where the money went", UiTheme.Muted, 13));
        _more.AddChild(Ui.Facts(out _money, "Paid", "Repairs", "Interest so far", "Car loan owed", "Guide when bought", "Dealer price"));
        _more.AddChild(new HSeparator());

        _roiSummary = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _roiSummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _roiSummary.CustomMinimumSize = new Vector2(336, 0);
        _more.AddChild(_roiSummary);

        _deepTeardown = Ui.Button("Full inspection", () => _session.Issue(new SendToReconCommand(_session.SelectedCarId, true)),
            "Like Fix it up, but the mechanic strips it down: 2 hours slower, and they almost never miss a problem");
        _more.AddChild(_deepTeardown);

        var subletRow = Ui.Row(4);
        subletRow.AddChild(Ui.Term("Specialist", fontSize: 12));
        foreach (var (shopId, label) in new[]
        {
            ("body_shop", "Body"),
            ("transmission_shop", "Transmission"),
            ("machine_shop", "Engine"),
            ("alignment_tire_shop", "Tires"),
        })
        {
            string id = shopId;
            var btn = Ui.Button(label, () => _session.Issue(new SubletCarCommand(_session.SelectedCarId, id)));
            btn.AddThemeFontSizeOverride("font_size", 12);
            _subletButtons[shopId] = btn;
            subletRow.AddChild(btn);
        }

        _more.AddChild(subletRow);

        // Sell it at the next auction (with or without a minimum price).
        _auctionReserve = Ui.Button("Auction it", () =>
            _session.Issue(new ConsignCarCommand(_session.SelectedCarId, _session.Sim.FindCar(_session.SelectedCarId) is { } c ? _session.Sim.Guide.AuctionWholesale(c) : 0)));
        _auctionNoReserve = Ui.Button("Auction, no minimum", () => _session.Issue(new ConsignCarCommand(_session.SelectedCarId, 0)),
            "Sell to the highest bidder at the next auction, whatever it brings");
        foreach (var b in new[] { _auctionReserve, _auctionNoReserve })
        {
            b.AddThemeFontSizeOverride("font_size", 13);
        }

        _more.AddChild(Ui.Row(6, _auctionReserve, _auctionNoReserve));
        ApplyMore();
    }

    private void ToggleMore()
    {
        _moreOpen = !_moreOpen;
        ApplyMore();
    }

    private void ApplyMore()
    {
        _more.Visible = _moreOpen;
        _moreToggle.Text = _moreOpen ? "Less ▾" : "More: specs, parts, costs, auction ▸";
    }

    private void ToggleParts()
    {
        _partsExpanded = !_partsExpanded;
        _partsScroll.Visible = _partsExpanded;
        _partsToggle.Text = _partsExpanded ? "Hide parts ▾" : "All 30 parts ▸";
    }

    private Car? SelectedCar => _session.Sim.FindCar(_session.SelectedCarId);

    private void Nudge(long amount)
    {
        if (SelectedCar is { } car)
        {
            _session.Issue(new SetStickerPriceCommand(car.Id, Math.Max(100, car.StickerPrice + amount)));
        }
    }

    private void SetToGuide()
    {
        if (SelectedCar is { } car)
        {
            _session.Issue(new SetStickerPriceCommand(car.Id, MarketGuide.StickerFor(_session.Sim.Guide.Retail(car), 0)));
        }
    }

    protected override void Refresh()
    {
        if (SelectedCar is not { } car)
        {
            Close();
            return;
        }

        var sim = _session.Sim;
        var content = _session.Content;
        var model = sim.GetModelInfo(car.ModelId);
        string paint = content.PaintColors.TryGet(car.PaintId, out var p) ? p.Name : car.PaintId;
        string body = content.BodyTypes.TryGet(model.BodyType, out var b) ? b.Name : model.BodyType;
        int days = car.DaysInStock(sim.Today);
        bool aged = days >= content.Balance.Inventory.AgedCarDays;

        TitleLabel.Text = sim.Describe(car);
        _subtitle.Text = $"{paint} {body.ToLowerInvariant()}  ·  {Ui.Miles(car.DisplayedMileage)}  ·  {ConditionWord(car.Condition)} shape  ·  "
                         + (days == 1 ? "1 day on the lot" : $"{days} days on the lot");

        var spec = !string.IsNullOrEmpty(car.ModelYearSpecId) ? sim.State.Catalog.FindSpec(car.ModelYearSpecId) : null;
        var maker = spec is not null ? sim.State.Catalog.FindManufacturer(spec.ManufacturerId) : null;
        var engine = spec is not null ? sim.State.Catalog.FindEngine(spec.EngineId) : null;
        var trans = spec is not null ? sim.State.Catalog.FindTransmission(spec.TransmissionId) : null;
        var chassis = spec is not null ? sim.State.Catalog.FindChassis(spec.ChassisId) : null;
        if (spec is not null && engine is not null && trans is not null && chassis is not null)
        {
            _specs.Visible = true;
            _specs.Text = $"{engine.DisplacementL:0.0}L {engine.Layout} · {spec.Horsepower} HP · {spec.CombinedMpg:0.0} MPG · {chassis.Drivetrain} · {trans.Name}";
        }
        else
        {
            _specs.Visible = false;
        }

        _orphanBadge.Visible = maker is { IsOrphan: true };
        _picture.Show(model.BodyType, p is not null ? Color.FromHtml(p.Hex) : Colors.Gray);

        // Things you can see on the lot right now.
        var statusNotes = new List<string>();
        if (car.BatteryFlat)
        {
            statusNotes.Add("Dead battery: it won't start for a test drive");
        }

        if (!string.IsNullOrEmpty(car.LotPuddleType))
        {
            statusNotes.Add($"Leaking {car.LotPuddleType} onto the lot");
        }

        _lotStatus.Visible = statusNotes.Count > 0;
        _lotStatus.Text = string.Join(" · ", statusNotes);

        string milesText = Ui.Miles(car.DisplayedMileage);
        if (car.ShowsRolloverCue(sim.Clock.CurrentDate.Year))
        {
            milesText += " (low for its age: wound back?)";
        }

        string segId = sim.Guide.SegmentIdFor(car);
        _facts["Car type"].Text = content.Segments.TryGet(segId, out var segDef) ? segDef.Name : segId;
        _facts["Mileage"].Text = milesText;
        _facts["Condition"].Text = $"{car.Condition}/100  ({ConditionWord(car.Condition)})";
        _facts["Days on lot"].Text = days == 1 ? "1 day" : $"{days} days";
        _facts["Days on lot"].Modulate = aged ? UiTheme.Negative : Colors.White;
        _facts["Where"].Text = WhereText(sim, car);

        RefreshHealth(car, content);

        long guide = sim.Guide.Retail(car);
        long wholesale = sim.Guide.Wholesale(car);
        long atPurchase = car.BookValueAtPurchase > 0 ? car.BookValueAtPurchase : guide;
        long bookDelta = guide - atPurchase;
        _money["Paid"].Text = Ui.Money(car.PurchaseCost);
        _money["Repairs"].Text = Ui.Money(car.ReconSpent);
        _money["Interest so far"].Text = Ui.Money(car.InterestPaid);
        _money["Car loan owed"].Text = Ui.Money(car.FloorplanOwed);
        _money["Guide when bought"].Text = bookDelta switch
        {
            > 0 => $"{Ui.Money(atPurchase)}  (up {Ui.Money(bookDelta)} since)",
            < 0 => $"{Ui.Money(atPurchase)}  (down {Ui.Money(-bookDelta)} since)",
            _ => Ui.Money(atPurchase),
        };
        _money["Guide when bought"].Modulate = bookDelta >= 0 ? Colors.White : UiTheme.Negative;
        _money["Dealer price"].Text = Ui.Money(wholesale);

        // Summary numbers.
        _sticker.Text = Ui.Money(car.StickerPrice);
        long margin = car.StickerPrice - car.TotalInvested;
        double vsGuide = guide > 0 ? (car.StickerPrice - guide) * 100.0 / guide : 0;
        _summary["Cost so far"].Text = Ui.Money(car.TotalInvested);
        _summary["Guide price"].Text = Ui.Money(guide) + (Math.Abs(vsGuide) < 2 ? "  (you're at guide)"
            : vsGuide > 0 ? $"  (you're {vsGuide:0}% above)" : $"  (you're {-vsGuide:0}% below)");
        _summary["Guide price"].Modulate = vsGuide > 12 ? UiTheme.Accent : Colors.White;
        _summary["Profit at asking"].Text = Ui.SignedMoney(margin);
        _summary["Profit at asking"].Modulate = margin >= 0 ? UiTheme.Positive : UiTheme.Negative;

        var lines = new List<string>();
        foreach (string symId in car.ObservedSymptoms)
        {
            lines.Add($"• {(content.Symptoms.TryGet(symId, out var symDef) ? symDef.Name : symId)} (noticed, cause unknown)");
        }

        foreach (var d in car.KnownDefects)
        {
            lines.Add(content.Defects.TryGet(d.DefectId, out var def) ? $"• {def.Name} (about {Ui.Money(def.RepairCost)} to fix)" : $"• {d.DefectId}");
        }

        _issues.Text = lines.Count > 0 ? string.Join("\n", lines)
            : car.ReconInspected ? "None found." : "None found yet. Nobody has inspected it.";

        bool awaitingApproval = car.ActiveReconPlan is { AwaitingApproval: true };
        _approvalBanner.Visible = awaitingApproval;
        if (car.ActiveReconPlan is { AwaitingApproval: true } plan)
        {
            _approvalLabel.Text = $"Your mechanic wants {Ui.Money(plan.EstimatedTotalCost)} to fix it. That should add about "
                                  + $"{Ui.Money(plan.ProjectedRetailGain)} to its guide price. Your OK?";
        }

        var roi = sim.Guide.EstimateReconRoi(sim, car);
        _roiSummary.Text = $"Fix or sell? Fixing costs about {Ui.Money(roi.EstReconCost)}"
            + (roi.EstLeadDays > 0 ? $" and waits {roi.EstLeadDays} day{(roi.EstLeadDays == 1 ? string.Empty : "s")} for parts" : string.Empty)
            + $". Fixed and sold to a customer: {Ui.SignedMoney(roi.ProjectedRetailProfit)}. "
            + $"Sold to a dealer now: {Ui.SignedMoney(roi.ImmediateWholesaleProfit)}. "
            + (roi.RecommendRecon ? "Fixing it looks better." : "Selling it now looks better.");
        _roiSummary.Modulate = roi.RecommendRecon ? UiTheme.Positive : UiTheme.Accent;

        // Actions.
        bool canQueue = car.Status is CarStatus.OnStall or CarStatus.AwaitingStall;
        bool consigned = car.Status == CarStatus.Consigned;
        _jumpStart.Visible = car.BatteryFlat;
        _jumpStart.Disabled = !canQueue;
        _recon.Visible = !consigned;
        _recon.Disabled = !canQueue || !sim.CanRecon;
        _recon.TooltipText = sim.CanRecon
            ? Glossary.Explain("Fix it up")
            : "You need a repair shop first: build a room with a lift and a toolbox, and hire a mechanic (H).";
        _deepTeardown.Disabled = !canQueue || !sim.CanRecon;
        _wholesale.Text = $"Sell to a dealer: {Ui.Money(wholesale)}";
        _wholesale.Visible = !consigned;
        _wholesale.Disabled = car.Status is CarStatus.OnTestDrive or CarStatus.Moving or CarStatus.Sublet or CarStatus.Consigned;
        _withdraw.Visible = consigned;

        foreach (var (shopId, btn) in _subletButtons)
        {
            long est = SubletCarCommand.EstimateSubletCost(sim, car, shopId);
            btn.Disabled = !(car.Status is CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon) || est <= 0;
            btn.TooltipText = est > 0
                ? $"Send it out (~{Ui.Money(est)}, {SubletCarCommand.SubletDays(shopId)} days). They fix whatever they find in their area."
                : "Nothing known to be wrong in this area. Fix the car up first so your mechanic can find problems.";
        }

        bool canConsign = car.Status is CarStatus.OnStall or CarStatus.AwaitingStall;
        long reserve = sim.Guide.AuctionWholesale(car);
        int saleIn = Math.Max(1, sim.NextAuctionDay() - sim.Today);
        _auctionReserve.Text = $"Auction it (min {Ui.Money(reserve)})";
        _auctionReserve.TooltipText = $"Send it to the next auction (in {saleIn} day{(saleIn == 1 ? string.Empty : "s")}). Other dealers bid. "
            + $"If nobody bids {Ui.Money(reserve)} it comes back and you pay a {Ui.Money(_session.Content.Balance.Auction.NoSaleFee)} fee. "
            + $"If it sells, the auction keeps {Ui.Money(sim.SellerFeeFor(reserve))}.";
        _auctionReserve.Visible = !consigned;
        _auctionNoReserve.Visible = !consigned;
        _auctionReserve.Disabled = !canConsign;
        _auctionNoReserve.Disabled = !canConsign;

        string? arbitrable = sim.ArbitrableDefect(car);
        _arbitrate.Visible = arbitrable is not null;
        string? defectName = null;
        if (arbitrable is not null)
        {
            defectName = _session.Content.Defects.TryGet(arbitrable, out var arbDef) ? arbDef.Name : arbitrable;
            _arbitrate.Text = $"Return it to the auction: \"{defectName}\" wasn't mentioned";
            _arbitrate.TooltipText = $"The auction has to take it back and refund the {Ui.Money(car.PurchaseCost)} you bid. "
                + $"You pay a {Ui.Money(_session.Content.Balance.Auction.ArbitrationFee)} fee and don't get back the buyer's fee, "
                + $"interest or repairs. Open until day {car.ArbitrationUntilDay + 1}.";
        }

        (_nextStep.Text, _nextStep.Modulate) = NextStep(sim, car, guide, wholesale, vsGuide, days, aged, roi, defectName, awaitingApproval);

        if (_scrollToBottom)
        {
            _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;
        }
    }

    /// <summary>The one thing worth doing with this car right now, in plain words.</summary>
    private static (string Text, Color Color) NextStep(
        Simulation sim, Car car, long guide, long wholesale, double vsGuide, int days, bool aged, ReconRoiEstimate roi,
        string? returnableDefect, bool awaitingApproval)
    {
        switch (car.Status)
        {
            case CarStatus.Consigned:
                return ($"At the auction. It sells in {Math.Max(1, sim.NextAuctionDay() - sim.Today)} day(s)"
                        + (car.AuctionReserve > 0 ? $" if someone bids at least {Ui.Money(car.AuctionReserve)}." : ", whatever it brings."), UiTheme.Muted);
            case CarStatus.Sublet:
                return ($"At a specialist shop. Back in {Math.Max(1, car.SubletReturnDay - sim.Today)} day(s).", UiTheme.Muted);
            case CarStatus.InRecon when car.WaitingForPartsUntilDay > sim.Today:
                return ($"In the repair shop, waiting {car.WaitingForPartsUntilDay - sim.Today} day(s) for parts.", UiTheme.Muted);
            case CarStatus.InRecon:
                return ("In the repair shop being fixed up.", UiTheme.Muted);
            case CarStatus.OnTestDrive:
                return ("A customer is out test driving it.", UiTheme.Positive);
            case CarStatus.Moving:
                return ("Being moved.", UiTheme.Muted);
        }

        if (car.WaitingForPartsUntilDay > sim.Today)
        {
            return ($"Waiting {car.WaitingForPartsUntilDay - sim.Today} day(s) for ordered parts, then it goes back to the shop.", UiTheme.Muted);
        }

        if (returnableDefect is not null)
        {
            return ($"The auction didn't mention its {returnableDefect.ToLowerInvariant()}. You can still return it for a refund.", UiTheme.Accent);
        }

        if (awaitingApproval)
        {
            return ("Your mechanic needs your OK before spending more on repairs.", UiTheme.Accent);
        }

        if (car.Status == CarStatus.AwaitingStall)
        {
            return ("No free parking space on the lot, so customers can't see it. Build more spaces or sell a car.", UiTheme.Negative);
        }

        if (car.BatteryFlat)
        {
            return ("The battery is dead. Jump-start it so customers can test drive it.", UiTheme.Negative);
        }

        if (!car.ReconInspected && sim.CanRecon)
        {
            return car.ObservedSymptoms.Count > 0 || car.KnownDefects.Any()
                ? ("Something's not right with it. Fix it up so your mechanic can find out what, and sell it for more.", UiTheme.Accent)
                : ("Not inspected yet. Fixing it up finds hidden problems and makes it nicer, so it sells for more.", UiTheme.Accent);
        }

        if (car.KnownDefects.Any() && !roi.RecommendRecon)
        {
            return ($"Fixing it costs more than it adds. Selling it to a dealer ({Ui.Money(wholesale)}) is the safer bet.", UiTheme.Accent);
        }

        if (vsGuide > 12)
        {
            return ($"Priced well above the guide ({Ui.Money(guide)}). Most customers will walk. Try \"Price at guide\".", UiTheme.Accent);
        }

        if (aged)
        {
            return ($"It's sat {days} days, and every day costs loan interest. Drop the price, or sell it to a dealer.", UiTheme.Negative);
        }

        return ("Ready to sell. Customers will come and look at it.", UiTheme.Positive);
    }

    private static string WhereText(Simulation sim, Car car) => car.Status switch
    {
        CarStatus.OnStall => "On the lot",
        CarStatus.AwaitingStall => "Waiting for a parking space",
        CarStatus.Moving => "Being moved",
        CarStatus.InRecon => "In the repair shop",
        CarStatus.OnTestDrive => "Out on a test drive",
        CarStatus.Sublet => $"At a specialist (back in {Math.Max(1, car.SubletReturnDay - sim.Today)}d)",
        CarStatus.Consigned => $"At the auction (sells in {Math.Max(1, sim.NextAuctionDay() - sim.Today)}d"
                               + (car.AuctionReserve > 0 ? $", min {Ui.Money(car.AuctionReserve)})" : ", no minimum)"),
        _ => car.Status.ToString(),
    };

    private void RefreshHealth(Car car, DealershipTycoon.Sim.Content.ContentDatabase content)
    {
        int unknown = 0;
        foreach (var (sys, _) in SystemLabels)
        {
            int? h = car.PerceivedSystemHealth(sys, content);
            var row = _systemRows[sys];
            if (h is { } knownHealth)
            {
                row.Bar.Value = knownHealth;
                var color = knownHealth >= 70 ? UiTheme.Positive : knownHealth >= 40 ? UiTheme.Accent : UiTheme.Negative;
                row.Bar.Modulate = color;
                row.Pct.Text = $"{knownHealth}%";
                row.Pct.Modulate = color;
            }
            else
            {
                unknown++;
                bool suspected = car.HasSuspectedPartInSystem(sys, content);
                row.Bar.Value = 0;
                row.Bar.Modulate = suspected ? UiTheme.Accent : UiTheme.Muted;
                row.Pct.Text = suspected ? "Suspect" : "?";
                row.Pct.Modulate = suspected ? UiTheme.Accent : UiTheme.Muted;
            }
        }

        _systemsNote.Text = unknown > 0 ? "? = not checked yet. Fixing it up checks everything." : string.Empty;
        _systemsNote.Visible = unknown > 0;

        if (!_partsExpanded)
        {
            return;
        }

        // Only what the shop knows: uninspected parts show "?", and a diagnosis shows the mechanic's belief.
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var part = car.Parts[i];
            var row = _partRows[i];
            row.Name.Text = content.VehicleParts[i].Name;
            switch (part.Knowledge)
            {
                case PartKnowledge.Unknown:
                    (row.Health.Text, row.Health.Modulate) = ("?", UiTheme.Muted);
                    (row.Status.Text, row.Status.Modulate) = ("Not checked", UiTheme.Muted);
                    break;
                case PartKnowledge.Suspected:
                    (row.Health.Text, row.Health.Modulate) = ("~?", UiTheme.Accent);
                    (row.Status.Text, row.Status.Modulate) = ("Might be bad", UiTheme.Accent);
                    break;
                case PartKnowledge.Diagnosed:
                    (row.Health.Text, row.Health.Modulate) = ("bad?", UiTheme.Negative);
                    (row.Status.Text, row.Status.Modulate) = ("Mechanic says replace", UiTheme.Accent);
                    break;
                default:
                    row.Health.Text = $"{part.Health}%";
                    row.Health.Modulate = part.Health >= 65 ? UiTheme.Positive : part.Health >= 38 ? UiTheme.Accent : UiTheme.Negative;
                    row.Status.Text = FormatPartBadge(part);
                    row.Status.Modulate = part.FaultState switch
                    {
                        PartFaultState.Failed => UiTheme.Negative,
                        PartFaultState.Failing or PartFaultState.Patched => UiTheme.Accent,
                        _ => UiTheme.Muted,
                    };
                    break;
            }
        }
    }

    private static string FormatPartBadge(PartState part)
    {
        string fault = part.FaultState switch
        {
            PartFaultState.Failed => "Broken",
            PartFaultState.Failing => "Failing",
            PartFaultState.Worn => "Worn",
            PartFaultState.Patched => "Patched",
            _ => "OK",
        };
        string qual = part.QualityTier switch
        {
            PartQualityTier.Upgraded => "upgraded",
            PartQualityTier.BudgetAftermarket => "cheap part",
            PartQualityTier.Salvage => "used part",
            _ => string.Empty,
        };
        return string.IsNullOrEmpty(qual) ? fault : $"{fault}, {qual}";
    }

    private static string ConditionWord(int condition) => condition switch
    {
        >= 85 => "excellent",
        >= 70 => "good",
        >= 50 => "fair",
        >= 30 => "rough",
        _ => "poor",
    };
}
