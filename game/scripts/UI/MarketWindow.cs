using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Market;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Moving Market & Macro News (M): macro rates (prime, gas, confidence, tariffs), 18-segment demand index
/// table showing live wholesale vs monthly printed book and 1-line drivers, plus the historical news feed.
/// </summary>
public partial class MarketWindow : HudWindow
{
    private GameSession _session = null!;
    private Label _macroLabel = null!;
    private HBoxContainer _filterBar = null!;
    private VBoxContainer _segmentsBox = null!;
    private VBoxContainer _newsBox = null!;

    private string _filter = "all";
    private string _signature = string.Empty;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Market & Economy", new Vector2(820, 0));

        _macroLabel = Ui.Label(string.Empty, Colors.White, 13);
        _macroLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _macroLabel.CustomMinimumSize = new Vector2(780, 0);
        Body.AddChild(_macroLabel);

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

        Body.AddChild(_filterBar);
        Body.AddChild(new HSeparator());

        var segScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(788, 280),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _segmentsBox = Ui.Column(4);
        _segmentsBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        segScroll.AddChild(_segmentsBox);
        Body.AddChild(segScroll);

        Body.AddChild(new HSeparator());
        Body.AddChild(Ui.Label("Market Wire & Macro News", UiTheme.Accent, 14));

        var newsScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(788, 125),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _newsBox = Ui.Column(6);
        _newsBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        newsScroll.AddChild(_newsBox);
        Body.AddChild(newsScroll);
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var market = sim.Market;
        var cal = sim.Calendar;
        int daysToBook = cal.DaysUntilNextBook(sim.Today);
        string frozenTag = sim.State.Rules.FreezeMarket ? "  ·  [FROZEN]" : string.Empty;
        _macroLabel.Text =
            $"{sim.Clock.CurrentDate.FormatCompact(cal.DaysPerMonth)}  ·  "
            + $"Prime {market.PrimeRate:P1}  ·  Gas {market.GasPriceIndex:0.00}x  ·  "
            + $"Confidence {market.ConsumerConfidence:0.00}x  ·  Tariffs {market.ImportTariffIndex:0.00}x  ·  "
            + $"Next printed book in {daysToBook}d{frozenTag}";

        foreach (var child in _filterBar.GetChildren().OfType<Button>())
        {
            child.Modulate = child.Name == _filter ? UiTheme.Accent : Colors.White;
        }

        string sig = $"{_filter}|{sim.Today}|{market.News.Count}|{sim.State.Rules.FreezeMarket}";
        if (sig == _signature)
        {
            return;
        }

        _signature = sig;
        RebuildSegments(sim);
        RebuildNews(market);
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
