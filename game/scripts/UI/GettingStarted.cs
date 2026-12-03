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
        // In the order a new dealer meets them: stock, help, prices, staff comfort, the first sale, growth.
        var steps = new (bool Done, string Text)[]
        {
            (sim.Cars.Count > 0 || sold, "Buy a car: U opens the auction. Pick one and Bid live (or Inspect it first)"),
            (sim.Staff.Any(s => s.Role == "salesperson"), "Hire a salesperson so customers get help: H"),
            (_carClicked, "Click one of your cars to check its price"),
            (rooms.Contains("break_room"), "Build a break room: Tab, Rooms tab, drag a Back Room, add a table and coffee machine"),
            (sold, "Sell a car: press 2 or 3 to speed up while the store is open"),
            (sim.World.Ground.Stalls.Count >= 8 || rooms.Contains("showroom"), "Grow: more stalls (Lot tab) or a showroom. F1 lists every control"),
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
            _list.AddChild(Ui.Label((done ? "✓  " : "•  ") + text, done ? UiTheme.Muted with { A = 0.7f } : Colors.White, 14));
        }
    }
}
