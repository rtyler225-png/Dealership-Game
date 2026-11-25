using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Economy;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// A short checklist for a new player, ticked off from the game state, so a first sale happens without
/// outside help. Hides itself once everything is done (or when dismissed).
/// </summary>
public partial class GettingStarted : PanelContainer
{
    private GameSession _session = null!;
    private VBoxContainer _list = null!;
    private bool _dismissed;
    private bool _carClicked;
    private string _shown = string.Empty;

    public void Bind(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        var column = Ui.Column(4);
        AddChild(column);
        var title = Ui.Label("Getting started", UiTheme.Accent);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(Ui.Row(8, title, Ui.Button("Hide", () =>
        {
            _dismissed = true;
            Visible = false;
        })));
        _list = Ui.Column(2);
        column.AddChild(_list);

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
        var steps = new (bool Done, string Text)[]
        {
            (sim.World.Ground.Stalls.Count >= 3, "Paint a few parking stalls on the gravel (Tab, Lot tab, Parking Stall)"),
            (sim.Cars.Count > 0 || sold, "Buy cars at this week's auction (U)"),
            (_carClicked, "Click a car to see its card and set its price"),
            (sold, "Sell your first car (try 1x/2x/4x speed while the store is open)"),
            (sim.Staff.Any(s => s.Role == "salesperson"), "Hire a salesperson so customers get help (H)"),
            (rooms.Contains("sales_office") && rooms.Contains("restroom") && rooms.Contains("break_room"),
                "Build a sales office, a restroom and a break room (walls + objects)"),
        };

        if (steps.All(s => s.Done))
        {
            Visible = false;
            return;
        }

        string key = string.Concat(steps.Select(s => s.Done ? '1' : '0'));
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        Visible = true;
        foreach (var child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        foreach (var (done, text) in steps)
        {
            _list.AddChild(Ui.Label((done ? "[x] " : "[ ] ") + text, done ? UiTheme.Muted : Colors.White));
        }
    }
}
