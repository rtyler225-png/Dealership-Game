using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The guided 8-step tutorial walkthrough (the sim records progress, see <see cref="Goals"/>): the current step,
/// clear instructions, live action buttons, full step list, and a Skip button. Gone once completed or skipped.
/// </summary>
public partial class GoalsPanel : PanelContainer
{
    private GameSession _session = null!;
    private Label _progress = null!, _goal = null!, _hint = null!;
    private Button _showMe = null!, _altAction = null!, _listToggle = null!, _skipButton = null!, _collapse = null!;
    private VBoxContainer _details = null!, _list = null!;
    private ConfirmationDialog? _skipDialog;
    private bool _listOpen, _collapsed;
    private string _shown = "", _next = "";

    /// <summary>Opens Build mode on the Lot tab (the HUD owns the build tray).</summary>
    public Action? OpenBuildLot { get; set; }

    /// <summary>Opens Build mode on the Rooms tab (the HUD owns the build tray).</summary>
    public Action? OpenBuildRooms { get; set; }

    private static (string Title, string Hint, string Primary, string Secondary) Describe(string goalId, GameSpeed speed, bool hasOpenDeal) => goalId switch
    {
        Goals.CheckStock => (
            "Review your cars & prices",
            "You start with 3 used cars out front on floorplan loans. Open Cars (I) to check their condition, issues, and asking prices — change a price or click Looks good to keep the defaults.",
            "Open Cars (I)",
            "Looks good →"),
        Goals.SellForProfit => speed == GameSpeed.Paused
            ? (
                "Make your first profitable sale",
                "Time is paused. Press Resume time (or Space) so shoppers walk onto your lot during open hours (9:00–19:00).",
                "Resume time",
                "")
            : hasOpenDeal
                ? (
                    "Make your first profitable sale",
                    "A shopper is ready to negotiate! Open their deal to accept or counter-offer and close your first profitable sale.",
                    "Open deal",
                    "")
                : (
                    "Make your first profitable sale",
                    "Shoppers walk onto your lot while you're open and appear in Deals on the table (bottom right). Watch the Sales floor or speed up with keys 2–4.",
                    "Sales floor",
                    speed == GameSpeed.Normal ? "2x speed" : ""),
        Goals.AddParking => (
            "Add 2 more parking spaces",
            "Your starter lot only has 3 For Sale spaces and 1 Off Sale space. Open Build (Tab) → Lot → Parking space and place at least 2 more spaces on the gravel (spaces near the road get seen first).",
            "Build parking",
            ""),
        Goals.BuyThree => (
            "Buy a car at the Auction",
            "Now restock your lot. Open Auction (U), pick a car you can afford, click Inspect ($60) to reveal hidden problems, then win it live or with an absentee max bid.",
            "Open Auction (U)",
            ""),
        Goals.HireSalesperson => (
            "Hire a salesperson",
            "Salespeople greet shoppers, run test drives, and negotiate for you. Open Staff (H) → People you can hire, interview a candidate to reveal their skills and traits, then hire one.",
            "Hire staff (H)",
            ""),
        Goals.BreakRoom => (
            "Build a break room",
            "Employees need a break room or they lose morale and quit. Open Build (Tab) → Rooms, drag a Back Room on your lot, and place a table and coffee machine inside.",
            "Build room",
            ""),
        Goals.FixOne => (
            "Fix up a car",
            "Fixing worn or bad parts raises value and prevents comebacks. Open Cars (I), pick a car with a problem, and either send it to a Specialist or use Fix it up once you have a recon bay and mechanic.",
            "Open Cars (I)",
            ""),
        Goals.ProfitTarget => (
            $"Reach {Ui.Money(Goals.ProfitTargetDollars)} in sales profit",
            "Put it all together: buy smart, fix the worst problems, price near guide, and watch floorplan interest in Money (F). Hit $2,000 total sales profit to finish the tutorial!",
            "Open Money (F)",
            ""),
        _ => (goalId, "", "", ""),
    };

    public void Bind(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Stop;
        AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.PanelColor with { A = 0.92f }, 12, 8));
        _progress = Ui.Label("", UiTheme.Accent, 14);
        _goal = Ui.Label("", null, 15);
        _goal.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _listToggle = UiTheme.Ghost(Ui.Button("All steps", () => { _listOpen = !_listOpen; _shown = ""; }, "Show every tutorial step"));
        _skipButton = UiTheme.Ghost(Ui.Button("Skip", ConfirmSkip, "Skip the guided tutorial for this game"));
        _collapse = UiTheme.Ghost(Ui.Button("–", () => { _collapsed = !_collapsed; _shown = ""; }, "Make this smaller or bigger"));
        _hint = Ui.Text("", 470, UiTheme.Muted, 13);
        _showMe = UiTheme.Primary(Ui.Button("Open", ShowMe));
        _altAction = UiTheme.Ghost(Ui.Button("", DoAltAction));
        _list = Ui.Column(3);
        _details = Ui.Column(6, Ui.Row(8, _hint, _showMe, _altAction), _list);
        AddChild(Ui.Column(6, Ui.Row(8, _progress, _goal, _listToggle, _skipButton, _collapse), _details));
        session.SimEventRaised += e =>
        {
            if (e is GoalCompleted done)
            {
                session.Notify(done.AllDone
                    ? "Tutorial complete! The dealership is yours to grow: more spaces, a showroom, a bigger shop."
                    : $"Step done: {Describe(done.GoalId, GameSpeed.Normal, false).Title}.");
            }
        };
        session.SimulationReplaced += () =>
        {
            _shown = "";
            _collapsed = false;
            _listOpen = false;
            if (_skipDialog is not null && GodotObject.IsInstanceValid(_skipDialog))
            {
                _skipDialog.QueueFree();
                _skipDialog = null;
            }
        };
    }

    private void ConfirmSkip()
    {
        if (_skipDialog is not null && GodotObject.IsInstanceValid(_skipDialog))
        {
            return;
        }

        var dialog = new ConfirmationDialog
        {
            Title = "Skip tutorial",
            DialogText = "Hide the guided tutorial for this save? You can still play normally and unlock new auction houses as your dealership grows.",
            OkButtonText = "Skip tutorial",
            CancelButtonText = "Keep tutorial",
            Theme = UiTheme.Create(),
        };
        dialog.Confirmed += () =>
        {
            _skipDialog = null;
            _session.Issue(new SkipTutorialCommand());
            dialog.QueueFree();
        };
        dialog.Canceled += () =>
        {
            _skipDialog = null;
            dialog.QueueFree();
        };
        _skipDialog = dialog;
        AddChild(dialog);
        dialog.PopupCentered(new Vector2I(460, 165));
    }

    private void ShowMe()
    {
        switch (_next)
        {
            case Goals.CheckStock:
                _session.ShowWindow("inventory");
                break;
            case Goals.SellForProfit:
                if (_session.Runner.Speed == GameSpeed.Paused)
                {
                    _session.PlayerTogglePause();
                }
                else if (_session.Sim.OpenDeals.FirstOrDefault() is { } openDeal)
                {
                    _session.RequestDeal(openDeal.Id);
                }
                else
                {
                    _session.ShowSalesFloor();
                }

                break;
            case Goals.AddParking:
                OpenBuildLot?.Invoke();
                break;
            case Goals.BuyThree:
                _session.ShowWindow("auction");
                break;
            case Goals.HireSalesperson:
                _session.ShowStaffCandidates();
                break;
            case Goals.BreakRoom:
                OpenBuildRooms?.Invoke();
                break;
            case Goals.FixOne:
                _session.ShowWindow("inventory");
                break;
            case Goals.ProfitTarget:
                _session.ShowWindow("finances");
                break;
        }
    }

    private void DoAltAction()
    {
        switch (_next)
        {
            case Goals.CheckStock:
                _session.Issue(new CompleteTutorialStepCommand(Goals.CheckStock));
                break;
            case Goals.SellForProfit:
                if (_session.Runner.Speed == GameSpeed.Normal)
                {
                    _session.ChooseSpeed(GameSpeed.Fast);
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
        var speed = _session.Runner.Speed;
        bool hasOpenDeal = sim.OpenDeals.Count > 0;
        string key = $"{done}|{_next}|{_listOpen}|{_collapsed}|{(int)speed}|{(hasOpenDeal ? 1 : 0)}|{(_next == Goals.ProfitTarget ? profit : 0)}";
        if (key == _shown)
        {
            return;
        }

        _shown = key;
        Visible = true;
        var (title, hint, primary, secondary) = Describe(_next, speed, hasOpenDeal);
        _progress.Text = $"Tutorial {done + 1} of {Goals.All.Count}";
        _goal.Text = _next == Goals.ProfitTarget ? $"{title} ({Ui.Money(Math.Max(0, profit))} so far)" : title;
        _hint.Text = hint;
        _showMe.Text = primary;
        _showMe.Visible = primary.Length > 0;
        _altAction.Text = secondary;
        _altAction.Visible = secondary.Length > 0;
        _details.Visible = !_collapsed;
        _listToggle.Visible = !_collapsed;
        _skipButton.Visible = !_collapsed;
        _listToggle.Text = _listOpen ? "Hide steps" : "All steps";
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
                _list.AddChild(Ui.Row(8, state, Ui.Label(Describe(id, GameSpeed.Normal, false).Title, isDone ? UiTheme.Muted : null, 14)));
            }
        }
    }
}
