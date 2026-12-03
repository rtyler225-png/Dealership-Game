using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The recon screen: live queue progress, installed bay diagnostic equipment, per-car diagnostic Recon Plans
/// with ROI and repair tier overrides, and store-wide price-band Recon Policies & auto-wholesale cutoffs.
/// </summary>
public partial class ReconWindow : HudWindow
{
    private sealed record Row(Label Car, Label Step, ProgressBar Bar, Label Who);

    private static readonly RepairTier[] TierCycleOrder =
    [
        RepairTier.Oem,
        RepairTier.Upgraded,
        RepairTier.BudgetAftermarket,
        RepairTier.Salvage,
        RepairTier.Rebuild,
        RepairTier.HackPatch,
        RepairTier.Skip,
    ];

    private static readonly ReconPreset[] PresetCycleOrder =
    [
        ReconPreset.StandardRetail,
        ReconPreset.QualityBulletproof,
        ReconPreset.QuickFlip,
        ReconPreset.ShadyBandAid,
    ];

    private static readonly double[] CutoffCycleOrder = [0.25, 0.35, 0.50, 0.70];

    private GameSession _session = null!;
    private Label _summary = null!;
    private Label _toolsSummary = null!;
    private Label _empty = null!;
    private GridContainer _grid = null!;
    private VBoxContainer _plansBox = null!;
    private VBoxContainer _policiesBox = null!;
    private readonly Dictionary<int, Row> _rows = [];
    private List<int> _shownQueue = [];
    private int _shownToolsRevision = -1;
    private string _plansSignature = "__init__";
    private string _policiesSignature = "__init__";

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Recon & Policies", new Vector2(730, 0));

        _summary = Ui.Label(string.Empty, UiTheme.Muted);
        _toolsSummary = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _toolsSummary.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Body.AddChild(_summary);
        Body.AddChild(_toolsSummary);
        Body.AddChild(new HSeparator());

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(706, 440),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        Body.AddChild(scroll);

        var content = Ui.Column(8);
        content.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(content);

        _grid = new GridContainer { Columns = 4 };
        _grid.AddThemeConstantOverride("h_separation", 14);
        _grid.AddThemeConstantOverride("v_separation", 8);
        content.AddChild(_grid);

        _empty = Ui.Label("No cars currently in the recon queue. Open a car's card and press \"Send to recon\" or \"Deep teardown\".", UiTheme.Muted, 14);
        _empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _empty.CustomMinimumSize = new Vector2(680, 0);
        content.AddChild(_empty);

        content.AddChild(new HSeparator());
        content.AddChild(Ui.Label("Active Recon Plans & Part Tier Overrides", UiTheme.Accent, 14));
        _plansBox = Ui.Column(8);
        content.AddChild(_plansBox);

        content.AddChild(new HSeparator());
        content.AddChild(Ui.Label("Store Recon Policies (Default by Price Band)", UiTheme.Accent, 14));
        _policiesBox = Ui.Column(6);
        content.AddChild(_policiesBox);
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var statuses = sim.ReconStatuses();
        int lifts = sim.World.Ground.Objects.Count(o => o.DefId == "vehicle_lift");
        int techs = sim.Staff.Count(s => s.Role == "recon_tech");
        int onShift = sim.StaffOnShift("recon_tech").Count();
        _summary.Text = $"{statuses.Count} car(s) in queue  ·  {lifts} lift(s)  ·  {techs} tech(s), {onShift} on shift";

        if (sim.World.Ground.Revision != _shownToolsRevision)
        {
            _shownToolsRevision = sim.World.Ground.Revision;
            var tools = DealershipTycoon.Sim.Vehicles.DiagnosticEngine.CollectBayToolTags(sim);
            int partsCap = DealershipTycoon.Sim.Parts.PartsMarketState.PartsCapacity(sim);
            string equipLine = tools.Count == 0
                ? "Bay diagnostic tools: none installed (add in Build > Recon to reduce parts-cannon misdiagnosis)"
                : "Bay gear active: " + string.Join(", ", tools.OrderBy(t => t).Select(FormatToolTag));
            _toolsSummary.Text = $"{equipLine}\nParts Room: {sim.PartsMarket.TotalStockUnits}/{partsCap} kits stocked";
        }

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

        RefreshPlans();
        RefreshPolicies();
    }

    private void RefreshPlans()
    {
        var sim = _session.Sim;
        var planCars = sim.Cars.Values
            .Where(c => c.ActiveReconPlan is not null)
            .OrderByDescending(c => c.ActiveReconPlan!.AwaitingApproval)
            .ThenBy(c => c.Id)
            .ToList();

        string sig = string.Join(';', planCars.Select(c =>
        {
            var p = c.ActiveReconPlan!;
            return $"{c.Id}:{p.AwaitingApproval}:{p.EstimatedTotalCost}:"
                   + string.Join(',', p.Items.Select(i => $"{(int)i.PartId}:{(int)i.Tier}:{i.Completed}"));
        }));
        if (sig == _plansSignature)
        {
            return;
        }

        _plansSignature = sig;
        ClearChildren(_plansBox);

        if (planCars.Count == 0)
        {
            _plansBox.AddChild(Ui.Label("No active diagnostic plans right now (plans appear once a tech completes inspection).", UiTheme.Muted, 13));
            return;
        }

        foreach (var car in planCars)
        {
            var plan = car.ActiveReconPlan!;
            var header = Ui.Row(8,
                Ui.Label($"{sim.Describe(car)} — Est. {Ui.Money(plan.EstimatedTotalCost)} -> +{Ui.Money(plan.ProjectedRetailGain)} guide", Colors.White, 14));
            if (plan.AwaitingApproval)
            {
                header.AddChild(Ui.Label("[PAUSED BY CUTOFF]", UiTheme.Negative, 13));
                int id = car.Id;
                header.AddChild(Ui.Button("Approve & Finish", () => _session.Issue(new ApproveReconPlanCommand(id))));
            }
            else if (plan.DeepTeardown)
            {
                header.AddChild(Ui.Label("[Deep Teardown]", UiTheme.Positive, 13));
            }

            _plansBox.AddChild(header);

            var grid = new GridContainer { Columns = 4 };
            grid.AddThemeConstantOverride("h_separation", 10);
            grid.AddThemeConstantOverride("v_separation", 4);
            foreach (var item in plan.Items)
            {
                string partName = sim.Content.VehicleParts[(int)item.PartId].Name;
                var partLabel = Ui.Label(partName, null, 13);
                partLabel.CustomMinimumSize = new Vector2(210, 0);

                var costLabel = Ui.Label(item.Tier == RepairTier.Skip ? "$0" : Ui.Money(item.EstimatedCost), UiTheme.Muted, 13);
                costLabel.CustomMinimumSize = new Vector2(70, 0);

                var roiLabel = Ui.Label(item.Tier == RepairTier.Skip ? "—" : $"+{Ui.Money(item.ProjectedRetailGain)}", UiTheme.Positive, 13);
                roiLabel.CustomMinimumSize = new Vector2(75, 0);

                grid.AddChild(partLabel);
                grid.AddChild(costLabel);
                grid.AddChild(roiLabel);

                if (item.Completed)
                {
                    grid.AddChild(Ui.Label($"Done ({FormatTier(item.Tier)})", UiTheme.Positive, 13));
                }
                else
                {
                    int carId = car.Id;
                    var partId = item.PartId;
                    var nextTier = NextValidTier(sim.Content, car, partId, item.Tier);
                    grid.AddChild(Ui.Button(
                        $"{FormatTier(item.Tier)} ↻",
                        () => _session.Issue(new SetReconPartTierCommand(carId, partId, nextTier)),
                        $"Click to cycle repair tier (next: {FormatTier(nextTier)})"));
                }
            }

            _plansBox.AddChild(grid);
        }
    }

    private void RefreshPolicies()
    {
        var policies = _session.Sim.State.ReconPolicies;
        string sig = string.Join(';', policies.Rules.Select(r => $"{r.Band}:{r.Preset}:{r.EnableAutoCutoff}:{r.AutoCutoffMaxPctOfRetail:0.00}"));
        if (sig == _policiesSignature)
        {
            return;
        }

        _policiesSignature = sig;
        ClearChildren(_policiesBox);

        var grid = new GridContainer { Columns = 4 };
        grid.AddThemeConstantOverride("h_separation", 12);
        grid.AddThemeConstantOverride("v_separation", 6);
        foreach (string col in new[] { "Price Band", "Default Preset", "Auto-Wholesale Cutoff", "Max Recon % of Retail" })
        {
            grid.AddChild(Ui.Label(col, UiTheme.Muted, 13));
        }

        foreach (var rule in policies.Rules)
        {
            var band = rule.Band;
            string bandLabel = band switch
            {
                ReconPolicyBand.Budget => "Budget (< $4k)",
                ReconPolicyBand.Retail => "Retail ($4k–$10k)",
                _ => "Premium (> $10k)",
            };
            grid.AddChild(Ui.Label(bandLabel, null, 13));

            var nextPreset = PresetCycleOrder[(Array.IndexOf(PresetCycleOrder, rule.Preset) + 1) % PresetCycleOrder.Length];
            grid.AddChild(Ui.Button(
                $"{FormatPreset(rule.Preset)} ↻",
                () => _session.Issue(new SetReconPolicyCommand(band, nextPreset, rule.EnableAutoCutoff, rule.AutoCutoffMaxPctOfRetail)),
                $"Click to cycle default recon preset (next: {FormatPreset(nextPreset)})"));

            var cutoffBtn = Ui.Button(
                rule.EnableAutoCutoff ? "Pause & Alert" : "Off",
                () => _session.Issue(new SetReconPolicyCommand(band, rule.Preset, !rule.EnableAutoCutoff, rule.AutoCutoffMaxPctOfRetail)),
                "Toggle whether expensive recon plans pause for approval");
            cutoffBtn.Modulate = rule.EnableAutoCutoff ? UiTheme.Accent : UiTheme.Muted;
            grid.AddChild(cutoffBtn);

            double nextPct = NextCutoff(rule.AutoCutoffMaxPctOfRetail);
            grid.AddChild(Ui.Button(
                $"{rule.AutoCutoffMaxPctOfRetail:P0} ↻",
                () => _session.Issue(new SetReconPolicyCommand(band, rule.Preset, rule.EnableAutoCutoff, nextPct)),
                "Click to cycle auto-cutoff threshold percentage"));
        }

        _policiesBox.AddChild(grid);
    }

    private void RebuildRows(List<int> queue)
    {
        ClearChildren(_grid);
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
            row.Car.CustomMinimumSize = new Vector2(210, 0);
            row.Step.CustomMinimumSize = new Vector2(210, 0);
            _grid.AddChild(row.Car);
            _grid.AddChild(row.Step);
            _grid.AddChild(row.Bar);
            _grid.AddChild(row.Who);
            _rows[carId] = row;
        }

        _shownQueue = queue;
    }

    private static void ClearChildren(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    private static RepairTier NextValidTier(DealershipTycoon.Sim.Content.ContentDatabase content, DealershipTycoon.Sim.Inventory.Car car, PartId partId, RepairTier current)
    {
        int idx = Array.IndexOf(TierCycleOrder, current);
        for (int offset = 1; offset <= TierCycleOrder.Length; offset++)
        {
            var candidate = TierCycleOrder[(idx + offset) % TierCycleOrder.Length];
            if (DiagnosticEngine.IsRepairTierAllowed(content, car, partId, candidate))
            {
                return candidate;
            }
        }

        return RepairTier.Oem;
    }

    private static double NextCutoff(double current)
    {
        foreach (double pct in CutoffCycleOrder)
        {
            if (pct > current + 0.01)
            {
                return pct;
            }
        }

        return CutoffCycleOrder[0];
    }

    private static string FormatToolTag(string tag) => tag switch
    {
        "diag_engine" => "Compression Tester",
        "diag_ignition" => "Timing Light",
        "diag_exhaust" => "Exhaust Analyzer",
        "diag_electrical" => "OBD Scanner",
        "equip_alignment" => "Alignment Rack",
        "equip_tires" => "Tire Machine",
        "equip_paint" => "Paint Booth",
        _ => tag,
    };

    private static string FormatPreset(ReconPreset preset) => preset switch
    {
        ReconPreset.QuickFlip => "Quick Flip",
        ReconPreset.StandardRetail => "Standard Retail",
        ReconPreset.QualityBulletproof => "Quality / Bulletproof",
        ReconPreset.ShadyBandAid => "Shady Band-Aid",
        _ => preset.ToString(),
    };

    private static string FormatTier(RepairTier tier) => tier switch
    {
        RepairTier.BudgetAftermarket => "Budget",
        RepairTier.Upgraded => "Bulletproof",
        RepairTier.HackPatch => "Hack/Patch",
        _ => tier.ToString(),
    };

    private static string StepText(ReconStatus status) => status.Stage switch
    {
        ReconStage.GoingToLift => "Putting it on the lift",
        ReconStage.Inspecting => "Diagnosing",
        ReconStage.Repairing => status.RepairsLeft > 1 ? $"Fixing: {status.Repair} (+{status.RepairsLeft - 1} more)" : $"Fixing: {status.Repair}",
        ReconStage.Detailing => "Detailing",
        ReconStage.AfterHours => "Waiting for opening time",
        ReconStage.NoBay => "No recon bay (lift + toolbox)",
        ReconStage.NoTech => "No recon tech: hire one (H)",
        _ => "Waiting for a free lift",
    };
}
