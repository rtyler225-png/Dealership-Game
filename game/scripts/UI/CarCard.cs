using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Two-tier vehicle inspector card: Tier 1 summarizes 7 system bars, mechanical specs, odometer rollover
/// hints, lot status, observed symptoms, and pricing/actions; Tier 2 expands all 30 individual parts with
/// quality, fault state, and shop knowledge flags.
/// </summary>
public partial class CarCard : HudWindow
{
    private static readonly (VehicleSystem System, string Label)[] SystemLabels =
    [
        (VehicleSystem.EngineCore, "Engine Core"),
        (VehicleSystem.FuelIgnitionExhaust, "Fuel & Ignition"),
        (VehicleSystem.Cooling, "Cooling"),
        (VehicleSystem.TransmissionDrivetrain, "Trans & Drive"),
        (VehicleSystem.ChassisBrakesTires, "Chassis & Brakes"),
        (VehicleSystem.ElectricalHvac, "Electrical & HVAC"),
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
    private Dictionary<string, Label> _facts = null!;
    private Dictionary<string, Label> _money = null!;
    private readonly Dictionary<VehicleSystem, SystemRow> _systemRows = [];
    private Button _partsToggle = null!;
    private ScrollContainer _partsScroll = null!;
    private readonly List<PartRow> _partRows = [];
    private bool _partsExpanded;
    private Label _issues = null!;
    private PanelContainer _approvalBanner = null!;
    private Label _approvalLabel = null!;
    private Label _sticker = null!;
    private Label _margin = null!;
    private Label _roiSummary = null!;
    private Button _jumpStart = null!;
    private Button _recon = null!;
    private Button _deepTeardown = null!;
    private Button _wholesale = null!;
    private readonly Dictionary<string, Button> _subletButtons = [];
    private ScrollContainer _scroll = null!;
    private bool _scrollToBottom;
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
        Body.AddChild(scroll);

        var content = Ui.Column(6);
        content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(content);

        _subtitle = Ui.Label(string.Empty, UiTheme.Muted);
        content.AddChild(_subtitle);

        _specs = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _specs.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _specs.CustomMinimumSize = new Vector2(336, 0);
        content.AddChild(_specs);

        _orphanBadge = Ui.Label("Orphan brand — scarce parts (-16% book)", UiTheme.Accent, 13);
        _orphanBadge.Visible = false;
        content.AddChild(_orphanBadge);

        _picture = new CarSideView();
        content.AddChild(_picture);

        _lotStatus = Ui.Label(string.Empty, UiTheme.Negative, 13);
        _lotStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _lotStatus.Visible = false;
        content.AddChild(_lotStatus);

        content.AddChild(Ui.Facts(out _facts, "Segment", "Mileage", "Condition", "In stock", "Where"));
        content.AddChild(new HSeparator());

        // Tier 1: 7 systems.
        content.AddChild(Ui.Label("System health", UiTheme.Muted, 13));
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

        content.AddChild(sysGrid);

        // Tier 2: Expandable 30-part breakdown.
        _partsToggle = Ui.Button("Inspect 30 parts ▸", ToggleParts, "Expand or collapse all 30 individual vehicle components");
        content.AddChild(_partsToggle);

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
        content.AddChild(_partsScroll);
        content.AddChild(new HSeparator());

        content.AddChild(Ui.Facts(out _money, "Paid", "Interest so far", "Recon", "Total invested", "Floorplan owed", "Book at purchase", "Guide (retail)", "Wholesale offer"));
        content.AddChild(new HSeparator());

        content.AddChild(Ui.Label("Symptoms & known issues", UiTheme.Muted, 13));
        _issues = Ui.Label();
        _issues.AddThemeFontSizeOverride("font_size", 13);
        _issues.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _issues.CustomMinimumSize = new Vector2(336, 0);
        content.AddChild(_issues);

        _approvalBanner = new PanelContainer { Visible = false };
        var bannerStyle = UiTheme.Box(UiTheme.Raised, 8, 6);
        bannerStyle.BorderColor = UiTheme.Accent;
        bannerStyle.SetBorderWidthAll(1);
        _approvalBanner.AddThemeStyleboxOverride("panel", bannerStyle);
        _approvalLabel = Ui.Label(string.Empty, UiTheme.Accent, 13);
        _approvalLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _approvalBanner.AddChild(Ui.Column(4,
            _approvalLabel,
            Ui.Row(6,
                Ui.Button("Approve recon", () => _session.Issue(new ApproveReconPlanCommand(_session.SelectedCarId)), "Approve estimated recon cost and finish repairs"),
                Ui.Button("Open Recon (K)", () => _session.RequestWindow("recon"), "Customize part tiers in the Recon screen"))));
        content.AddChild(_approvalBanner);
        content.AddChild(new HSeparator());

        _sticker = Ui.Label(string.Empty, Colors.White, 22);
        _margin = Ui.Label(string.Empty, UiTheme.Muted, 13);
        content.AddChild(Ui.Row(10, Ui.Label("Sticker", UiTheme.Muted), _sticker));
        content.AddChild(Ui.Row(4,
            Ui.Button("-500", () => Nudge(-500)),
            Ui.Button("-100", () => Nudge(-100)),
            Ui.Button("+100", () => Nudge(100)),
            Ui.Button("+500", () => Nudge(500)),
            Ui.Button("At guide", SetToGuide, "Price at guide value")));
        content.AddChild(_margin);
        content.AddChild(Ui.Spacer(4));

        _jumpStart = Ui.Button("Jump-start", () => _session.Issue(new JumpStartCarCommand(_session.SelectedCarId)),
            "Jump-start the dead battery so customers can test drive it");
        _recon = Ui.Button("Send to recon", () => _session.Issue(new SendToReconCommand(_session.SelectedCarId, false)),
            "Tech diagnoses symptoms, runs policy repairs, and details the car");
        _deepTeardown = Ui.Button("Deep teardown", () => _session.Issue(new SendToReconCommand(_session.SelectedCarId, true)),
            "Slower +2h thorough lift teardown pushing diagnostic accuracy near 98%");
        _wholesale = Ui.Button("Wholesale", () => _session.Issue(new WholesaleCarCommand(_session.SelectedCarId)),
            "Sell to a wholesaler right now for cash");
        _roiSummary = Ui.Label(string.Empty, UiTheme.Muted, 12);
        _roiSummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _roiSummary.CustomMinimumSize = new Vector2(336, 0);
        content.AddChild(Ui.Row(6, _recon, _deepTeardown, _jumpStart));

        var subletRow = Ui.Row(4);
        subletRow.AddChild(Ui.Label("Sublet:", UiTheme.Muted, 12));
        foreach (var (shopId, label) in new[]
        {
            ("body_shop", "Body"),
            ("transmission_shop", "Trans"),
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

        content.AddChild(subletRow);
        content.AddChild(_roiSummary);
        content.AddChild(_wholesale);

        // Phase 4: sell it at the next auction (with or without a reserve), or arbitrate an auction purchase.
        _auctionReserve = Ui.Button("Auction it", () =>
            _session.Issue(new ConsignCarCommand(_session.SelectedCarId, _session.Sim.FindCar(_session.SelectedCarId) is { } c ? _session.Sim.Guide.AuctionWholesale(c) : 0)));
        _auctionNoReserve = Ui.Button("No reserve", () => _session.Issue(new ConsignCarCommand(_session.SelectedCarId, 0)),
            "Sell to the highest bidder at the next sale, whatever it brings");
        _withdraw = Ui.Button("Bring it back", () => _session.Issue(new WithdrawConsignmentCommand(_session.SelectedCarId)),
            "Pull the car out of the sale and back onto the lot");
        foreach (var b in new[] { _auctionReserve, _auctionNoReserve, _withdraw })
        {
            b.AddThemeFontSizeOverride("font_size", 13);
        }

        content.AddChild(Ui.Row(6, _auctionReserve, _auctionNoReserve, _withdraw));
        _arbitrate = UiTheme.Primary(Ui.Button("Arbitrate", () => _session.Issue(new FileArbitrationCommand(_session.SelectedCarId))));
        _arbitrate.AddThemeFontSizeOverride("font_size", 13);
        content.AddChild(_arbitrate);
    }

    private void ToggleParts()
    {
        _partsExpanded = !_partsExpanded;
        _partsScroll.Visible = _partsExpanded;
        _partsToggle.Text = _partsExpanded ? "Hide 30 parts ▾" : "Inspect 30 parts ▸";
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

        TitleLabel.Text = sim.Describe(car);
        _subtitle.Text = $"{paint} {body.ToLowerInvariant()}";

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

        // Lot status notes (flat battery / stall fluid drip).
        var statusNotes = new List<string>();
        if (car.BatteryFlat)
        {
            statusNotes.Add("Flat battery — won't start on test drive");
        }

        if (!string.IsNullOrEmpty(car.LotPuddleType))
        {
            statusNotes.Add($"Visible drip under car ({car.LotPuddleType})");
        }

        if (car.WaitingForPartsUntilDay > sim.Today)
        {
            statusNotes.Add($"Waiting on backordered parts ({car.WaitingForPartsUntilDay - sim.Today}d)");
        }

        if (car.Status == CarStatus.Sublet)
        {
            int eta = Math.Max(1, car.SubletReturnDay - sim.Today);
            statusNotes.Add($"At sublet shop ({car.SubletShopType?.Replace('_', ' ')}, back in {eta}d)");
        }

        _lotStatus.Visible = statusNotes.Count > 0;
        _lotStatus.Text = string.Join(" · ", statusNotes);

        int days = car.DaysInStock(sim.Today);
        bool aged = days >= content.Balance.Inventory.AgedCarDays;
        string milesText = Ui.Miles(car.DisplayedMileage);
        if (car.ShowsRolloverCue(sim.Clock.CurrentDate.Year))
        {
            milesText += " (5-digit rollover?)";
        }

        string segId = sim.Guide.SegmentIdFor(car);
        string segName = content.Segments.TryGet(segId, out var segDef) ? segDef.Name : segId;
        _facts["Segment"].Text = segName;
        _facts["Mileage"].Text = milesText;
        _facts["Condition"].Text = $"{car.Condition}/100  ({ConditionWord(car.Condition)})";
        _facts["In stock"].Text = days == 1 ? "1 day" : $"{days} days";
        _facts["In stock"].Modulate = aged ? UiTheme.Negative : Colors.White;
        _facts["Where"].Text = car.Status switch
        {
            CarStatus.OnStall => "On the lot",
            CarStatus.AwaitingStall => "Off-site: needs a free stall",
            CarStatus.Moving => "Being moved",
            CarStatus.InRecon => "In recon",
            CarStatus.OnTestDrive => "Out on a test drive",
            CarStatus.Sublet => $"At sublet shop (ETA {Math.Max(1, car.SubletReturnDay - sim.Today)}d)",
            CarStatus.Consigned => $"At the auction: sells in {Math.Max(1, sim.NextAuctionDay() - sim.Today)}d"
                                   + (car.AuctionReserve > 0 ? $" (reserve {Ui.Money(car.AuctionReserve)})" : " (no reserve)"),
            _ => car.Status.ToString(),
        };

        // Tier 1 bars (mechanical systems stay unknown until diagnosed/verified).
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
                bool suspected = car.HasSuspectedPartInSystem(sys, content);
                row.Bar.Value = 0;
                row.Bar.Modulate = suspected ? UiTheme.Accent : UiTheme.Muted;
                row.Pct.Text = suspected ? "Suspect" : "?";
                row.Pct.Modulate = suspected ? UiTheme.Accent : UiTheme.Muted;
            }
        }

        // Tier 2 list (only updated when visible; hides uninspected internal health/faults).
        if (_partsExpanded)
        {
            for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
            {
                var part = car.Parts[i];
                var partDef = content.VehicleParts[i];
                var row = _partRows[i];
                row.Name.Text = partDef.Name;
                if (part.Knowledge == PartKnowledge.Unknown)
                {
                    row.Health.Text = "?";
                    row.Health.Modulate = UiTheme.Muted;
                    row.Status.Text = "Uninspected";
                    row.Status.Modulate = UiTheme.Muted;
                }
                else if (part.Knowledge == PartKnowledge.Suspected)
                {
                    row.Health.Text = "~?";
                    row.Health.Modulate = UiTheme.Accent;
                    row.Status.Text = "Suspected";
                    row.Status.Modulate = UiTheme.Accent;
                }
                else if (part.Knowledge == PartKnowledge.Diagnosed)
                {
                    // The tech's diagnosis (possibly wrong). True health is only shown once verified or repaired.
                    row.Health.Text = "bad?";
                    row.Health.Modulate = UiTheme.Negative;
                    row.Status.Text = "Tech says replace";
                    row.Status.Modulate = UiTheme.Accent;
                }
                else
                {
                    row.Health.Text = $"{part.Health}%";
                    row.Health.Modulate = part.Health >= 65 ? UiTheme.Positive : part.Health >= 38 ? UiTheme.Accent : UiTheme.Negative;
                    row.Status.Text = FormatPartBadge(part);
                    row.Status.Modulate = part.FaultState switch
                    {
                        PartFaultState.Failed => UiTheme.Negative,
                        PartFaultState.Failing or PartFaultState.Patched => UiTheme.Accent,
                        _ => UiTheme.Muted,
                    };
                }
            }
        }

        long guide = sim.Guide.Retail(car);
        long wholesale = sim.Guide.Wholesale(car);
        long atPurchase = car.BookValueAtPurchase > 0 ? car.BookValueAtPurchase : guide;
        long bookDelta = guide - atPurchase;
        string bookTrend = bookDelta switch
        {
            > 0 => $"{Ui.Money(atPurchase)}  (▲ +{Ui.Money(bookDelta)})",
            < 0 => $"{Ui.Money(atPurchase)}  (▼ {Ui.SignedMoney(bookDelta)})",
            _ => Ui.Money(atPurchase),
        };
        _money["Paid"].Text = Ui.Money(car.PurchaseCost);
        _money["Interest so far"].Text = Ui.Money(car.InterestPaid);
        _money["Recon"].Text = Ui.Money(car.ReconSpent);
        _money["Total invested"].Text = Ui.Money(car.TotalInvested);
        _money["Floorplan owed"].Text = Ui.Money(car.FloorplanOwed);
        _money["Book at purchase"].Text = bookTrend;
        _money["Book at purchase"].Modulate = bookDelta >= 0 ? Colors.White : UiTheme.Negative;
        _money["Guide (retail)"].Text = Ui.Money(guide);
        _money["Wholesale offer"].Text = Ui.Money(wholesale);

        var lines = new List<string>();
        foreach (string symId in car.ObservedSymptoms)
        {
            string symName = content.Symptoms.TryGet(symId, out var symDef) ? symDef.Name : symId;
            lines.Add($"• {symName} (symptom)");
        }

        foreach (var d in car.KnownDefects)
        {
            string defLabel = content.Defects.TryGet(d.DefectId, out var def) ? $"{def.Name} (~{Ui.Money(def.RepairCost)})" : d.DefectId;
            lines.Add($"• {defLabel}");
        }

        _issues.Text = lines.Count == 0 ? "None observed yet" : string.Join("\n", lines);

        if (car.ActiveReconPlan is { AwaitingApproval: true } plan)
        {
            _approvalBanner.Visible = true;
            _approvalLabel.Text = $"Recon paused by cutoff: est. {Ui.Money(plan.EstimatedTotalCost)} -> +{Ui.Money(plan.ProjectedRetailGain)} guide";
        }
        else
        {
            _approvalBanner.Visible = false;
        }

        _sticker.Text = Ui.Money(car.StickerPrice);
        long margin = car.StickerPrice - car.TotalInvested;
        double vsGuide = guide > 0 ? (car.StickerPrice - guide) * 100.0 / guide : 0;
        _margin.Text = $"{Ui.SignedMoney(margin)} over invested  ·  {vsGuide:+0;-0;0}% vs guide";
        _margin.Modulate = margin >= 0 ? UiTheme.Positive : UiTheme.Negative;

        bool canQueue = car.Status is CarStatus.OnStall or CarStatus.AwaitingStall;
        _jumpStart.Visible = car.BatteryFlat;
        _jumpStart.Disabled = !canQueue;
        _recon.Disabled = !canQueue;
        _deepTeardown.Disabled = !canQueue;

        var roi = sim.Guide.EstimateReconRoi(sim, car);
        _roiSummary.Text =
            $"ROI: Fix {Ui.Money(roi.EstReconCost)} ({roi.EstLeadDays}d lead, {Ui.Money(roi.EstCarryInterest)} carry) -> "
            + $"{Ui.SignedMoney(roi.ProjectedRetailProfit)} retail vs {Ui.SignedMoney(roi.ImmediateWholesaleProfit)} wholesale "
            + $"[{(roi.RecommendRecon ? "Recon" : "Wholesale")}]";
        _roiSummary.Modulate = roi.RecommendRecon ? UiTheme.Positive : UiTheme.Accent;

        foreach (var (shopId, btn) in _subletButtons)
        {
            long est = SubletCarCommand.EstimateSubletCost(sim, car, shopId);
            btn.Disabled = !(car.Status is CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon) || est <= 0;
            btn.TooltipText = est > 0
                ? $"Send off-site (~{Ui.Money(est)}, {SubletCarCommand.SubletDays(shopId)} days). The shop fixes whatever it finds in its area."
                : "Nothing known to be wrong in this shop's area. Inspect the car first.";
        }

        if (_scrollToBottom)
        {
            _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;
        }

        _wholesale.Text = $"Wholesale for {Ui.Money(wholesale)}";
        _wholesale.Disabled = car.Status is CarStatus.OnTestDrive or CarStatus.Moving or CarStatus.Sublet or CarStatus.Consigned;

        bool consigned = car.Status == CarStatus.Consigned;
        bool canConsign = car.Status is CarStatus.OnStall or CarStatus.AwaitingStall;
        long reserve = sim.Guide.AuctionWholesale(car);
        int saleIn = Math.Max(1, sim.NextAuctionDay() - sim.Today);
        _auctionReserve.Text = $"Auction it (reserve {Ui.Money(reserve)})";
        _auctionReserve.TooltipText = $"Send it to the next sale (in {saleIn}d). Other dealers bid; if they don't reach "
            + $"{Ui.Money(reserve)} it's a no-sale ({Ui.Money(_session.Content.Balance.Auction.NoSaleFee)} fee) and it comes back. "
            + $"Seller's fee {Ui.Money(sim.SellerFeeFor(reserve))} at that price.";
        _auctionReserve.Visible = !consigned;
        _auctionNoReserve.Visible = !consigned;
        _auctionReserve.Disabled = !canConsign;
        _auctionNoReserve.Disabled = !canConsign;
        _withdraw.Visible = consigned;

        string? arbitrable = sim.ArbitrableDefect(car);
        _arbitrate.Visible = arbitrable is not null;
        if (arbitrable is not null)
        {
            string defectName = _session.Content.Defects.TryGet(arbitrable, out var arbDef) ? arbDef.Name : arbitrable;
            _arbitrate.Text = $"Arbitrate: \"{defectName}\" wasn't announced";
            _arbitrate.TooltipText = $"Send it back to the auction for a refund of the {Ui.Money(car.PurchaseCost)} hammer price. "
                + $"Costs {Ui.Money(_session.Content.Balance.Auction.ArbitrationFee)}; the buyer's fee, interest and any recon are lost. "
                + $"Open until day {car.ArbitrationUntilDay + 1}.";
        }
    }

    private static string FormatPartBadge(PartState part)
    {
        string fault = part.FaultState switch
        {
            PartFaultState.Failed => "FAIL",
            PartFaultState.Failing => "BAD",
            PartFaultState.Worn => "Worn",
            PartFaultState.Patched => "Patch",
            _ => "OK",
        };
        string qual = part.QualityTier switch
        {
            PartQualityTier.Upgraded => "★",
            PartQualityTier.BudgetAftermarket => "Bud",
            PartQualityTier.Salvage => "Slv",
            PartQualityTier.Oem => "OEM",
            _ => string.Empty,
        };
        string know = part.Knowledge switch
        {
            PartKnowledge.Verified => "Ver",
            PartKnowledge.Diagnosed => "Diag",
            PartKnowledge.Suspected => "?",
            _ => string.Empty,
        };
        return string.Join(' ', new[] { fault, qual, know }.Where(s => !string.IsNullOrEmpty(s)));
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
