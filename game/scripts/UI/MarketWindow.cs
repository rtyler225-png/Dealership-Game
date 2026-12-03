using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Parts;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Moving Market & Parts Supply (M): switches between Vehicle Segments (macro rates, 18-segment live wholesale
/// vs printed book, and Market Wire news) and Parts &amp; Supply (10 category price indexes, lead times,
/// supply shocks, and Parts Room inventory stocking).
/// </summary>
public partial class MarketWindow : HudWindow
{
    private GameSession _session = null!;
    private Button _segmentsTabBtn = null!;
    private Button _partsTabBtn = null!;
    private VBoxContainer _segmentsView = null!;
    private VBoxContainer _partsView = null!;

    private Label _macroLabel = null!;
    private HBoxContainer _filterBar = null!;
    private VBoxContainer _segmentsBox = null!;
    private VBoxContainer _newsBox = null!;

    private Label _partsHeader = null!;
    private VBoxContainer _partsBox = null!;

    private bool _showPartsTab;
    private string _filter = "all";
    private string _signature = string.Empty;

    public void Bind(GameSession session)
    {
        _session = session;
        _showPartsTab = OS.GetCmdlineUserArgs().Contains("--parts-tab");
        BuildFrame("Market & Parts Supply", new Vector2(836, 0));

        _segmentsTabBtn = Ui.Button("Vehicle Segments", () => SwitchTab(parts: false), "Segment demand indexes, macro rates, and Market Wire news");
        _partsTabBtn = Ui.Button("Parts & Supply", () => SwitchTab(parts: true), "Replacement part category indexes, lead times, supply shocks, and Parts Room stock");
        Body.AddChild(Ui.Row(8, _segmentsTabBtn, _partsTabBtn));
        Body.AddChild(new HSeparator());

        // Tab 1: Vehicle Segments & Macro News
        _segmentsView = Ui.Column(8);
        _macroLabel = Ui.Label(string.Empty, Colors.White, 13);
        _macroLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _macroLabel.CustomMinimumSize = new Vector2(796, 0);
        _segmentsView.AddChild(_macroLabel);

        _filterBar = Ui.Row(6);
        foreach (var (id, label) in new[]
        {
            ("all", "All (18)"),
            ("sedan", "Sedans"),
            ("pickup", "Pickups"),
            ("hatchback", "Hatchbacks"),
            ("domestic", "Domestic"),
            ("import", "Import"),
        })
        {
            string filterId = id;
            var btn = Ui.Button(label, () =>
            {
                _filter = filterId;
                _signature = string.Empty;
            });
            btn.Name = filterId;
            _filterBar.AddChild(btn);
        }

        _segmentsView.AddChild(_filterBar);
        _segmentsView.AddChild(new HSeparator());

        var segScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(804, 270),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _segmentsBox = Ui.Column(4);
        _segmentsBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        segScroll.AddChild(_segmentsBox);
        _segmentsView.AddChild(segScroll);

        _segmentsView.AddChild(new HSeparator());
        _segmentsView.AddChild(Ui.Label("Market Wire & Macro News", UiTheme.Accent, 14));

        var newsScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(804, 120),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _newsBox = Ui.Column(6);
        _newsBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        newsScroll.AddChild(_newsBox);
        _segmentsView.AddChild(newsScroll);
        Body.AddChild(_segmentsView);

        // Tab 2: Parts Market & Inventory Room
        _partsView = Ui.Column(8);
        _partsHeader = Ui.Label(string.Empty, Colors.White, 13);
        _partsHeader.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _partsHeader.CustomMinimumSize = new Vector2(796, 0);
        _partsView.AddChild(_partsHeader);
        _partsView.AddChild(new HSeparator());

        var partsScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(804, 410),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _partsBox = Ui.Column(4);
        _partsBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        partsScroll.AddChild(_partsBox);
        _partsView.AddChild(partsScroll);
        Body.AddChild(_partsView);

        SwitchTab(_showPartsTab);
    }

    private void SwitchTab(bool parts)
    {
        _showPartsTab = parts;
        _segmentsView.Visible = !parts;
        _partsView.Visible = parts;
        _signature = string.Empty;
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var market = sim.Market;
        var parts = sim.PartsMarket;
        var cal = sim.Calendar;

        _segmentsTabBtn.Modulate = !_showPartsTab ? UiTheme.Accent : Colors.White;
        _partsTabBtn.Modulate = _showPartsTab ? UiTheme.Accent : Colors.White;

        int daysToBook = cal.DaysUntilNextBook(sim.Today);
        string frozenTag = sim.State.Rules.FreezeMarket ? "  ·  [FROZEN]" : string.Empty;
        _macroLabel.Text =
            $"{sim.Clock.CurrentDate.FormatCompact(cal.DaysPerMonth)}  ·  "
            + $"Prime {market.PrimeRate:P1}  ·  Gas {market.GasPriceIndex:0.00}x  ·  "
            + $"Confidence {market.ConsumerConfidence:0.00}x  ·  Tariffs {market.ImportTariffIndex:0.00}x  ·  "
            + $"Next printed book in {daysToBook}d{frozenTag}";

        int cap = PartsMarketState.PartsCapacity(sim);
        int used = parts.TotalStockUnits;
        int shockCount = parts.Categories.Values.Count(c => c.ActiveShockHeadline is not null);
        _partsHeader.Text =
            $"Parts Room inventory: {used}/{cap} kit slots"
            + (cap == 0 ? " (build an enclosed Parts Room with Parts Shelves in Build > Recon to stock ahead & skip order lead times)" : " (stocked kits skip OEM/shock waits)")
            + $"  ·  Active supply shocks: {shockCount}";

        foreach (var child in _filterBar.GetChildren().OfType<Button>())
        {
            child.Modulate = child.Name == _filter ? UiTheme.Accent : Colors.White;
        }

        string sig = $"{_showPartsTab}|{_filter}|{sim.Today}|{market.News.Count}|{parts.TotalStockUnits}|{cap}|{sim.State.Rules.FreezeMarket}";
        if (sig == _signature)
        {
            return;
        }

        _signature = sig;
        if (_showPartsTab)
        {
            RebuildParts(sim);
        }
        else
        {
            RebuildSegments(sim);
            RebuildNews(market);
        }
    }

    private void RebuildSegments(DealershipTycoon.Sim.Simulation sim)
    {
        ClearChildren(_segmentsBox);

        var grid = new GridContainer { Columns = 5 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 5);
        foreach (string header in new[] { "Segment", "Wholesale", "Book", "MoM", "Driver" })
        {
            grid.AddChild(Ui.Label(header, UiTheme.Muted, 13));
        }

        var defs = _session.Content.Segments
            .Where(s => _filter switch
            {
                "sedan" or "pickup" or "hatchback" => s.BodyType == _filter,
                "domestic" => s.OriginGroup == MarketOriginGroup.Domestic,
                "import" => s.OriginGroup == MarketOriginGroup.Import,
                _ => true,
            })
            .OrderBy(s => s.BodyType, StringComparer.Ordinal)
            .ThenBy(s => s.PriceTier)
            .ThenBy(s => s.OriginGroup);

        foreach (var def in defs)
        {
            var st = sim.Market.FindSegment(def.Id);
            double ws = st?.WholesaleIndex ?? 1.0;
            double book = st?.PublishedBookIndex ?? 1.0;
            double prev = st?.PreviousBookIndex ?? 1.0;
            double mom = prev > 0 ? (book - prev) / prev : 0.0;
            string driver = st?.DriverSummary ?? "Balanced demand";

            var nameLbl = Ui.Label(def.Name, Colors.White, 13);
            nameLbl.CustomMinimumSize = new Vector2(240, 0);

            var wsLbl = Ui.Label($"{ws:0.00}x", ws >= 1.02 ? UiTheme.Positive : ws <= 0.98 ? UiTheme.Negative : Colors.White, 13);
            wsLbl.CustomMinimumSize = new Vector2(76, 0);

            var bookLbl = Ui.Label($"{book:0.00}x", book >= 1.02 ? UiTheme.Positive : book <= 0.98 ? UiTheme.Negative : Colors.White, 13);
            bookLbl.CustomMinimumSize = new Vector2(66, 0);

            string momText = Math.Abs(mom) < 0.001 ? "0.0%" : $"{(mom >= 0 ? "+" : "")}{mom:P1}";
            var momLbl = Ui.Label(momText, mom >= 0.005 ? UiTheme.Positive : mom <= -0.005 ? UiTheme.Negative : UiTheme.Muted, 13);
            momLbl.CustomMinimumSize = new Vector2(66, 0);

            var drvLbl = Ui.Label(driver, UiTheme.Muted, 13);
            drvLbl.CustomMinimumSize = new Vector2(245, 0);

            grid.AddChild(nameLbl);
            grid.AddChild(wsLbl);
            grid.AddChild(bookLbl);
            grid.AddChild(momLbl);
            grid.AddChild(drvLbl);
        }

        _segmentsBox.AddChild(grid);
    }

    private void RebuildParts(DealershipTycoon.Sim.Simulation sim)
    {
        ClearChildren(_partsBox);

        var grid = new GridContainer { Columns = 6 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 6);
        foreach (string header in new[] { "Part Category", "Price", "Lead", "Stock", "Supply Status", "Order Kit" })
        {
            grid.AddChild(Ui.Label(header, UiTheme.Muted, 13));
        }

        int cap = PartsMarketState.PartsCapacity(sim);
        int used = sim.PartsMarket.TotalStockUnits;
        foreach (var def in _session.Content.PartCategories.OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            var st = sim.PartsMarket.FindCategory(def.Id);
            double priceIdx = st?.PriceIndex ?? 1.0;
            int lead = st?.LeadDays ?? def.BaseLeadDays;
            int stocked = sim.PartsMarket.StockCount(def.Id);
            string status = st?.ActiveShockHeadline is { } shock
                ? $"SHOCK ({Math.Max(1, st.ShockEndsDay - sim.Today)}d left): {shock}"
                : "Normal regional supply";

            var nameLbl = Ui.Label(def.Name, Colors.White, 13);
            nameLbl.CustomMinimumSize = new Vector2(215, 0);

            var priceLbl = Ui.Label($"{priceIdx:0.00}x", priceIdx >= 1.10 ? UiTheme.Negative : priceIdx <= 0.94 ? UiTheme.Positive : Colors.White, 13);
            priceLbl.CustomMinimumSize = new Vector2(56, 0);

            var leadLbl = Ui.Label(lead == 0 ? "Same day" : $"{lead}d", lead > 0 ? UiTheme.Accent : UiTheme.Positive, 13);
            leadLbl.CustomMinimumSize = new Vector2(68, 0);

            var stockLbl = Ui.Label($"{stocked}", stocked > 0 ? UiTheme.Positive : UiTheme.Muted, 13);
            stockLbl.CustomMinimumSize = new Vector2(46, 0);

            var statusLbl = Ui.Label(status, st?.ActiveShockHeadline is not null ? UiTheme.Negative : UiTheme.Muted, 12);
            statusLbl.CustomMinimumSize = new Vector2(240, 0);
            statusLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;

            string catId = def.Id;
            long unitCost = (long)Math.Round(def.StockUnitCost * priceIdx);
            var buyOne = Ui.Button($"+1 ({Ui.Money(unitCost)})", () => _session.Issue(new BuyPartsStockCommand(catId, 1)),
                $"Stock 1 {def.Name} kit in your Parts Room");
            var buyFive = Ui.Button("+5", () => _session.Issue(new BuyPartsStockCommand(catId, 5)),
                $"Stock 5 {def.Name} kits ({Ui.Money(unitCost * 5)})");
            bool full = cap <= 0 || used >= cap;
            buyOne.Disabled = full;
            buyFive.Disabled = cap <= 0 || used + 5 > cap;

            grid.AddChild(nameLbl);
            grid.AddChild(priceLbl);
            grid.AddChild(leadLbl);
            grid.AddChild(stockLbl);
            grid.AddChild(statusLbl);
            grid.AddChild(Ui.Row(4, buyOne, buyFive));
        }

        _partsBox.AddChild(grid);
    }

    private void RebuildNews(MarketState market)
    {
        ClearChildren(_newsBox);
        if (market.News.Count == 0)
        {
            _newsBox.AddChild(Ui.Label("No market bulletins published yet.", UiTheme.Muted, 13));
            return;
        }

        foreach (var item in market.News)
        {
            var stamp = new DealershipTycoon.Sim.Core.GameDate(item.Year, item.Month, 1).FormatMonthYear();
            var lbl = Ui.Label($"[{stamp} · {item.Category}] {item.Headline} — {item.Summary}", Colors.White, 13);
            lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            lbl.CustomMinimumSize = new Vector2(760, 0);
            _newsBox.AddChild(lbl);
        }
    }

    private static void ClearChildren(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
