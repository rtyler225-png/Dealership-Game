using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Economy;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// A one-line guide for a new player: just the next thing to do (and how far along they are), ticked off from
/// the game state. Gone once everything is done, or when dismissed.
/// </summary>
public partial class GettingStarted : PanelContainer
{
    private GameSession _session = null!;
    private Label _progress = null!;
    private Label _step = null!;
    private bool _dismissed;
    private bool _carClicked;
    private string _shown = string.Empty;

    public void Bind(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        _progress = Ui.Label(string.Empty, UiTheme.Accent, 14);
        _step = Ui.Label(string.Empty, null, 14);
        var hide = UiTheme.Ghost(Ui.Button("×", () =>
        {
            _dismissed = true;
            Visible = false;
        }, "Hide the tips"));
        AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.PanelColor with { A = 0.85f }, 12, 4));
        AddChild(Ui.Row(10, _progress, _step, hide));

        session.SelectionChanged += () => _carClicked |= session.SelectedCarId != 0;
        session.SimulationReplaced += () =>
        {
            _carClicked = false;
            _dismissed = false;
        };
    }

    public override void _Process(double delta)
    {
        if (_session is null || _dismissed)
        {
            return;
        }

        var sim = _session.Sim;
        var rooms = sim.RoomsOn(0).Rooms.Select(r => r.TypeId).ToHashSet();
        bool sold = sim.Ledger.Disposals.Any(d => d.Kind == DisposalKind.Retail);

        // In the order a new dealer meets them: stock, help, prices, staff comfort, the first sale, growth.
        var steps = new (bool Done, string Text)[]
        {
            (sim.Cars.Count > 0 || sold, "Buy a car: press U for the auction, pick one, Bid live"),
            (sim.Staff.Any(s => s.Role == "salesperson"), "Hire a salesperson: press H"),
            (_carClicked, "Click one of your cars to check its price"),
            (rooms.Contains("break_room"), "Build a break room: Tab, Rooms, drag a Back Room, add a table and coffee machine"),
            (sold, "Sell a car: speed up with 2 or 3 while the store is open"),
            (sim.World.Ground.Stalls.Count >= 8 || rooms.Contains("showroom"), "Grow: more parking spaces (Lot tab) or a showroom"),
        };

        int done = steps.Count(s => s.Done);
        if (done == steps.Length)
        {
            Visible = false;
            return;
        }

        string next = steps.First(s => !s.Done).Text;
        string key = $"{done}|{next}";
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        Visible = true;
        _progress.Text = $"TIP {done + 1}/{steps.Length}";
        _step.Text = next;
    }
}
