using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Everything about one of your cars, summary first, in the order a player needs it: what it is, the one thing to do
/// with it now (with the buttons for it), the price and what you'd make, its known problems. The rest (health and
/// parts, where the money went, other ways to fix or sell it, specs) sits in sections that start closed. Shown by the
/// floating car card and by the Cars window's details side.
/// </summary>
public partial class CarDetails : VBoxContainer
{
    public const float Width = 360;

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
    private sealed record SpecialistRow(Button Send, Label Quote, Label Unavailable);

    private GameSession _session = null!;
    private string _source = null!;
    private Label _name = null!;
    private Label _subtitle = null!;
    private CarSideView _picture = null!;
    private Label _lotStatus = null!;

    // The next step and its buttons.
    private PanelContainer _callout = null!;
    private StyleBoxFlat _calloutStyle = null!;
    private Label _nextStep = null!;
    private Label _shopNote = null!;
    private Button _arbitrate = null!;
    private Button _withdrawAuction = null!;
    private Button _approve = null!;
    private Button _openShop = null!;
    private Button _leaveLine = null!;
    private Button _skip = null!;
    private HFlowContainer _calloutButtons = null!;
    private Button _recon = null!;
    private Button _jumpStart = null!;
    private Button _sale = null!;
    private Button _inspect = null!, _parts = null!;
    /// <summary>The car the price box is showing, so a typed price never lands on another one.</summary>
    private int _priceCar;

    // Price.
    private SpinBox _sticker = null!;
    private CheckBox _skipMarkdowns = null!;
    private CheckBox _skipDealerSale = null!;
    private Label _dealerComparison = null!;
    private Label _automation = null!;
    private Control _nudges = null!;
    private Control _guideRow = null!;
    private Button _asIs = null!, _warranty = null!;
    private Label _guideNote = null!;
    private Button _tell = null!, _quiet = null!;
    private Control _discloseRow = null!;
    private Label _discloseNote = null!;
    private Dictionary<string, Label> _summary = null!;
    private Label _issues = null!;

    // Sections.
    private readonly Dictionary<VehicleSystem, SystemRow> _systemRows = [];
    private Label _systemsNote = null!;
    private VBoxContainer _partsBody = null!;
    private readonly List<PartRow> _partRows = [];
    private Dictionary<string, Label> _money = null!;
    private Label _roiSummary = null!;
    private readonly Dictionary<string, SpecialistRow> _specialists = [];
    private Button _auctionReserve = null!;
    private Button _auctionNoReserve = null!;
    private Label _specs = null!;
    private Label _orphanBadge = null!;
    private Dictionary<string, Label> _facts = null!;
    private Label _historyNotes = null!;

    /// <summary>The car shown. Its buttons act on this car.</summary>
    public int CarId { get; set; }

    /// <summary>Optional handler supplied by <see cref="CarCard"/> to open the inline Window Sheet tab directly.</summary>
    public Action<int>? OpenWindowSheetRequested { get; set; }

    /// <summary>The car's name, for a window title.</summary>
    public string Title { get; private set; } = string.Empty;

    public void Bind(GameSession session, bool showName)
    {
        _session = session;
        _source = showName ? "inventory" : "car";
        AddThemeConstantOverride("separation", 6);
        bool allOpen = OS.GetCmdlineUserArgs().Contains("--card-more");

        // ---- What it is. ----
        _name = Ui.Text(string.Empty, Width - 10, UiTheme.Accent, 18);
        _name.Visible = showName;
        AddChild(_name);
        _subtitle = Ui.Text(string.Empty, Width, UiTheme.Muted, 14);
        AddChild(_subtitle);
        _picture = new CarSideView { CustomMinimumSize = new Vector2(showName ? 0 : Width - 20, 84) };
        Ui.OnDoubleClick(_picture, _ => _session.LocateCar(CarId));
        AddChild(_picture);
        _lotStatus = Ui.Text(string.Empty, Width, UiTheme.Negative, 13);
        AddChild(_lotStatus);

        // ---- What to do with it now. ----
        _nextStep = Ui.Text(string.Empty, Width - 30, null, 14);
        _arbitrate = UiTheme.Primary(Ui.Button("Return it", () => _session.Issue(new FileArbitrationCommand(CarId))));
        _withdrawAuction = Ui.Button("Take back from auction", () => _session.Issue(new WithdrawConsignmentCommand(CarId)),
            "Bring this car back from the auction before the sale");
        _approve = UiTheme.Primary(Ui.Button("Approve repairs", () => _session.Issue(new ApproveReconPlanCommand(CarId)),
            "Pay for the repairs and let the mechanic finish"));
        _openShop = Ui.Button("Choose repairs", () => CarActions.OpenRepairs(_session, CarId, _source),
            "Open Repairs and pick which work to do, part by part");
        _leaveLine = Ui.Button("Take out of line", () => _session.Issue(new PullCarsFromRepairLineCommand([CarId])),
            "No mechanic has started on it yet. This cancels the repair; the car stays as it is.");
        _skip = Ui.Button("Skip repairs", () => _session.Issue(new SkipRepairsOnCarsCommand([CarId])),
            "Drop the rest of the repair plan. The car can be sold as it is.");
        _calloutButtons = Ui.WrappingRow(6, _arbitrate, _withdrawAuction, _approve, _openShop, _leaveLine, _skip);
        _callout = Ui.Callout(Ui.Column(6, _nextStep, _calloutButtons), UiTheme.Accent);
        _calloutStyle = (StyleBoxFlat)_callout.GetThemeStylebox("panel");
        AddChild(_callout);

        _recon = UiTheme.Primary(Ui.Button("Fix it up", () => SendForRepairs(false)));
        _jumpStart = Ui.Button("Jump-start", () => _session.Issue(new JumpStartCarCommand(CarId)),
            "Jump-start the dead battery so customers can test drive it");
        var actions = Ui.ActionsButton(position => CarActions.OpenMenu(_session, position, CarId, [CarId],
            () => GetParentHudWindow()?.Close(), showDetailsLink: false, source: _source));
        _sale = Ui.Button("Take off sale", () =>
        {
            if (_session.Sim.FindCar(CarId) is not { } car) return;
            _session.Issue(_session.Sim.CanPutOnSale(car) ? new PutCarOnSaleCommand(CarId) : new TakeCarOffSaleCommand(CarId));
        });
        AddChild(Ui.WrappingRow(6, _recon, _jumpStart, _sale, actions));
        _shopNote = Ui.Text(string.Empty, Width, UiTheme.Muted, 13);
        AddChild(_shopNote);
        _inspect = Ui.Button("Full inspection", () => SendForRepairs(true),
            "The mechanic takes the car apart and measures every part exactly. Finds what an ordinary look misses.");
        _parts = Ui.Button("Choose parts to replace", () =>
        {
            CarActions.ChooseParts(_session, CarId, _source);
            Refresh();
        }, "Lists what your shop noted, with prices. The car is off sale until you approve or skip the list.");
        AddChild(Ui.WrappingRow(6, _inspect, _parts));
        AddChild(new HSeparator());

        // ---- Price and profit. ----
        _sticker = Ui.MoneyBox(1, 1_000_000_000, 100);
        _sticker.CustomMinimumSize = new Vector2(150, 0);
        _sticker.GetLineEdit().AddThemeFontSizeOverride("font_size", 20);
        _sticker.GetLineEdit().TooltipText = "Type a price and press Enter";
        _sticker.ValueChanged += value =>
        {
            if (_session.Sim.FindCar(_priceCar) is { } car && car.StickerPrice != (long)value)
            {
                _session.Issue(new SetStickerPriceCommand(car.Id, (long)value));
                _session.Sim.ProcessCommands();
            }
        };
        VisibilityChanged += () =>
        {
            if (!IsVisibleInTree() && _sticker.GetLineEdit().HasFocus())
            {
                _sticker.Apply();
                _sticker.GetLineEdit().ReleaseFocus();
            }
        };
        AddChild(Ui.WrappingRow(10, Ui.Term("Asking price"), _sticker));
        _skipMarkdowns = new CheckBox
        {
            Text = "Skip automatic price cuts",
            TooltipText = "Keep this car out of scheduled markdowns. Staff still follow the store's negotiation limits.",
        };
        _skipMarkdowns.Toggled += skip =>
        {
            _session.Issue(new SetSkipMarkdownsCommand(_priceCar, skip));
            _session.Sim.ProcessCommands();
        };
        AddChild(_skipMarkdowns);
        _dealerComparison = Ui.Text("", Width - 10, UiTheme.Muted, 13);
        AddChild(_dealerComparison);
        _skipDealerSale = new CheckBox
        {
            Text = "Exclude from automatic dealer sales",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            TooltipText = "Keep this car even if it meets the dealer sale criteria. Manual sales and price cuts are separate.",
        };
        _skipDealerSale.Toggled += skip =>
        {
            _session.Issue(new SetSkipAutoWholesaleCommand(_priceCar, skip));
            _session.Sim.ProcessCommands();
        };
        AddChild(_skipDealerSale);
        _automation = Ui.Text("", Width - 10, UiTheme.Muted, 13);
        AddChild(_automation);
        _nudges = Ui.WrappingRow(4,
            Ui.Button("-500", () => Nudge(-500), "Lower the asking price by $500"),
            Ui.Button("-100", () => Nudge(-100), "Lower the asking price by $100"),
            Ui.Button("+100", () => Nudge(100), "Raise the asking price by $100"),
            Ui.Button("+500", () => Nudge(500), "Raise the asking price by $500"),
            Ui.Button("Price at guide", SetToGuide, "Set the asking price to the guide price: a fair price most customers accept"));
        AddChild(_nudges);
        _asIs = Ui.Button("As Is", () => _session.Issue(new SetBuyersGuideCommand(CarId, BuyersGuide.AsIs)),
            "No warranty. Buyers only come back for problems nobody knew about, and your goodwill limit decides if you pay.");
        _warranty = Ui.Button("30-day warranty", () => _session.Issue(new SetBuyersGuideCommand(CarId, BuyersGuide.Warranty30)),
            $"Buyers may offer about {DealershipTycoon.Sim.Systems.Comebacks.WarrantyPremium:P0} of guide value more. "
            + $"Your asking price stays the same. You cover new problems for {DealershipTycoon.Sim.Systems.Comebacks.WindowDays} days, including worn parts.");
        _guideNote = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _guideRow = Ui.WrappingRow(6, Ui.Term("Buyers Guide"), _asIs, _warranty, _guideNote);
        AddChild(_guideRow);
        AddChild(Ui.Facts(out _summary, "Cost so far", "Guide price", "Profit at asking", "Staff minimum"));
        _summary["Staff minimum"].MouseFilter = MouseFilterEnum.Pass;

        AddChild(Ui.Label("Known problems", UiTheme.Muted, 13));
        _issues = Ui.Text(string.Empty, Width, null, 13);
        AddChild(_issues);
        _tell = Ui.Button("Tell buyers", () => _session.Issue(new SetDisclosureCommand(CarId, true)),
            "Buyers hear about the known problems and pay less for them. Nothing comes back on you.");
        _quiet = Ui.Button("Keep quiet", () => _session.Issue(new SetDisclosureCommand(CarId, false)),
            "Buyers pay as if the car were clean, unless a test drive gives it away. If it comes back, it costs you.");
        _discloseRow = Ui.WrappingRow(6, Ui.Label("Known problems:", UiTheme.Muted, 13), _tell, _quiet);
        _discloseNote = Ui.Text(string.Empty, Width - 10, UiTheme.Negative, 13);
        AddChild(_discloseRow);
        AddChild(_discloseNote);
        AddChild(new HSeparator());

        // ---- The rest, for players who want it. ----
        AddChild(Ui.Section("Health and parts", allOpen, out var health,
            "What your mechanic has found, system by system and part by part"));
        BuildHealth(health);

        AddChild(Ui.Section("Where the money went", allOpen, out var money, "What this car has cost you, and fix-or-sell numbers"));
        money.AddChild(Ui.Facts(out _money, "Paid", "Repairs", "Interest so far", "Car loan owed", "Guide when bought", "Dealer price"));
        _roiSummary = Ui.Text(string.Empty, Width - 10, UiTheme.Muted, 13);
        money.AddChild(_roiSummary);

        AddChild(Ui.Section("Specialists and auction", allOpen || OS.GetCmdlineUserArgs().Contains("--card-specialists"), out var other,
            "Outside specialists and auction options"));
        BuildOther(other);

        AddChild(Ui.Section("Details", allOpen, out var details, "Engine, who it suits, mileage, condition"));
        _specs = Ui.Text(string.Empty, Width - 10, UiTheme.Muted, 13);
        details.AddChild(_specs);
        _orphanBadge = Ui.Explain(Ui.Text("Maker went out of business: parts are scarce", Width - 10, UiTheme.Accent, 13),
            "Cars from defunct makers are worth less, and parts take longer to find.");
        details.AddChild(_orphanBadge);
        details.AddChild(Ui.Facts(out _facts, "VIN", "Suits", "Mileage", "Condition", "History", "Days on lot", "Where"));
        // Ownership, auction fees and location descriptions can be much wider than the details pane.
        Ui.WrapFactValues(_facts.Values.Concat(_money.Values).Concat(_summary.Values));
        _historyNotes = Ui.Text(string.Empty, Width - 10, UiTheme.Muted, 12);
        details.AddChild(_historyNotes);
        details.AddChild(Ui.WrappingRow(6,
            Ui.Button("Window sheet", () =>
            {
                if (OpenWindowSheetRequested is { } inlineOpen) inlineOpen(CarId);
                else _session.FollowLink(_source, "catalog", () => _session.ShowWikiPage("car:" + CarId), CarId);
            }, "Inspect the dealership sales window sheet and original factory Monroney sticker"),
            Ui.Button("View car & history in Wiki",
                () => _session.FollowLink(_source, "catalog", () => _session.ShowWikiPage("car:" + CarId), CarId))));
    }

    private void BuildHealth(VBoxContainer health)
    {
        var sysGrid = new GridContainer { Columns = 3 };
        sysGrid.AddThemeConstantOverride("h_separation", 8);
        sysGrid.AddThemeConstantOverride("v_separation", 4);
        foreach (var (sys, labelText) in SystemLabels)
        {
            var name = Ui.Label(labelText, null, 13);
            name.CustomMinimumSize = new Vector2(120, 0);
            var bar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 100,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(60, 12),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            var pct = Ui.Label("100%", null, 13);
            pct.CustomMinimumSize = new Vector2(56, 0);
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            sysGrid.AddChild(name);
            sysGrid.AddChild(bar);
            sysGrid.AddChild(pct);
            _systemRows[sys] = new SystemRow(bar, pct);
        }

        health.AddChild(sysGrid);
        _systemsNote = Ui.Text(string.Empty, Width - 10, UiTheme.Muted, 12);
        health.AddChild(_systemsNote);

        health.AddChild(Ui.Section("All 30 parts", false, out _partsBody, "Every part your mechanic has looked at"));
        var partGrid = new GridContainer { Columns = 3 };
        partGrid.AddThemeConstantOverride("h_separation", 6);
        partGrid.AddThemeConstantOverride("v_separation", 2);
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var n = Ui.Label(string.Empty, null, 12);
            n.CustomMinimumSize = new Vector2(108, 0);
            n.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            n.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var h = Ui.Label(string.Empty, null, 12);
            h.CustomMinimumSize = new Vector2(34, 0);
            var s = Ui.Label(string.Empty, UiTheme.Muted, 12);
            s.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            s.CustomMinimumSize = new Vector2(92, 0);
            partGrid.AddChild(n);
            partGrid.AddChild(h);
            partGrid.AddChild(s);
            _partRows.Add(new PartRow(n, h, s));
        }

        _partsBody.AddChild(Ui.Text("Fixing a car up checks every part. A \"~\" reading is the mechanic's estimate and can miss a hidden fault; "
            + "Full inspection measures every part exactly.", Width - 10, UiTheme.Muted, 12));
        _partsBody.AddChild(partGrid);
    }

    private void BuildOther(VBoxContainer other)
    {
        other.AddChild(Ui.Label("Send to an outside specialist", null, 14));
        other.AddChild(Ui.Text("Pay up front. The car leaves your lot and cannot be sold while away. The specialist fixes problems they find in their repair area. Nothing else gets checked, so problems elsewhere can still bring the buyer back.", Width - 10, UiTheme.Muted, 13));
        foreach (var (shopId, label, covers) in new[]
        {
            ("body_shop", "Send for body repairs", "Body, paint, interior and glass."),
            ("transmission_shop", "Send for transmission repairs", "Transmission repairs."),
            ("machine_shop", "Send for engine repairs", "Engine, cooling, fuel and ignition repairs."),
            ("alignment_tire_shop", "Send for tire & brake repairs", "Tires, suspension, steering and brakes."),
        })
        {
            string id = shopId;
            var btn = Ui.Button(label, () => _session.Issue(new SubletCarCommand(CarId, id)));
            btn.AddThemeFontSizeOverride("font_size", 13);
            btn.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            var quote = Ui.Text(string.Empty, Width - 10, null, 13);
            var unavailable = Ui.Text(string.Empty, Width - 10, UiTheme.Muted, 12);
            _specialists[shopId] = new SpecialistRow(btn, quote, unavailable);
            other.AddChild(Ui.Column(3,
                Ui.Text(covers, Width - 10, UiTheme.Muted, 13), quote, btn, unavailable));
            other.AddChild(new HSeparator());
        }

        _auctionReserve = Ui.Button("Auction it", () =>
            _session.Issue(new ConsignCarCommand(CarId, _session.Sim.FindCar(CarId) is { } c ? _session.Sim.Guide.AuctionWholesale(c) : 0)));
        _auctionNoReserve = Ui.Button("Auction, no minimum", () => _session.Issue(new ConsignCarCommand(CarId, 0)));
        foreach (var b in new[] { _auctionReserve, _auctionNoReserve })
        {
            b.AddThemeFontSizeOverride("font_size", 13);
        }

        other.AddChild(Ui.WrappingRow(6, _auctionReserve, _auctionNoReserve));
    }

    private Car? ShownCar => _session.Sim.FindCar(CarId);

    private HudWindow? GetParentHudWindow()
    {
        for (Node? parent = GetParent(); parent is not null; parent = parent.GetParent())
            if (parent is HudWindow window) return window;
        return null;
    }

    private void SendForRepairs(bool full)
    {
        CarActions.SendForRepairs(_session, CarId, full, _source);
        Refresh();
    }

    private void Nudge(long amount)
    {
        if (ShownCar is { } car)
        {
            _session.Issue(new SetStickerPriceCommand(car.Id, Math.Max(100, car.StickerPrice + amount)));
        }
    }

    private void SetToGuide() => CarActions.PriceAtGuide(_session, CarId);

    /// <summary>Updates everything shown. False if the car is gone (sold, returned).</summary>
    public bool Refresh()
    {
        if (ShownCar is not { } car)
        {
            Title = string.Empty;
            return false;
        }

        var sim = _session.Sim;
        var content = _session.Content;
        var model = sim.GetModelInfo(car.ModelId);
        string paint = content.PaintColors.TryGet(car.PaintId, out var p) ? p.Name : car.PaintId;
        string body = content.BodyTypes.TryGet(model.BodyType, out var b) ? b.Name : model.BodyType;
        int days = car.DaysInStock(sim.Today);
        bool aged = days >= content.Balance.Inventory.AgedCarDays;

        Title = sim.Describe(car);
        _name.Text = Title;
        string kindPrefix = car.IsServiceVehicle ? "Service tow truck (not for sale). " : car.IsFactoryNew ? "Factory-new. " : "Used car. ";
        _subtitle.Text = kindPrefix + $"{paint} {body.ToLowerInvariant()}  ·  {Ui.Miles(car.DisplayedMileage)}  ·  {ConditionWord(car.Condition)} shape  ·  "
                         + (days == 1 ? "1 day on the lot" : $"{days} days on the lot");
        _picture.Show(model.BodyType, p is not null ? Color.FromHtml(p.Hex) : Colors.Gray, car.IsServiceVehicle);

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
        _lotStatus.Text = string.Join(". ", statusNotes);

        long guide = sim.Guide.Retail(car);
        long wholesale = sim.Guide.Wholesale(car);
        RefreshPrice(car, guide);
        RefreshProblems(car, content);
        RefreshActions(sim, car);
        RefreshHealth(car, content);
        RefreshMoney(sim, car, guide, wholesale);
        RefreshOther(sim, car);
        RefreshDetails(sim, content, car, days, aged);
        return true;
    }

    private void RefreshPrice(Car car, long guide)
    {
        ShowPrice(car);
        bool service = car.IsServiceVehicle;
        _sticker.GetParent<Control>().Visible = !service;
        _skipMarkdowns.Visible = !service && !car.IsFactoryNew;
        _skipMarkdowns.SetPressedNoSignal(car.SkipMarkdowns);
        _skipDealerSale.Visible = !service && !car.IsFactoryNew;
        _skipDealerSale.SetPressedNoSignal(car.SkipAutoWholesale);
        _automation.Visible = _skipDealerSale.Visible;
        if (_automation.Visible)
        {
            var sim = _session.Sim;
            if (!sim.State.Rules.AutoWholesale.Enabled && !sim.State.Rules.Markdowns.Enabled
                && !car.SkipMarkdowns && !car.SkipAutoWholesale)
            {
                _automation.Text = "Overnight automation: off (configure in Policies → Selling).";
                _automation.Modulate = UiTheme.Muted;
            }
            else
            {
                var review = sim.ReviewStock(car);
                var sale = StockReviewText.Describe(sim, car, review.Dealer, dealer: true);
                var cut = StockReviewText.Describe(sim, car, review.Markdown, dealer: false);
                _automation.Text = $"Overnight rules (at current prices)\n{sale.Detail}\n{cut.Detail}";
                _automation.Modulate = sale.Scheduled || cut.Scheduled ? UiTheme.Accent : Colors.White;
            }
        }
        _asIs.Visible = _warranty.Visible = !service && !car.IsFactoryNew;
        _guideRow.Visible = !service;
        _asIs.Modulate = car.BuyersGuide == BuyersGuide.AsIs ? UiTheme.Accent : Colors.White;
        _warranty.Modulate = car.BuyersGuide == BuyersGuide.Warranty30 ? UiTheme.Accent : Colors.White;
        _guideNote.Text = car.IsFactoryNew ? "Maker's warranty" : string.Empty;
        long margin = car.StickerPrice - car.TotalInvested;
        double vsGuide = guide > 0 ? (car.StickerPrice - guide) * 100.0 / guide : 0;
        _summary["Cost so far"].Text = Ui.Money(car.TotalInvested);
        _summary["Guide price"].Text = service
            ? $"{Ui.Money(guide)} (dealer resale {Ui.Money(_session.Sim.Guide.Wholesale(car))})"
            : Ui.Money(guide) + (Math.Abs(vsGuide) < 2 ? "  (you're at guide)"
                : vsGuide > 0 ? $"  (you're {vsGuide:0}% above)" : $"  (you're {-vsGuide:0}% below)");
        _summary["Guide price"].Modulate = !service && vsGuide > 12 ? UiTheme.Accent : Colors.White;
        _summary["Profit at asking"].Text = service ? "Not for sale (service truck)" : Ui.SignedMoney(margin);
        _summary["Profit at asking"].Modulate = service ? UiTheme.Muted : margin >= 0 ? UiTheme.Positive : UiTheme.Negative;
        var floor = _session.Sim.StaffPriceFloor(car);
        var minimum = _summary["Staff minimum"];
        minimum.Text = service ? "—" : Ui.Money(floor);
        minimum.TooltipText = service ? "" : $"Staff can take up to {Ui.Money(car.StickerPrice - floor)} off asking, leaving {Ui.SignedMoney(floor - car.TotalInvested)} gross before trade allowance. Your offers and store loans are separate.";
    }

    private void ShowPrice(Car car)
    {
        var typing = _sticker.GetLineEdit();
        if (car.Id != _priceCar)
        {
            // Letting go first sends anything half-typed to the car it was typed for.
            if (typing.HasFocus()) typing.ReleaseFocus();
            _priceCar = car.Id;
        }

        _sticker.Editable = car.Status != CarStatus.Consigned;
        if (!typing.HasFocus()) _sticker.SetValueNoSignal(car.StickerPrice);
    }

    private void RefreshProblems(Car car, ContentDatabase content)
    {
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

        var sim = _session.Sim;
        long knownCost = sim.Guide.KnownRepairCost(car);
        _discloseRow.Visible = !car.IsServiceVehicle && (knownCost > 0 || !car.DiscloseProblems);
        _tell.Modulate = car.DiscloseProblems ? UiTheme.Accent : Colors.White;
        _quiet.Modulate = car.DiscloseProblems ? Colors.White : UiTheme.Accent;
        _discloseNote.Visible = !car.IsServiceVehicle && !car.DiscloseProblems;
        if (!car.DiscloseProblems)
        {
            long extra = sim.Guide.BuyerValue(car) - sim.Guide.Retail(car);
            _discloseNote.Text = $"Kept quiet: buyers think it's worth {Ui.Money(sim.Guide.BuyerValue(car))} ({Ui.SignedMoney(extra)}). "
                + "A test drive can give it away. If it comes back after the sale you pay the repair and the buyer's costs, "
                + "your reputation suffers, and the buyer may complain to the state: fines, and a week's licence suspension "
                + $"at {DealershipTycoon.Sim.Systems.Comebacks.ComplaintsForSuspension} complaints in a year.";
        }
    }

    private void RefreshActions(Simulation sim, Car car)
    {
        var advice = Advise(sim, _session.Content, car);
        _nextStep.Text = advice.Text;
        _calloutStyle.BorderColor = advice.Color;

        // Buttons that belong to the advice live inside the callout.
        string? arbitrable = sim.ArbitrableDefect(car);
        _arbitrate.Visible = arbitrable is not null;
        if (arbitrable is not null)
        {
            _arbitrate.Text = "Return it to the auction";
            _arbitrate.TooltipText = $"The auction has to take it back and refund the {Ui.Money(car.PurchaseCost)} you bid. "
                + $"You pay a {Ui.Money(_session.Content.Balance.Auction.ArbitrationFee)} fee and don't get back the buyer's fee, "
                + $"interest or repairs. Open until day {car.ArbitrationUntilDay + 1}.";
        }

        _withdrawAuction.Visible = car.Status == CarStatus.Consigned;
        bool awaitingApproval = car.ActiveReconPlan is { AwaitingApproval: true };
        if (awaitingApproval && RepairBatchQuote.For(sim, car.Id) is { } pending)
            _nextStep.Text += $"\nEstimated cost {Ui.Money(pending.Estimate)} including cleaning · Repair advantage {Ui.SignedMoney(pending.Advantage)}.";
        _approve.Visible = awaitingApproval && arbitrable is null;
        bool inRepair = car.Status == CarStatus.InRecon || sim.IsAwaitingRepair(car);
        _openShop.Visible = inRepair;
        _openShop.Text = awaitingApproval ? "Choose repairs" : "View repair progress";
        _leaveLine.Visible = sim.CanPullFromRepairLine(car);
        _skip.Visible = sim.CanSkipRepairs(car);
        _calloutButtons.Visible = _arbitrate.Visible || _withdrawAuction.Visible || _approve.Visible || _openShop.Visible || _leaveLine.Visible || _skip.Visible;

        // The main buttons: only the ones that can apply to this car right now; the rest are hidden, not greyed.
        bool consigned = car.Status == CarStatus.Consigned;
        bool parked = car.Status is CarStatus.OnStall or CarStatus.AwaitingStall;
        _recon.Visible = CarActions.CanQueueRepairs(sim, car);
        bool canPick = sim.CanPlanRepairs(car);
        _parts.Visible = canPick;
        _inspect.Visible = !_recon.Visible && sim.CanRecon && car.ShopChecked == ShopCheck.Standard
            && CarActions.CanQueueRepairs(sim, car, full: true);
        _shopNote.Visible = !inRepair && car.ShopChecked != ShopCheck.None;
        _shopNote.Text = (car.ShopChecked == ShopCheck.Full ? "Your shop gave it a full inspection." : "Your shop has been over it.")
            + (sim.ShopCouldHelp(car) ? " There's still something it could look at."
                : canPick ? " Nothing it knows of is broken, but some parts are worn."
                : " Nothing known is left to fix.")
            + (_inspect.Visible ? " A full inspection can find what a first look missed." : string.Empty);
        string? busy = sim.IsBeingBought(car.Id) ? "A shopper is in the middle of buying it." : null;
        Ui.Allow(_recon, sim.CanRecon ? busy : "You need a repair shop first: build a room with a lift and a toolbox, and hire a mechanic.",
            Glossary.Explain("Fix it up")!);
        Ui.Allow(_inspect, busy, "The mechanic takes the car apart and measures every part exactly. Finds what an ordinary look misses.");
        _jumpStart.Visible = car.BatteryFlat && parked;
        bool putBack = sim.CanPutOnSale(car);
        _sale.Visible = !car.IsServiceVehicle && (putBack || sim.CanTakeOffSale(car));
        _sale.Text = putBack ? "Put back on sale" : "Take off sale";
        _sale.TooltipText = putBack
            ? "Shoppers can buy it again. A porter moves it to a For sale space if one is free."
            : "Nobody can buy it until you put it back. A porter moves it to an Off sale space if one is free.";
        _nudges.Visible = !consigned && !car.IsServiceVehicle;
    }

    private void RefreshMoney(Simulation sim, Car car, long guide, long wholesale)
    {
        long atPurchase = car.BookValueAtPurchase > 0 ? car.BookValueAtPurchase : guide;
        long bookDelta = guide - atPurchase;
        _money["Paid"].Text = car.AuctionBuyerFee > 0
            ? $"{Ui.Money(car.PurchaseCost + car.AuctionBuyerFee)} (includes {Ui.Money(car.AuctionBuyerFee)} auction fee)"
            : Ui.Money(car.PurchaseCost);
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
        _dealerComparison.Visible = !car.IsServiceVehicle && !car.IsFactoryNew;
        if (_dealerComparison.Visible)
        {
            var bill = sim.NextWeekCarLoan(car);
            _dealerComparison.Text = $"Dealer offer {Ui.Money(wholesale)} · gross {Ui.SignedMoney(wholesale - car.TotalInvested)} · cash after payoff {Ui.SignedMoney(wholesale - car.FloorplanOwed)}. "
                + $"Hold 7 days at current rates · {Ui.Money(bill.Interest)} interest"
                + (sim.UpcomingPaydownDay(car) is int day ? $" and {Ui.Money(bill.Paydown)} principal due {sim.Calendar.DateOf(day).FormatCompact(sim.Calendar.DaysPerMonth)}." : ".");
        }

        var roi = sim.Guide.EstimateReconRoi(sim, car);
        _roiSummary.Text = $"Repairs and cleaning cost about {Ui.Money(roi.EstReconCost)}"
            + (roi.EstLeadDays > 0 ? $", with {Days(roi.EstLeadDays)} for parts" : string.Empty)
            + $". Estimated profit at guide if repaired: {Ui.SignedMoney(roi.ProjectedRetailProfit)}. "
            + $"Without repairs: {Ui.SignedMoney(roi.UnrepairedRetailProfit)}. "
            + $"Dealer sale today: {Ui.SignedMoney(roi.ImmediateWholesaleProfit)}. "
            + "Inspection can uncover more repairs. Customer sales may take time, and comebacks can cost extra.";
        _roiSummary.Modulate = roi.RecommendRecon ? UiTheme.Positive : UiTheme.Accent;
    }

    private void RefreshOther(Simulation sim, Car car)
    {
        bool parked = car.Status is CarStatus.OnStall or CarStatus.AwaitingStall;
        string? notHere = parked ? null : "Only for a car that's parked on your lot.";
        foreach (var (shopId, row) in _specialists)
        {
            long est = SubletCarCommand.EstimateSubletCost(sim, car, shopId);
            bool canSend = car.Status is CarStatus.OnStall or CarStatus.AwaitingStall or CarStatus.InRecon;
            int days = SubletCarCommand.SubletDays(shopId);
            string? whyNot = !canSend ? "Wait until the car is on your lot or in your repair shop."
                : est <= 0 ? "This specialist needs a known problem in their area to quote a repair."
                : !sim.CanAfford(est) ? $"You need {Ui.Money(est)} cash to pay up front."
                : null;
            row.Quote.Text = est > 0
                ? $"Pay {Ui.Money(est)} now. Back in {days} days."
                : $"No repair quote yet. Takes {days} days when sent.";
            row.Unavailable.Text = whyNot ?? string.Empty;
            row.Unavailable.Visible = whyNot is not null;
            Ui.Allow(row.Send, whyNot, $"Send this car away for {days} days and pay {Ui.Money(est)} up front.");
        }

        long reserve = sim.Guide.AuctionWholesale(car);
        int saleIn = Math.Max(1, sim.NextAuctionDay() - sim.Today);
        bool consigned = car.Status == CarStatus.Consigned;
        bool hideAuction = consigned || car.IsServiceVehicle;
        _auctionReserve.Text = $"Auction it (min {Ui.Money(reserve)})";
        _auctionReserve.Visible = !hideAuction;
        _auctionNoReserve.Visible = !hideAuction;
        Ui.Allow(_auctionReserve, notHere,
            $"Send it to the next auction (in {saleIn} day{(saleIn == 1 ? string.Empty : "s")}). Other dealers bid, usually a little more than a dealer would offer you today. "
            + $"If nobody bids {Ui.Money(reserve)} it comes back and you pay a {Ui.Money(_session.Content.Balance.Auction.NoSaleFee)} fee. "
            + $"If it sells, the auction keeps {Ui.Money(sim.SellerFeeFor(reserve))}.");
        Ui.Allow(_auctionNoReserve, notHere, "Sell to the highest bidder at the next auction, whatever it brings");
    }

    private void RefreshDetails(Simulation sim, ContentDatabase content, Car car, int days, bool aged)
    {
        var spec = !string.IsNullOrEmpty(car.ModelYearSpecId) ? sim.State.Catalog.FindSpec(car.ModelYearSpecId) : null;
        var maker = spec is not null ? sim.State.Catalog.FindManufacturer(spec.ManufacturerId) : null;
        var engine = spec is not null ? sim.State.Catalog.FindEngine(spec.EngineId) : null;
        var trans = spec is not null ? sim.State.Catalog.FindTransmission(spec.TransmissionId) : null;
        var chassis = spec is not null ? sim.State.Catalog.FindChassis(spec.ChassisId) : null;
        _specs.Visible = spec is not null && engine is not null && trans is not null && chassis is not null;
        if (_specs.Visible)
        {
            _specs.Text = $"{engine!.DisplacementL:0.0}L {engine.Layout}, {spec!.Horsepower} HP, {spec.CombinedMpg:0.0} MPG, {chassis!.Drivetrain}, {trans!.Name}"
                + (spec.Equipment.Count > 0
                    ? $". {(spec.TrimName.Length > 0 ? spec.TrimName + " trim" : "Base trim")}: "
                      + string.Join(", ", spec.Equipment.Select(e => content.Equipment.TryGet(e, out var def) ? def.Name.ToLowerInvariant() : e))
                    : string.Empty);
        }

        _orphanBadge.Visible = maker is { IsOrphan: true };

        string milesText = Ui.Miles(car.DisplayedMileage);
        if (car.ShowsRolloverCue(sim.Clock.CurrentDate.Year))
        {
            milesText += " (low for its age: wound back?)";
        }

        string segId = sim.Guide.SegmentIdFor(car);
        _facts["VIN"].Text = string.IsNullOrEmpty(car.Vin) ? "—" : car.Vin;
        _facts["Suits"].Text = content.Segments.TryGet(segId, out var segDef) ? $"{segDef.Name} buyers" : segId;
        _facts["Mileage"].Text = milesText;
        _facts["Condition"].Text = $"{car.Condition}/100  ({ConditionWord(car.Condition)})";
        _facts["History"].Text = car.IsServiceVehicle ? "Service tow truck"
            : car.IsFactoryNew ? "Factory-new · Clean title"
            : car.TitleHistory.Count > 0
                ? $"{car.TitleHistory.Count} prior owner{(car.TitleHistory.Count == 1 ? "" : "s")} · {car.TitleBrand} · last {car.TitleHistory[^1].OwnerName}"
                : car.TitleBrand;
        _facts["History"].Modulate = car.TitleBrand is "Rebuilt" or "Flood history" or "Salvage"
            ? UiTheme.Negative
            : car.TitleBrand != "Clean" ? UiTheme.Accent : Colors.White;
        _historyNotes.Visible = car.TitleHistory.Count > 0;
        if (_historyNotes.Visible)
        {
            _historyNotes.Text = string.Join("\n", car.TitleHistory.TakeLast(4).Select(t =>
            {
                string years = t.ToYear is { } to ? $"{t.FromYear}–{to}" : $"{t.FromYear}–now";
                string milesPart = t.MilesDriven > 0 ? $" · +{Ui.Miles(t.MilesDriven)}" : "";
                string detail = !string.IsNullOrEmpty(t.IncidentSummary) ? t.IncidentSummary : t.Event;
                return $"{years} · {t.OwnerName}{milesPart} · {detail}";
            }));
        }
        _facts["Days on lot"].Text = days == 1 ? "1 day" : $"{days} days";
        _facts["Days on lot"].Modulate = aged ? UiTheme.Negative : Colors.White;
        _facts["Where"].Text = WhereText(sim, car);
    }

    /// <summary>
    /// The one thing worth doing with this car right now: a short tag for the Cars list ("Fix it up", "Ready") and
    /// a plain sentence for the details.
    /// </summary>
    private static (string Tag, string Text, Color Color)? DescribeRepairWait(ReconStatus status)
    {
        if (ReconWindow.WaitExplanation(status.Stage) is not { } text) return null;
        bool needsSetup = status.Stage is ReconStage.NoBay or ReconStage.NoTech;
        return (ReconWindow.StepText(status), text, needsSetup ? UiTheme.Negative : UiTheme.Accent);
    }

    public static (string Tag, string Text, Color Color) Advise(Simulation sim, ContentDatabase content, Car car)
    {
        switch (car.Status)
        {
            case CarStatus.Consigned:
                return ("At auction", $"At the auction. It sells in {Days(Math.Max(1, sim.NextAuctionDay() - sim.Today))}"
                        + (car.AuctionReserve > 0 ? $" if someone bids at least {Ui.Money(car.AuctionReserve)}." : ", whatever it brings."), UiTheme.Muted);
            case CarStatus.Sublet:
                return ("At specialist", $"At a specialist shop. Back in {Days(Math.Max(1, car.SubletReturnDay - sim.Today))}.", UiTheme.Muted);
            case CarStatus.InRecon when car.ActiveReconPlan is { AwaitingApproval: true }:
                return ("Needs your OK", "Your mechanic needs your OK before spending more on repairs. It's off sale until the work is done or you skip it.", UiTheme.Accent);
            case CarStatus.InRecon when car.WaitingForPartsUntilDay > sim.Today:
                return ("Waiting for parts", $"In the repair shop, waiting {Days(car.WaitingForPartsUntilDay - sim.Today)} for parts.", UiTheme.Muted);
            case CarStatus.InRecon:
                var status = sim.ReconStatuses().FirstOrDefault(s => s.CarId == car.Id);
                return status is not null && DescribeRepairWait(status) is { } wait ? wait
                    : ("In the shop", "Your mechanic is inspecting, repairing or cleaning this car. Open Repairs to see progress.", UiTheme.Muted);
            case CarStatus.OnTestDrive:
                return ("Test drive", "A customer is out test driving it.", UiTheme.Positive);
            case CarStatus.Moving:
                return ("Moving", "Being moved.", UiTheme.Muted);
        }

        if (car.WaitingForPartsUntilDay > sim.Today)
        {
            return ("Waiting for parts", $"Off sale. Waiting {Days(car.WaitingForPartsUntilDay - sim.Today)} for ordered parts, then it goes back to the shop.", UiTheme.Muted);
        }

        if (sim.ArbitrableDefect(car) is { } returnable)
        {
            string name = content.Defects.TryGet(returnable, out var def) ? def.Name : returnable;
            return ("Can return it", $"The auction didn't mention its {name.ToLowerInvariant()}. You can still return it for a refund.", UiTheme.Accent);
        }

        if (car.ActiveReconPlan is { AwaitingApproval: true })
        {
            return ("Needs your OK", "Your mechanic needs your OK before spending more on repairs. It's off sale until the work is done or you skip it.", UiTheme.Accent);
        }

        if (sim.ReconStatuses().FirstOrDefault(s => s.CarId == car.Id) is { } inLine)
        {
            return DescribeRepairWait(inLine) ?? ("Queued for repair", "In line for the shop. Open Repairs to see progress.", UiTheme.Accent);
        }

        if (car.IsServiceVehicle)
        {
            if (car.Status is CarStatus.OnStall or CarStatus.AwaitingStall)
            {
                bool ready = sim.CanDispatchTowTruck(out string why);
                if (!ready)
                    return ("Tow truck down", $"Your tow truck cannot go out ({why}). Fix it up or jump-start it so repossessions stay same-day.", UiTheme.Negative);
                if (car.BatteryFlat)
                    return ("Dead battery", "The battery is dead. Jump-start the tow truck before dispatching it.", UiTheme.Negative);
                return ("Tow truck ready", "Service tow truck (not for sale). Dispatches same-day on repossessions for about $50 fuel.", UiTheme.Positive);
            }
        }

        if (car.Status == CarStatus.AwaitingStall)
        {
            return ("No space", "No free parking space on the lot, so customers can't see it. Build more spaces or sell a car.", UiTheme.Negative);
        }

        if (car.Status == CarStatus.OnStall && !sim.IsForSale(car))
        {
            return car.HeldForStandard
                ? ("Below standard", "It arrived below your standard for new arrivals, so it's off sale. Fix it up, or put it on sale as it is.", UiTheme.Accent)
                : car.HeldOffSale
                ? ("Off sale", "You took it off sale, so nobody can buy it. It still costs loan interest.", UiTheme.Muted)
                : sim.World.FindStall(car.StallId)!.Role == StallRole.OffSale
                ? (sim.Staff.Any(s => s.Role == "porter")
                    ? ("Overflow", "Parked in an Off sale space while For sale spaces are full. A porter will move it to For sale as soon as a spot opens.", UiTheme.Muted)
                    : ("Off sale", "It's parked in an Off sale space, so nobody can buy it. Put it on sale once a For sale space opens, or hire a porter to move overflow cars automatically.", UiTheme.Muted))
                : ("Not for sale here", $"Its space is marked \"{SpaceUse.Name(sim.World.FindStall(car.StallId)!.Role)}\", so nobody can buy it. Put it on sale, or take it off sale to keep it there.", UiTheme.Accent);
        }

        if (car.BatteryFlat)
        {
            return ("Dead battery", "The battery is dead. Jump-start it so customers can test drive it.", UiTheme.Negative);
        }

        long guide = sim.Guide.Retail(car);
        if (sim.Guide.KnownRepairCost(car) > 0)
        {
            var quote = sim.Guide.EstimateReconRoi(sim, car);
            if (!quote.RecommendRecon && quote.ImmediateWholesaleProfit >= quote.UnrepairedRetailProfit)
                return ("Sell to a dealer", $"The dealer offer of {Ui.Money(quote.ImmediateWholesaleValue)} looks better than waiting for a customer.", UiTheme.Accent);
            if (!quote.RecommendRecon)
                return ("Price as it is", $"Repairs may cost more than they add. Try the guide price of {Ui.Money(guide)} and tell buyers about the known problems.", UiTheme.Accent);
        }

        if (!car.ReconInspected && sim.CanRecon && sim.ShopCouldHelp(car))
        {
            return ("Fix it up", "A mechanic can find hidden problems and clean up the car. Check the estimated repair cost before sending it to the shop.", UiTheme.Accent);
        }

        if (sim.Guide.IsPricedHigh(car))
        {
            return ("Price too high", $"Priced well above the guide ({Ui.Money(guide)}). Most customers will walk. Try \"Price at guide\".", UiTheme.Accent);
        }

        int days = car.DaysInStock(sim.Today);
        if (days >= content.Balance.Inventory.AgedCarDays)
        {
            return ("Sitting too long", $"It's sat {days} days, and every day costs loan interest. Drop the price, or sell it to a dealer.", UiTheme.Negative);
        }

        return ("Ready to sell", "Ready to sell. Customers will come and look at it.", UiTheme.Positive);
    }

    private static string Days(int days) => days == 1 ? "1 day" : $"{days} days";

    private static string WhereText(Simulation sim, Car car) => car.Status switch
    {
        CarStatus.OnStall when sim.State.ReconQueue.Contains(car.Id) => "On the lot, in line for the shop",
        CarStatus.OnStall when !sim.IsForSale(car) => "On the lot, off sale",
        CarStatus.OnStall => "On the lot",
        CarStatus.AwaitingStall => "Waiting for a parking space",
        CarStatus.Moving => "Being moved",
        CarStatus.InRecon => "In the repair shop",
        CarStatus.OnTestDrive => "Out on a test drive",
        CarStatus.Sublet => $"At a specialist (back in {Days(Math.Max(1, car.SubletReturnDay - sim.Today))})",
        CarStatus.Consigned => $"At the auction (sells in {Days(Math.Max(1, sim.NextAuctionDay() - sim.Today))}"
                               + (car.AuctionReserve > 0 ? $", min {Ui.Money(car.AuctionReserve)})" : ", no minimum)"),
        _ => car.Status.ToString(),
    };

    private void RefreshHealth(Car car, ContentDatabase content)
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

        if (!_partsBody.IsVisibleInTree())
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
                case PartKnowledge.Checked:
                    row.Health.Text = $"~{part.CheckedHealth}%";
                    row.Health.Modulate = part.CheckedHealth >= 65 ? UiTheme.Positive : UiTheme.Accent;
                    (row.Status.Text, row.Status.Modulate) = (part.CheckedHealth >= 65 ? "Looks OK" : "Looks worn", UiTheme.Muted);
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

    public static string ConditionWord(int condition) => condition switch
    {
        >= 85 => "excellent",
        >= 70 => "good",
        >= 50 => "fair",
        >= 30 => "rough",
        _ => "poor",
    };
}
