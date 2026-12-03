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
            (sim.Cars.Count > 0 || sold, "Buy a car: click Auction at the bottom, pick a car, then Bid live"),
            (sim.Staff.Any(s => s.Role == "salesperson"), "Hire a salesperson: click Staff at the bottom"),
            (_carClicked, "Click one of your cars on the lot to see its price and what to do with it"),
            (rooms.Contains("break_room"), "Your staff need a break room: click Build, then Rooms, drag out a Back Room, add a table and coffee machine"),
            (sold, "Sell a car: speed up time with the arrows at the bottom right while the store is open"),
            (sim.World.Ground.Stalls.Count >= 8 || rooms.Contains("showroom"), "Grow: click Build to add parking spaces (Lot) or a showroom"),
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
        _progress.Text = $"Step {done + 1} of {steps.Length}";
        _step.Text = next;
    }
}
