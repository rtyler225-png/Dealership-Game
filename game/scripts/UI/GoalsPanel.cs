using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The first-week goals (the sim records them, see <see cref="Goals"/>): the next goal, how to do it and a Show me
/// button that opens the right screen, with the whole list one click away. Gone once every goal is done.
/// </summary>
public partial class GoalsPanel : PanelContainer
{
    private GameSession _session = null!;
    private Label _progress = null!, _goal = null!, _hint = null!;
    private Button _showMe = null!, _listToggle = null!, _collapse = null!;
    private VBoxContainer _details = null!, _list = null!;
    private bool _listOpen, _collapsed;
    private string _shown = "", _next = "";

    /// <summary>Opens Build mode on the Rooms tab (the HUD owns the build tray).</summary>
    public Action? OpenBuildRooms { get; set; }

    private static (string Title, string Hint, string Button) Describe(string goalId) => goalId switch
    {
        Goals.BuyThree => ("Buy 3 cars", "Click Auction at the bottom, pick a car, then bid. Cheap, plain cars sell fastest.", "Open Auction"),
        Goals.HireSalesperson => ("Hire a salesperson", "When sales are steady enough to cover daily pay, open Staff, interview candidates to reveal their 0–100 skills and hidden traits, and hire one.", "Open Staff"),
        Goals.BreakRoom => ("Build a break room", "Staff need somewhere to eat. Click Build, then Rooms: drag out a Back Room and put a table and a coffee machine in it.", "Build it"),
        Goals.FixOne => ("Fix up a car", "Use Fix it up if you have a repair bay and mechanic. For a known problem, open the car and look under Specialists for an outside repair quote.", "Open Cars"),
        Goals.SellForProfit => ("Sell a car for a profit", "Let time run while the store is open. You can make the first sale yourself. Speed up with the arrows at the bottom right, and restock at the Auction.", "Start time"),
        Goals.ProfitTarget => ($"Make {Ui.Money(Goals.ProfitTargetDollars)} profit on car sales", "Buy cars cheaply, fix the worst problems and price them close to the guide.", ""),
        _ => (goalId, "", ""),
    };

    public void Bind(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.PanelColor with { A = 0.92f }, 12, 8));
        _progress = Ui.Label("", UiTheme.Accent, 14);
        _goal = Ui.Label("", null, 15);
        _goal.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _listToggle = UiTheme.Ghost(Ui.Button("All goals", () => { _listOpen = !_listOpen; _shown = ""; }, "Show every first-week goal"));
        _collapse = UiTheme.Ghost(Ui.Button("–", () => { _collapsed = !_collapsed; _shown = ""; }, "Make this smaller or bigger"));
        _hint = Ui.Text("", 520, UiTheme.Muted, 13);
        _showMe = UiTheme.Primary(Ui.Button("Show me", ShowMe));
        _list = Ui.Column(3);
        _details = Ui.Column(6, Ui.Row(10, _hint, _showMe), _list);
        AddChild(Ui.Column(6, Ui.Row(10, _progress, _goal, _listToggle, _collapse), _details));
        session.SimEventRaised += e =>
        {
            if (e is GoalCompleted done)
            {
                session.Notify(done.AllDone
                    ? "All first-week goals done. The dealership is yours to grow: more spaces, a showroom, a bigger shop."
                    : $"Goal done: {Describe(done.GoalId).Title}.");
            }
        };
        session.SimulationReplaced += () => { _shown = ""; _collapsed = false; _listOpen = false; };
    }

    private void ShowMe()
    {
        switch (_next)
        {
            case Goals.BuyThree: _session.ShowWindow("auction"); break;
            case Goals.HireSalesperson: _session.ShowStaffCandidates(); break;
            case Goals.BreakRoom: OpenBuildRooms?.Invoke(); break;
            case Goals.FixOne: _session.ShowWindow("inventory"); break;
            case Goals.SellForProfit:
                if (_session.Runner.Speed == GameSpeed.Paused)
                {
                    _session.PlayerTogglePause();
                }

                break;
        }
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        var sim = _session.Sim;
        int done = Goals.All.Count(sim.IsGoalDone);
        if (done == Goals.All.Count)
        {
            Visible = false;
            return;
        }

        _next = Goals.All.First(g => !sim.IsGoalDone(g));
        long profit = Goals.SalesProfit(sim);
        string key = $"{done}|{_next}|{_listOpen}|{_collapsed}|{(_next == Goals.ProfitTarget ? profit : 0)}";
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        Visible = true;
        var (title, hint, button) = Describe(_next);
        _progress.Text = $"Goal {done + 1} of {Goals.All.Count}";
        _goal.Text = _next == Goals.ProfitTarget ? $"{title} ({Ui.Money(Math.Max(0, profit))} so far)" : title;
        _hint.Text = hint;
        _showMe.Text = button;
        _showMe.Visible = button.Length > 0;
        _details.Visible = !_collapsed;
        _listToggle.Visible = !_collapsed;
        _listToggle.Text = _listOpen ? "Hide list" : "All goals";
        _collapse.Text = _collapsed ? "+" : "–";
        _list.Visible = _listOpen;
        foreach (var child in _list.GetChildren())
        {
            _list.RemoveChild(child);
            child.QueueFree();
        }

        if (_listOpen)
        {
            foreach (string id in Goals.All)
            {
                bool isDone = sim.IsGoalDone(id);
                var state = Ui.Label(isDone ? "Done" : id == _next ? "Now" : "", isDone ? UiTheme.Positive : UiTheme.Accent, 13);
                state.CustomMinimumSize = new Vector2(44, 0);
                _list.AddChild(Ui.Row(8, state, Ui.Label(Describe(id).Title, isDone ? UiTheme.Muted : null, 14)));
            }
        }
    }
}
