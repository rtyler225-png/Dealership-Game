using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Vehicles;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Manufacturer Encyclopedia & Known Issues Notebook (C): inspect every procedural automaker generated for
/// this career (DNA, shared engines/transmissions, specs) and review chronic factory flaws your shop has
/// uncovered for a +15% future diagnostic accuracy bonus.
/// </summary>
public partial class CatalogWindow : HudWindow
{
    private GameSession _session = null!;
    private Button _makersTab = null!;
    private Button _issuesTab = null!;
    private HBoxContainer _makersView = null!;
    private VBoxContainer _makerListBox = null!;
    private VBoxContainer _makerDetailBox = null!;
    private ScrollContainer _issuesView = null!;
    private VBoxContainer _issuesListBox = null!;

    private bool _showIssues;
    private string _selectedMakerId = string.Empty;
    private string _signature = string.Empty;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Automakers & Known Issues", new Vector2(768, 0));

        _makersTab = Ui.Button("Automakers", () => SwitchTab(issues: false), "Browse procedural manufacturers, engines, transmissions, and specs");
        _issuesTab = Ui.Button("Known Issues", () => SwitchTab(issues: true), "Review chronic model/engine flaws discovered by your shop (+15% diagnosis)");
        Body.AddChild(Ui.Row(8, _makersTab, _issuesTab));
        Body.AddChild(new HSeparator());

        // Mode 1: Automakers split pane.
        _makersView = Ui.Row(10);
        Body.AddChild(_makersView);

        var leftScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(246, 420),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _makerListBox = Ui.Column(4);
        leftScroll.AddChild(_makerListBox);
        _makersView.AddChild(leftScroll);

        var rightScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(490, 420),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _makerDetailBox = Ui.Column(6);
        _makerDetailBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rightScroll.AddChild(_makerDetailBox);
        _makersView.AddChild(rightScroll);

        // Mode 2: Known Issues notebook.
        _issuesView = new ScrollContainer
        {
            Visible = false,
            CustomMinimumSize = new Vector2(744, 420),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _issuesListBox = Ui.Column(8);
        _issuesListBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _issuesView.AddChild(_issuesListBox);
        Body.AddChild(_issuesView);
    }

    private void SwitchTab(bool issues)
    {
        _showIssues = issues;
        _makersView.Visible = !issues;
        _issuesView.Visible = issues;
        _signature = string.Empty;
    }

    protected override void Refresh()
    {
        var catalog = _session.Sim.State.Catalog;
        _makersTab.Text = $"Automakers ({catalog.Manufacturers.Count})";
        _issuesTab.Text = $"Known Issues ({catalog.KnownIssues.Count})";
        _makersTab.Modulate = !_showIssues ? UiTheme.Accent : Colors.White;
        _issuesTab.Modulate = _showIssues ? UiTheme.Accent : Colors.White;

        if (string.IsNullOrEmpty(_selectedMakerId) || catalog.FindManufacturer(_selectedMakerId) is null)
        {
            _selectedMakerId = catalog.Manufacturers.FirstOrDefault()?.Id ?? string.Empty;
        }

        int observedTotal = catalog.KnownIssues.Values.Sum(k => k.ObservedCases);
        string sig = $"{_showIssues}|{_selectedMakerId}|{catalog.CurrentIndustryYear}|{catalog.Manufacturers.Count}|{catalog.KnownIssues.Count}|{observedTotal}";
        if (sig == _signature)
        {
            return;
        }

        _signature = sig;
        if (_showIssues)
        {
            RefreshKnownIssues(catalog);
        }
        else
        {
            RefreshMakers(catalog);
        }
    }

    private void RefreshMakers(WorldCatalog catalog)
    {
        ClearChildren(_makerListBox);
        ClearChildren(_makerDetailBox);

        foreach (var maker in catalog.Manufacturers.OrderBy(m => m.IsOrphan).ThenBy(m => m.Name))
        {
            string tag = maker.IsOrphan ? $" (Defunct '{maker.DefunctYear % 100:00})" : $" ({maker.Origin})";
            string id = maker.Id;
            var btn = Ui.Button($"{maker.Name}{tag}", () =>
            {
                _selectedMakerId = id;
                _signature = string.Empty;
            });
            btn.Alignment = HorizontalAlignment.Left;
            btn.CustomMinimumSize = new Vector2(236, 0);
            btn.ClipText = true;
            btn.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            if (id == _selectedMakerId)
            {
                btn.Modulate = UiTheme.Accent;
            }
            else if (maker.IsOrphan)
            {
                btn.Modulate = UiTheme.Muted;
            }

            _makerListBox.AddChild(btn);
        }

        if (catalog.FindManufacturer(_selectedMakerId) is not { } selected)
        {
            return;
        }

        string status = selected.IsOrphan
            ? $"Bankrupt in {selected.DefunctYear} — Orphan Brand (scarcer parts, {DealershipTycoon.Sim.Inventory.MarketGuide.DefaultOrphanDiscount:P0} lower book value)"
            : $"Founded {selected.FoundedYear} — Active ({selected.Origin})";
        _makerDetailBox.AddChild(Ui.Label(selected.Name, Colors.White, 18));
        _makerDetailBox.AddChild(Ui.Label(status, selected.IsOrphan ? UiTheme.Accent : UiTheme.Muted, 13));
        _makerDetailBox.AddChild(Ui.Label(
            $"Standing: {FormatStanding(selected.Reputation)} · Engineering: {FormatEngineering(selected.EngineeringBudget)} · Philosophy: {FormatPhilosophy(selected.CostCuttingBias)}",
            UiTheme.Muted, 13));

        _makerDetailBox.AddChild(new HSeparator());
        _makerDetailBox.AddChild(Ui.Label("Shared Engine Families", UiTheme.Accent, 14));
        var engines = catalog.Engines.Values
            .Where(e => e.ManufacturerId == selected.Id && e.LastYear >= catalog.CurrentIndustryYear - 6)
            .OrderByDescending(e => e.LastYear)
            .ThenBy(e => e.DisplacementL)
            .ToList();
        foreach (var eng in engines)
        {
            string line = $"{eng.Name} ({eng.FirstYear}–{eng.LastYear}): {eng.Layout}, {eng.Horsepower} hp, {eng.PeakTorqueLbFt} lb-ft, "
                          + $"{eng.BlockMaterial}/{eng.HeadMaterial}, {eng.TimingDrive} {(eng.IsInterference ? "Interf." : "Non-Interf.")}, {eng.FuelDelivery}";
            var lbl = Ui.Label(line, null, 12);
            lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            lbl.CustomMinimumSize = new Vector2(464, 0);
            _makerDetailBox.AddChild(lbl);
        }

        _makerDetailBox.AddChild(new HSeparator());
        _makerDetailBox.AddChild(Ui.Label("Transmissions", UiTheme.Accent, 14));
        foreach (var trn in catalog.Transmissions.Values
                     .Where(t => t.ManufacturerId == selected.Id && t.LastYear >= catalog.CurrentIndustryYear - 6)
                     .OrderByDescending(t => t.LastYear))
        {
            _makerDetailBox.AddChild(Ui.Label(
                $"{trn.Name} ({trn.FirstYear}–{trn.LastYear}) · Rated {trn.TorqueCapacityLbFt} lb-ft · Cooler: {(trn.HasExternalCooler ? "Yes" : "No")}",
                null, 12));
        }

        _makerDetailBox.AddChild(new HSeparator());
        _makerDetailBox.AddChild(Ui.Label("Recent Models & Specs", UiTheme.Accent, 14));
        var recentSpecs = catalog.ModelYearSpecs
            .Where(s => s.ManufacturerId == selected.Id && s.Year >= catalog.CurrentIndustryYear - 4)
            .OrderByDescending(s => s.Year)
            .ThenBy(s => s.ModelId)
            .Take(12)
            .ToList();
        foreach (var sp in recentSpecs)
        {
            string modelName = catalog.FindModel(sp.ModelId)?.Name ?? sp.ModelId;
            string drivetrain = catalog.FindChassis(sp.ChassisId)?.Drivetrain.ToString() ?? "";
            _makerDetailBox.AddChild(Ui.Label(
                $"{sp.Year} {modelName} ({drivetrain}) — {sp.Horsepower} hp, 0–60 {sp.ZeroToSixtySec:0.0}s, {sp.CombinedMpg:0.0} mpg, MSRP {Ui.Money(sp.Msrp)}",
                null, 12));
        }
    }

    private void RefreshKnownIssues(WorldCatalog catalog)
    {
        ClearChildren(_issuesListBox);

        if (catalog.KnownIssues.Count == 0)
        {
            var empty = Ui.Label(
                $"No chronic manufacturer defects uncovered yet.\nWhen your recon techs diagnose and repair recurring factory flaws on specific model/engine families, they will be logged here—granting a permanent +{DiagnosticEngine.KnownIssueAccuracyBonus:P0} diagnostic accuracy bonus.",
                UiTheme.Muted, 14);
            empty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            empty.CustomMinimumSize = new Vector2(690, 0);
            _issuesListBox.AddChild(empty);
            return;
        }

        foreach (var record in catalog.KnownIssues.Values.OrderByDescending(k => k.ObservedCases).ThenBy(k => k.DiscoveredDay))
        {
            if (catalog.FindQuirk(record.QuirkId) is not { } quirk)
            {
                continue;
            }

            string partName = _session.Content.VehicleParts[(int)quirk.TargetPartId].Name;
            string familyInfo = quirk.Scope switch
            {
                QuirkScope.Engine => catalog.FindEngine(quirk.TargetFamilyId) is { } e
                    ? $"{catalog.FindManufacturer(e.ManufacturerId)?.Name} {e.Name}"
                    : quirk.TargetFamilyId,
                QuirkScope.Transmission => catalog.FindTransmission(quirk.TargetFamilyId) is { } t
                    ? $"{catalog.FindManufacturer(t.ManufacturerId)?.Name} {t.Name}"
                    : quirk.TargetFamilyId,
                _ => catalog.FindChassis(quirk.TargetFamilyId) is { } c
                    ? $"{catalog.FindManufacturer(c.ManufacturerId)?.Name} {c.Name}"
                    : quirk.TargetFamilyId,
            };

            string text = $"[{quirk.Severity}] {quirk.Name}  —  {familyInfo}\n"
                          + $"Part: {partName}  ·  Affected Years: {quirk.StartYear}–{quirk.EndYear}  ·  "
                          + $"Peak Failure Window: {Ui.Miles(quirk.TriggerMileageStart)}–{Ui.Miles(quirk.TriggerMileageEnd)}\n"
                          + $"Source: {record.Source} · Cases seen: {record.ObservedCases} · Shop Bonus: +{DiagnosticEngine.KnownIssueAccuracyBonus:P0} diagnosis accuracy";
            var label = Ui.Label(text, quirk.Severity == QuirkSeverity.Major ? UiTheme.Accent : Colors.White, 13);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(690, 0);
            _issuesListBox.AddChild(label);
            _issuesListBox.AddChild(new HSeparator());
        }
    }

    private static string FormatStanding(double rep) => rep switch
    {
        >= 0.72 => "Respected",
        >= 0.50 => "Established",
        >= 0.34 => "Mixed",
        _ => "Troubled",
    };

    private static string FormatEngineering(double rAndD) => rAndD switch
    {
        >= 0.72 => "Advanced",
        >= 0.48 => "Solid",
        _ => "Conventional",
    };

    private static string FormatPhilosophy(double costCut) => costCut switch
    {
        >= 0.52 => "Value-Engineered",
        <= 0.30 => "Overbuilt",
        _ => "Balanced",
    };

    private static void ClearChildren(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
