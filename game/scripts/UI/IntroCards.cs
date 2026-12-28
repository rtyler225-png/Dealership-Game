using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// One-time cards that introduce a deeper system the first time it matters (the sim decides when, see
/// <see cref="Unlocks"/>). One card at a time; later ones wait their turn. Nothing pauses.
/// </summary>
public partial class IntroCards : PanelContainer
{
    private readonly Queue<string> _waiting = new();
    private GameSession _session = null!;
    private Label _title = null!, _body = null!;
    private Button _open = null!;
    private Action? _openAction;

    /// <summary>Is the Market screen available yet? (Parts stock lives in it, so a parts wait opens it too.)</summary>
    public static bool MarketOpen(DealershipTycoon.Sim.Simulation sim) =>
        sim.IsUnlocked(Unlocks.Market) || sim.IsUnlocked(Unlocks.PartsWaits);

    public void Bind(GameSession session)
    {
        _session = session;
        Visible = false;
        MouseFilter = MouseFilterEnum.Stop;
        var style = UiTheme.Box(UiTheme.PanelColor, 16, 12);
        style.BorderColor = UiTheme.Accent;
        style.BorderWidthTop = 3;
        AddThemeStyleboxOverride("panel", style);
        _title = Ui.Label("", UiTheme.Accent, 19);
        _body = Ui.Text("", 460, null, 15);
        _open = UiTheme.Primary(Ui.Button("Open", () =>
        {
            _openAction?.Invoke();
            Next();
        }));
        var ok = Ui.Button("Got it", Next);
        AddChild(Ui.Column(10, Ui.Label("NEW", UiTheme.Muted, 12), _title, _body, Ui.Row(10, _open, ok)));
        session.SimEventRaised += e =>
        {
            if (e is SystemUnlocked unlocked)
            {
                _waiting.Enqueue(unlocked.UnlockId);
                if (!Visible)
                {
                    Next();
                }
            }
        };
        session.SimulationReplaced += () =>
        {
            _waiting.Clear();
            Visible = false;
        };
    }

    private void Next()
    {
        if (!_waiting.TryDequeue(out string? id))
        {
            Visible = false;
            return;
        }

        (string title, string body, string button, Action? open) = id switch
        {
            Unlocks.Market => ("The Market",
                "Your first month is done. Car prices move from month to month with gas prices, interest rates and what "
                + "buyers want. The Market screen shows which kinds of cars are in demand, so you know what to buy at the next auction.",
                "Open the Market", (Action?)(() => _session.ShowMarketTab(false))),
            Unlocks.PartsWaits => ("Waiting for parts",
                "A repair is on hold until its parts arrive. To skip the wait next time, build a Parts Room with shelves "
                + "and keep common parts in stock: Market, then Parts and stock.",
                "Open parts stock", () => _session.ShowMarketTab(true)),
            Unlocks.AuctionSelling => ("Slow seller?",
                $"A car has been on your lot for {Unlocks.SlowSellerDays} days. Every day it sits costs car-loan interest. "
                + "You can lower its price or send it to the auction. Right-click the car or open its Actions menu, "
                + "then choose Send to auction.",
                "Open Cars", () => _session.ShowWindow("inventory")),
            Unlocks.TradeIns => ("Trade-ins",
                "A customer wants to trade in their old car. Your salesperson handles it for you, offering a bit less than "
                + "the car is worth to you so there's room to profit. To set the offer yourself, click Take over on the deal.",
                "", null),
            Unlocks.Comebacks => ("Comebacks",
                "A buyer came back with a problem nobody knew about at the sale. Cars sold with your 30-day warranty get "
                + "fixed at your cost. As Is buyers get help up to your goodwill limit; above it you refuse, and word gets "
                + "around. Fixing cars up before you sell finds most problems first. Set each car's Buyers Guide in Cars, "
                + "and the defaults under Policies.",
                "Open Policies", () => _session.ShowPoliciesTab("Selling")),
            Unlocks.ScrapYardAuction => ("Scrap yard open",
                "You can now buy worn-out and non-running cars at the Scrap yard. Prices and buyer fees are low, "
                + "but cars sell ungraded, uninspected, and as-is with no arbitration.",
                "Open Scrap yard", () => _session.ShowAuctionHouse(DealershipTycoon.Sim.Inventory.AuctionHouseKind.ScrapYard)),
            Unlocks.RepoAuction => ("Repo auction open",
                "Banks and lenders now invite you to their Repo auction. Opening bids and buyer fees are lower than "
                + "the local sale, though repossessions are often neglected — inspect before you bid.",
                "Open Repo auction", () => _session.ShowAuctionHouse(DealershipTycoon.Sim.Inventory.AuctionHouseKind.Repo)),
            Unlocks.SalvageAuction => ("Salvage auction open",
                "The Salvage auction is now open: insurance write-offs, flood recoveries, and theft recoveries with "
                + "salvage titles. Big margins if your shop can rebuild them, higher fees, and no arbitration.",
                "Open Salvage auction", () => _session.ShowAuctionHouse(DealershipTycoon.Sim.Inventory.AuctionHouseKind.Salvage)),
            _ => ("", "", "", null),
        };
        if (title.Length == 0)
        {
            Next();
            return;
        }

        _title.Text = title;
        _body.Text = body;
        _openAction = open;
        _open.Text = button;
        _open.Visible = _openAction is not null;
        Visible = true;
    }
}
