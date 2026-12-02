using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.People;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The recon screen (ported from the Gemini Edition's Recon tab): every car in the recon queue with who's
/// working on it, the current step and a live progress bar, or why it's waiting. Rows are kept and updated
/// in place; they're only rebuilt when the queue itself changes.
/// </summary>
public partial class ReconWindow : HudWindow
{
    private sealed record Row(Label Car, Label Step, ProgressBar Bar, Label Who);

    private GameSession _session = null!;
    private Label _summary = null!;
    private Label _empty = null!;
    private GridContainer _grid = null!;
    private readonly Dictionary<int, Row> _rows = [];
    private List<int> _shownQueue = [];

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Recon", new Vector2(640, 0));

        _summary = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(_summary);
        Body.AddChild(new HSeparator());

        _grid = new GridContainer { Columns = 4 };
        _grid.AddThemeConstantOverride("h_separation", 14);
        _grid.AddThemeConstantOverride("v_separation", 8);
        Body.AddChild(_grid);

        _empty = Ui.Label("No cars in recon. Open a car's card and press \"Send to recon\" to have a tech inspect, fix and detail it.", UiTheme.Muted);
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _empty.CustomMinimumSize = new Vector2(600, 0);
        Body.AddChild(_empty);
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var statuses = sim.ReconStatuses();
        int lifts = sim.World.Ground.Objects.Count(o => o.DefId == "vehicle_lift");
        int techs = sim.Staff.Count(s => s.Role == "recon_tech");
        int onShift = sim.StaffOnShift("recon_tech").Count();
        _summary.Text = $"{statuses.Count} car(s) in recon  ·  {lifts} lift(s)  ·  {techs} recon tech(s), {onShift} at work now";

        var queue = statuses.Select(s => s.CarId).ToList();
        if (!queue.SequenceEqual(_shownQueue))
        {
            RebuildRows(queue);
        }

        _empty.Visible = statuses.Count == 0;
        foreach (var status in statuses)
        {
            var row = _rows[status.CarId];
            row.Car.Text = sim.FindCar(status.CarId) is { } car ? sim.Describe(car) : "A car";
            row.Step.Text = StepText(status);
            row.Step.Modulate = status.Stage is ReconStage.NoBay or ReconStage.NoTech ? UiTheme.Negative : Colors.White;
            row.Bar.Value = status.Progress * 100;
            row.Bar.Modulate = status.Stage >= ReconStage.Waiting ? new Color(1, 1, 1, 0.35f) : Colors.White;
            row.Who.Text = status.TechName ?? "—";
        }
    }

    private void RebuildRows(List<int> queue)
    {
        foreach (var child in _grid.GetChildren())
        {
            child.QueueFree();
        }

        _rows.Clear();
        if (queue.Count > 0)
        {
            foreach (string header in new[] { "Car", "Step", "Progress", "Tech" })
            {
                _grid.AddChild(Ui.Label(header, UiTheme.Muted));
            }
        }

        foreach (int carId in queue)
        {
            var row = new Row(
                Ui.Label(),
                Ui.Label(),
                new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(140, 14), SizeFlagsVertical = SizeFlags.ShrinkCenter },
                Ui.Label());
            row.Car.CustomMinimumSize = new Vector2(200, 0);
            row.Step.CustomMinimumSize = new Vector2(190, 0);
            _grid.AddChild(row.Car);
            _grid.AddChild(row.Step);
            _grid.AddChild(row.Bar);
            _grid.AddChild(row.Who);
            _rows[carId] = row;
        }

        _shownQueue = queue;
    }

    private static string StepText(ReconStatus status) => status.Stage switch
    {
        ReconStage.GoingToLift => "Putting it on the lift",
        ReconStage.Inspecting => "Inspecting",
        ReconStage.Repairing => status.RepairsLeft > 1 ? $"Fixing: {status.Repair} (+{status.RepairsLeft - 1} more)" : $"Fixing: {status.Repair}",
        ReconStage.Detailing => "Detailing",
        ReconStage.AfterHours => "Waiting for opening time",
        ReconStage.NoBay => "No recon bay (lift + toolbox)",
        ReconStage.NoTech => "No recon tech: hire one (H)",
        _ => "Waiting for a free lift",
    };
}
