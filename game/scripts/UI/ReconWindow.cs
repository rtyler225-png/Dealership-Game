using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;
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

    private GameSession _session = null!;
    private Label _summary = null!;
    private Label _delays = null!;
    private Button _reviewBatch = null!;
    private Button _queueMenu = null!;
    private (string Reason, int[] Ids)[] _delayGroups = [];
    private Label _toolsSummary = null!;
    private VBoxContainer _plansBox = null!;
    private string _plansSignature = "__init__";
    private (int CarId, PartId Part)? _comparePart;
    private IReadOnlyList<RepairMethodQuote> _methods = [];

    private Label _progressSummary = null!;
    private readonly Dictionary<RepairMove, Button> _moves = [];
    private Label _moveHint = null!;
    private Control _moveBar = null!;
    private int[] _waiting = [];
    private Button _openStaff = null!, _openBuild = null!, _openParts = null!;
    private Button _queueActions = null!;
    private Button _assignMechanic = null!;
    private Tree _queue = null!;
    private ColumnChooser _queueColumns = null!;
    private ScrollContainer _detailScroll = null!;
    private readonly Dictionary<int, TreeItem> _queueItems = [];
    private int _selectedCar;
    private ReconStage? _openStaffStage;
    private bool _rebuildingQueue;
    private string _queueKey = "";
    private DealershipTycoon.Sim.Simulation? _lastSim;

    public void Bind(GameSession session)
    {
        _session = session;
        session.WindowShowRequested += name =>
        {
            if (name == "recon") { HideBatch(); _selectedCar = session.SelectedCarId; _queueKey = "__init__"; _plansSignature = "__init__"; }
        };
        BuildFrame("Repairs", new Vector2(1300, 0));
        _summary = Ui.Text("", 740, UiTheme.Muted, 14);
        _summary.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _reviewBatch = UiTheme.Primary(Ui.Button("Review approvals…", () => OpenBatch(null),
            "Review pending plans with your queue picks selected. Set a budget before approving."));
        _queueMenu = Ui.ActionsButton(OpenQueueActions);
        _queueMenu.Text = "Queue actions ▾";
        _queueMenu.TooltipText = "Pick jobs by delay or reservation, or take waiting cars out of line.";
        _shopHeader = Ui.Row(10, _summary, _queueMenu, _reviewBatch);
        Body.AddChild(_shopHeader);
        _delays = Ui.Text("", 740, UiTheme.Muted, 13);
        Body.AddChild(_delays);
        _queue = Ui.DataList("repairs", ["Car", "Status", "Repair bill", "Line", "Days on lot", "Labor left",
                "Repair advantage", "After repairs", "As-is gross", "Dealer gross", "Parts days", "Mechanic"],
            [208, 140, 112, 60, 98, 104, 154, 126, 114, 118, 99, 158],
            new Vector2(560, 430), () => { _queueKey = "__init__"; Refresh(); }, out _queueColumns, defaultColumns: 6);
        _queue.ItemSelected += () =>
        {
            if (_rebuildingQueue) return;
            if (_queue.GetSelected() is { } item)
            {
                int id = (int)item.GetMetadata(0);
                if (_selectedCar == id) return;
                _selectedCar = id;
                _plansSignature = "__init__";
                Refresh();
            }
        };
        Ui.OnRowContextClick(_queue, OpenQueueMenu);
        Ui.OnRowDoubleClick(_queue, id => CarActions.OpenInCars(_session, id.AsInt32(), "recon", id.AsInt32()));
        session.RepairsRequested += id =>
        {
            session.ShowWindow("recon");
            SelectRepair(id);
            Ui.RevealListRow(_queue, id);
        };
        _plansBox = Ui.Column(8);
        _plansBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _progressSummary = Ui.Text("", 275, null, 14);
        _queueActions = Ui.Button("Take this car out of line", () =>
        {
            if (Ui.TableSelection(_queue).Picked.Count == 0)
                _session.Issue(new PullCarsFromRepairLineCommand([_selectedCar]));
            else if (PickedJobs() is { Length: > 0 } jobs)
                _session.RequestConfirm(RemovalPrompt(jobs.Length), () => RemoveJobs(jobs));
        }, "Remove waiting cars from the repair line. Started jobs are skipped.");
        _moveHint = Ui.Text("", 420, UiTheme.Muted, 13);
        Button MoveButton(string text, RepairMove move, string tip) =>
            _moves[move] = Ui.Button(text, () => MoveJobs(move), tip);
        _moveBar = Ui.Column(4, _moveHint, Ui.WrappingRow(6,
            MoveButton("Front", RepairMove.Front, "Move selected jobs to the front in line order."),
            MoveButton("Earlier", RepairMove.Earlier, "Move each selected group up one place."),
            MoveButton("Later", RepairMove.Later, "Move each selected group down one place."),
            MoveButton("Back", RepairMove.Back, "Move selected jobs to the back in line order."),
            MoveButton("Oldest stock first", RepairMove.OldestStockFirst, "Reorder selected places by days on lot. Press Ctrl+A for the entire line.")));
        Ui.TableSelection(_queue).Changed += RefreshMoves;
        _openStaff = Ui.Button("Open Staff", () => session.FollowLink("recon", "staff", () =>
        {
            if (_openStaffStage == ReconStage.NoTech) session.ShowStaffCandidates();
            else session.ShowWindow("staff");
        }));
        _openBuild = Ui.Button("Open Build mode", () => { session.SetMode(InteractionMode.Build); Close(); });
        _assignMechanic = Ui.Button("Assign mechanic", OpenMechanics,
            "Compare assigned labor now and with these picks. Includes pending plans and inspections, excludes waits and undiscovered work. Any mechanic releases reservations.");
        var details = Ui.Column(8, Ui.Callout(Ui.Column(6, _progressSummary, _assignMechanic, _openStaff, _openBuild, _queueActions), UiTheme.Accent), _plansBox);
        _shopSplit = Ui.ListAndDetails(Ui.Column(6, _queue, _moveBar), details, 515, 470, out _detailScroll, minimumDetailsWidth: 435);
        Body.AddChild(_shopSplit);
        Body.AddChild(BuildBatch());
        session.RepairBatchRequested += ids =>
        {
            session.ShowWindow("recon");
            Refresh();
            OpenBatch(ids);
        };
        bool settings = OS.GetCmdlineUserArgs().Contains("--shop-settings");
        details.AddChild(Ui.Section("Shop tools and parts stock", settings, out var equipment));
        _toolsSummary = Ui.Text("", 275, UiTheme.Muted, 13);
        equipment.AddChild(_toolsSummary);
        _openParts = Ui.Button("Open parts stock", () => session.FollowLink("recon", "market", () => session.ShowMarketTab(true)), "Buy spare parts to keep on your shelves");
        equipment.AddChild(_openParts);
        details.AddChild(Ui.Row(8, Ui.Text("Default repairs and spending limits are in Store policies.", 235, UiTheme.Muted, 13),
            Ui.Button("Open Policies", () => session.FollowLink("recon", "policies", () => session.ShowPoliciesTab("Repairs")), "Rules for the whole store (P)")));
    }

    private void OpenQueueActions(Vector2 position)
    {
        var sim = _session.Sim;
        var options = new List<ContextOption>();
        var selection = Ui.TableSelection(_queue);
        void Pick(string label, int[] ids)
        {
            if (ids.Length == 0) return;
            options.Add(new($"Pick {ids.Length} {label}", () =>
            {
                if (_session.Sim != sim) return;
                Refresh();
                var current = ids.Where(_queueItems.ContainsKey).ToArray();
                selection.Set(current.Select(id => id.ToString()));
                if (current.Length == 0) return;
                SelectRepair(current[0]);
                Ui.RevealListRow(_queue, current[0]);
            }));
        }
        Pick("in the shop and line", _queueItems.Keys.ToArray());
        Pick("in line", _waiting);
        foreach (var group in _delayGroups) Pick(group.Reason, group.Ids);
        Pick("reserved for a mechanic", _queueItems.Keys.Where(id => sim.FindCar(id)?.RepairMechanicId != null).ToArray());
        if (selection.Picked.Count > 0) options.Add(new("Clear picks", () => selection.Set([])));
        void Remove(string label, int[] ids) =>
            options.Add(new(label, () => RemoveJobs(ids), Confirmation: RemovalPrompt(ids.Length)));
        var picked = PickedJobs();
        if (_waiting.Length > 0 && (selection.Picked.Count == 0 || picked.Length > 0))
        {
            options.Add(ContextOption.Separator);
            if (picked.Length > 0) Remove($"Take {picked.Length} selected out of line…", picked);
            else Remove($"Clear waiting line ({_waiting.Length})…", _waiting);
        }
        if (options.Count > 0) _session.ShowContextMenu(position, options);
    }

    private int[] AssignmentTargets()
    {
        var sim = _session.Sim;
        var picked = Ui.TableSelection(_queue).Picked;
        return _queueItems.Keys.Where(id => picked.Count == 0 ? id == _selectedCar : picked.Contains(id.ToString()))
            .Where(id => sim.FindCar(id) is { } car && sim.CanAssignRepairMechanic(car)).ToArray();
    }

    private void OpenMechanics()
    {
        var sim = _session.Sim;
        var ids = AssignmentTargets();
        if (ids.Length == 0) return;
        void Assign(ISimCommand command)
        {
            if (_session.Sim != sim) return;
            _session.Issue(command);
            sim.ProcessCommands();
            Refresh();
        }
        var preview = sim.PreviewRepairAssignments(ids);
        var options = new List<ContextOption> { new("Any mechanic", () => Assign(new AssignRepairMechanicCommand(ids, null))) };
        foreach (var load in preview.Loads.OrderBy(l => l.WithAllTicks).ThenBy(l => l.Mechanic.Name))
        {
            var tech = load.Mechanic;
            int reserved = sim.Cars.Values.Count(c => c.RepairMechanicId == tech.Id);
            string specialty = tech.Specialty == StaffSpecialty.None ? "" : $" · {StaffWindow.SpecialtyName(tech)}";
            options.Add(new($"{tech.Name} · {StaffWindow.Activity(sim, tech)}{specialty} · Diagnosis {tech.DiagnosticsSkill} · Repairs {tech.RepairSkill} · {reserved} reserved · Labor {LaborTime(load.CurrentTicks)} → {LaborTime(load.WithAllTicks)}",
                () => Assign(new AssignRepairMechanicCommand(ids, tech.Id))));
        }
        if (ids.Length > 1 && preview.Loads.Length > 1)
        {
            var changed = preview.Loads.Where(l => l.Picks > 0 || l.CurrentTicks != l.BalancedTicks)
                .OrderByDescending(l => l.BalancedTicks).ToArray();
            var lines = changed.Take(10)
                .Select(l => $"{l.Mechanic.Name} · {l.Picks} selected · {LaborTime(l.CurrentTicks)} → {LaborTime(l.BalancedTicks)}");
            string message = $"Balance {ids.Length} jobs by estimated labor?\n" + string.Join("\n", lines)
                + (changed.Length > 10 ? $"\nAnd {changed.Length - 10} more mechanics." : "")
                + "\nIncludes pending plans. Excludes waits and repairs not yet diagnosed.\nOnly selected reservations change. Queue order stays the same.";
            options.Add(new("Balance selected jobs…", () => Assign(new BalanceRepairJobsCommand(preview.Assignments)),
                Confirmation: message));
        }
        _session.ShowContextMenu(_assignMechanic.GetGlobalRect().Position + new Vector2(0, _assignMechanic.Size.Y), options);
    }

    private static string RemovalPrompt(int count) =>
        $"Cancel repairs for {count} {(count == 1 ? "car" : "cars")} in line? Cars that have already started work will stay in the shop.";

    private void RemoveJobs(int[] ids)
    {
        _session.Issue(new PullCarsFromRepairLineCommand(ids));
        _session.Sim.ProcessCommands();
        Refresh();
    }

    private int[] PickedJobs()
    {
        var picked = Ui.TableSelection(_queue).Picked;
        return _waiting.Where(id => picked.Contains(id.ToString())).ToArray();
    }

    private void RefreshMoves()
    {
        int assignable = AssignmentTargets().Length;
        _assignMechanic.Visible = assignable > 0 && _session.Sim.Staff.Any(s => s.Role == "recon_tech");
        _assignMechanic.Text = $"Assign mechanic to {assignable} {(assignable == 1 ? "job" : "jobs")}";
        var jobs = PickedJobs();
        bool hasPicks = Ui.TableSelection(_queue).Picked.Count > 0;
        _queueActions.Visible = hasPicks ? jobs.Length > 0 :
            _session.Sim.FindCar(_selectedCar) is { } car && _session.Sim.CanPullFromRepairLine(car);
        _queueActions.Text = hasPicks ? $"Take {jobs.Length} selected out of line…" : "Take this car out of line";
        _moveBar.Visible = _waiting.Length > 1;
        if (!_moveBar.Visible) return;
        int excluded = Ui.TableSelection(_queue).Picked.Count - jobs.Length;
        _moveHint.Text = jobs.Length == 0 ? "Select waiting cars to change the line. Ctrl+A selects all."
            : $"{jobs.Length} selected in line. " + (excluded > 0 ? $"{excluded} outside the line excluded." : "Sorting columns only changes the view.");
        _moves[RepairMove.Front].Disabled = _moves[RepairMove.Earlier].Disabled = _waiting.Take(jobs.Length).SequenceEqual(jobs);
        _moves[RepairMove.Back].Disabled = _moves[RepairMove.Later].Disabled = _waiting.TakeLast(jobs.Length).SequenceEqual(jobs);
        _moves[RepairMove.OldestStockFirst].Disabled = jobs.SequenceEqual(jobs.OrderBy(id => _session.Sim.FindCar(id)?.AcquiredDay));
    }

    private void MoveJobs(RepairMove move)
    {
        var jobs = PickedJobs();
        if (jobs.Length == 0) return;
        _session.Issue(new MoveRepairsCommand(jobs, move));
        _session.Sim.ProcessCommands();
        Refresh();
        Ui.RevealListRow(_queue, jobs.Contains(_selectedCar) ? _selectedCar : jobs[0]);
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        int id = sourceRow ?? _selectedCar;
        var restoreQueue = Ui.CaptureTableReturn(_queue);
        int detailScroll = _detailScroll.ScrollVertical;
        return () =>
        {
            SelectRepair(id);
            restoreQueue();
            Ui.RestoreDetailScroll(_detailScroll, detailScroll);
        };
    }

    private void SelectRepair(int carId)
    {
        if (_session.Sim.FindCar(carId) is null) return;
        _selectedCar = carId;
        if (_queueItems.TryGetValue(carId, out var item)) item.Select(0);
        _plansSignature = "__init__";
        Refresh();
    }

    private void OpenQueueMenu(int id, Vector2 position)
    {
        var sim = _session.Sim;
        if (sim.FindCar(id) is not { } car) return;

        var options = new List<ContextOption>
        {
            new("Review repair work", () => SelectRepair(id)),
            new("Show on lot", () => _session.LocateCar(id)),
            new("Open in Cars", () => CarActions.OpenInCars(_session, id, "recon", id)),
        };
        var picks = Ui.TableSelection(_queue).Picked;
        if (picks.Count > 1 && picks.Contains(id.ToString()))
        {
            var jobs = PickedJobs();
            if (jobs.Length > 0)
            {
                options.Add(new($"Take {jobs.Length} selected out of line…", () => RemoveJobs(jobs),
                    Confirmation: RemovalPrompt(jobs.Length)));
                options.Add(new($"Move {jobs.Length} selected to front", () =>
                    _session.Issue(new MoveRepairsCommand(jobs, RepairMove.Front))));
            }
            var selected = _queueItems.Keys.Where(key => picks.Contains(key.ToString())).Select(sim.FindCar).OfType<Car>().ToArray();
            var plans = selected.Where(c => c.ActiveReconPlan?.AwaitingApproval == true).Select(c => c.Id).ToArray();
            if (plans.Length > 0) options.Add(new($"Review {plans.Length} selected approvals…", () => OpenBatch(plans)));
            var skip = selected.Where(sim.CanSkipRepairs).Select(c => c.Id).ToArray();
            if (skip.Length > 0) options.Add(new($"Skip repairs on {skip.Length} selected…", () =>
                _session.Issue(new SkipRepairsOnCarsCommand(skip)), Confirmation: $"Skip repairs on {skip.Length} cars and sell them as they are?"));
        }
        else
        {
            if (sim.CanPullFromRepairLine(car))
                options.Add(new("Take out of repair line", () => _session.Issue(new PullCarsFromRepairLineCommand([id]))));
            if (sim.CanPrioritizeRepair(car))
                options.Add(new("Move to front of repair line", () => _session.Issue(new PrioritizeRepairCommand(id))));
            if (car.ActiveReconPlan is { AwaitingApproval: true } plan)
                options.Add(new($"Approve repairs · {Ui.Money(plan.EstimatedTotalCost)}", () => _session.Issue(new ApproveReconPlanCommand(id))));
            if (sim.ArbitrableDefect(car) is not null)
                options.Add(new("Return to auction", () => _session.Issue(new FileArbitrationCommand(id))));
            if (sim.CanSkipRepairs(car))
                options.Add(new("Skip repairs and sell as it is", () => _session.Issue(new SkipRepairsOnCarsCommand([id]))));
        }
        _session.ShowContextMenu(position, options);
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        if (!ReferenceEquals(sim, _lastSim))
        {
            _lastSim = sim; _queueKey = "__init__"; _plansSignature = "__init__";
            HideBatch();
            _comparePart = null;
            _selectedCar = _session.SelectedCarId;
        }
        if (_batchPage.Visible) { RefreshBatch(); return; }
        var statuses = sim.ReconStatuses(out var capacity);
        var byCar = statuses.ToDictionary(s => s.CarId);

        {
            var tools = DealershipTycoon.Sim.Vehicles.DiagnosticEngine.CollectBayToolTags(sim);
            int partsCap = DealershipTycoon.Sim.Parts.PartsMarketState.PartsCapacity(sim);
            string equipLine = tools.Count == 0
                ? "Diagnostic tools: none yet (buy them in Build mode so your mechanics guess wrong less often)"
                : "Tools in the shop: " + string.Join(", ", tools.OrderBy(t => t).Select(FormatToolTag));
            _toolsSummary.Text = $"{equipLine}\nParts · {sim.PartsMarket.TotalStockUnits} available · {DealershipTycoon.Sim.Parts.PartsMarketState.ReservedKits(sim)} reserved · {partsCap} spaces";
            _openParts.Visible = IntroCards.MarketOpen(sim);
        }

        var cars = statuses.Select(status => status.CarId)
            .Concat(sim.Cars.Values.Where(c => c.ActiveReconPlan is not null).Select(c => c.Id))
            .Distinct().Select(sim.FindCar).OfType<Car>()
            .OrderByDescending(c => c.ActiveReconPlan?.AwaitingApproval == true).ToList();
        _waiting = sim.WaitingRepairIds().ToArray();
        var positions = _waiting.Select((id, i) => (id, place: i + 1)).ToDictionary(x => x.id, x => x.place);
        _summary.Text = $"In the shop: {cars.Count(c => c.Status == CarStatus.InRecon)}. In line: {_waiting.Length}. Need your OK: {cars.Count(c => c.ActiveReconPlan?.AwaitingApproval == true)}. "
            + $"Mechanics on shift: {capacity.OnShift}/{capacity.Mechanics}. Free lifts: {capacity.FreeLifts}/{capacity.UsableLifts}.";
        var awaiting = cars.Where(c => c.ActiveReconPlan?.AwaitingApproval == true).ToList();
        string? Delay(Car c) => c.ActiveReconPlan?.AwaitingApproval == true ? "pending approval"
            : c.WaitingForPartsUntilDay > sim.Today ? "waiting for parts"
            : byCar.GetValueOrDefault(c.Id)?.Stage switch
            {
                ReconStage.NoBay => "without a working bay",
                ReconStage.NoTech => "without a mechanic",
                ReconStage.NoTechOnShift => "waiting for shift start",
                ReconStage.AfterHours => "waiting for opening",
                ReconStage.WaitingForLift => "waiting for a lift",
                ReconStage.WaitingForTech => "waiting for a mechanic",
                ReconStage.WaitingForAssignedTech => "waiting for their assigned mechanic",
                ReconStage.WaitingForCar => "unavailable",
                ReconStage.OnBreak => "paused for a break",
                _ => null,
            };
        _delayGroups = cars.GroupBy(Delay).Where(g => g.Key != null).OrderByDescending(g => g.Count())
            .Select(g => (g.Key!, g.Select(c => c.Id).ToArray())).ToArray();
        _delays.Visible = _delayGroups.Length > 0;
        _delays.Text = string.Join("  ·  ", _delayGroups.Select(g => $"{g.Ids.Length} {g.Reason}"));
        _queueMenu.Visible = cars.Count > 0;
        _reviewBatch.Visible = awaiting.Count > 0;
        string queueKey = string.Join(',', cars.Select(c => c.Id));
        if (queueKey != _queueKey)
        {
            var position = _queueKey == "__init__" ? default : Ui.CaptureListPosition(_queue);
            _rebuildingQueue = true;
            _queueKey = queueKey; _queue.Clear(); _queueItems.Clear(); var root = _queue.CreateItem();
            if (cars.All(c => c.Id != _selectedCar)) _selectedCar = cars.FirstOrDefault(c => c.Id == _session.SelectedCarId)?.Id ?? cars.FirstOrDefault()?.Id ?? 0;
            foreach (var car in cars)
            {
                var item = _queue.CreateItem(root); item.SetMetadata(0, car.Id); _queueItems[car.Id] = item;
                if (car.Id == _selectedCar) item.Select(0);
            }
            _rebuildingQueue = false;
            Ui.RestoreTableSelection(_queue);
            Ui.RestoreListPosition(_queue, position);
            _plansSignature = "__init__";
        }
        RepairForecast? selectedForecast = null;
        ReconRoiEstimate? selectedQuote = null;
        bool showEstimates = Enumerable.Range(6, 5).Any(i => _queueColumns.Slot(i) >= 0);
        foreach (var car in cars)
        {
            var item = _queueItems[car.Id];
            string step = car.ActiveReconPlan?.AwaitingApproval == true ? "Needs your OK"
                : car.WaitingForPartsUntilDay > sim.Today ? "Waiting for parts"
                : byCar.TryGetValue(car.Id, out var status) ? StepText(status) : "Plan ready";
            _queueColumns.Set(item, 0, Ui.ShortCarName(sim.Describe(car), car.Year, car.IsFactoryNew), tip: sim.Describe(car));
            _queueColumns.Wrap(item, 0);
            string? mechanic = car.RepairMechanicId is { } id ? sim.FindStaff(id)?.Name : null;
            var working = byCar.GetValueOrDefault(car.Id)?.TechName;
            _queueColumns.Set(item, 11, working ?? mechanic ?? "—", tip: working != null ? $"Working on this car: {working}"
                : mechanic != null ? $"Reserved for {mechanic}" : "No mechanic assigned.");
            _queueColumns.Set(item, 1, mechanic is null ? ShortStep(step) : $"• {ShortStep(step)}",
                tip: mechanic is null ? step : $"{step} · Reserved for {mechanic}");
            var plan = car.ActiveReconPlan;
            long left = plan?.Items.Where(i => !i.Completed && i.Tier != RepairTier.Skip).Sum(i => i.EstimatedCost) ?? 0;
            _queueColumns.Set(item, 2, plan is not null ? Ui.Money(left)
                : car.Status == CarStatus.InRecon ? "Inspecting" : "Not known yet",
                tip: "Estimated remaining repairs before cleaning. Includes parts from stock.", sortValue: plan is null ? -1L : left);
            if (showEstimates || car.Id == _selectedCar)
            {
                var quote = plan is null ? null : sim.Guide.EstimateReconRoi(sim, car);
                if (car.Id == _selectedCar) selectedQuote = quote;
                if (showEstimates)
                {
                    void Profit(int column, long? amount, string tip) =>
                        _queueColumns.Set(item, column, amount is long value ? Ui.SignedMoney(value) : "—",
                            tip: tip, sortValue: amount ?? long.MinValue);
                    Profit(6, quote?.RepairAdvantage, "Estimated extra gross over the better of as-is retail and a dealer sale.");
                    Profit(7, quote?.ProjectedRetailProfit, "Estimated gross at guide after remaining work, cleaning and interest.");
                    Profit(8, quote?.UnrepairedRetailProfit, "Estimated gross at today's guide with two days of interest.");
                    Profit(9, quote?.ImmediateWholesaleProfit, "Current dealer offer less total invested.");
                    _queueColumns.Set(item, 10, quote?.EstLeadDays.ToString() ?? "—", sortValue: quote?.EstLeadDays ?? -1);
                }
            }
            _queueColumns.Set(item, 3, positions.TryGetValue(car.Id, out int place) ? place.ToString() : "—",
                tip: "Position among waiting jobs. Mechanics skip unavailable cars.", sortValue: place);
            int days = car.DaysInStock(sim.Today);
            _queueColumns.Set(item, 4, days.ToString(), sortValue: days);
            var forecast = sim.ForecastRepair(car);
            if (car.Id == _selectedCar) selectedForecast = forecast;
            _queueColumns.Set(item, 5, LaborTime(forecast.LaborTicks), tip: ForecastText(forecast), sortValue: forecast.LaborTicks);
        }

        var selectedStatus = byCar.GetValueOrDefault(_selectedCar);
        var selectedCar = sim.FindCar(_selectedCar);
        int partsDays = (selectedCar?.WaitingForPartsUntilDay ?? 0) - sim.Today;
        bool awaitingApproval = selectedCar?.ActiveReconPlan?.AwaitingApproval == true;
        ReconStage? stage = awaitingApproval || partsDays > 0 ? null : selectedStatus?.Stage;
        _progressSummary.Text = awaitingApproval
            ? "This repair plan needs your approval. Review the bill and repair methods before continuing."
            : partsDays > 0 ? $"Parts are due in {partsDays} day{(partsDays == 1 ? "" : "s")}. Work resumes when they arrive."
            : selectedStatus is not null
            ? WaitExplanation(selectedStatus.Stage)
                ?? $"{StepText(selectedStatus)}. Progress: {selectedStatus.Progress:P0}. Mechanic: {selectedStatus.TechName ?? "not assigned"}."
            : "Choose a car to review its repairs. Add cars through Fix it up in the Cars window.";
        _openStaffStage = stage;
        _openStaff.Visible = stage is ReconStage.NoTech or ReconStage.NoTechOnShift;
        _openBuild.Visible = stage == ReconStage.NoBay;
        if (positions.TryGetValue(_selectedCar, out int positionInLine))
            _progressSummary.Text = $"In line {positionInLine} of {_waiting.Length}. " + _progressSummary.Text;
        if (selectedForecast is not null) _progressSummary.Text += "\n" + ForecastText(selectedForecast);
        if (selectedCar?.RepairMechanicId is { } reserved && sim.FindStaff(reserved) is { } tech)
            _progressSummary.Text += $"\nReserved for {tech.Name} · {StaffWindow.Activity(sim, tech)}. Other mechanics skip this job.";
        RefreshMoves();
        if (_session.Runner.Speed == DealershipTycoon.Sim.Core.GameSpeed.Paused)
            _progressSummary.Text += " Time is paused: press Play to advance work.";
        RefreshPlans(selectedQuote);
    }

    private static string LaborTime(long ticks)
    {
        long minutes = (ticks + SimTime.TicksPerMinute - 1) / SimTime.TicksPerMinute;
        return minutes < 60 ? $"{minutes}m" : $"{minutes / 60}h {minutes % 60:00}m";
    }

    private string ForecastText(RepairForecast forecast)
    {
        string work = forecast.InspectionOnly ? "Inspection only" : "Repairs and cleaning";
        string duration = LaborTime(forecast.LaborTicks);
        if (forecast.FinishTick is not { } tick)
            return $"{work} · {duration} of {(forecast.Assigned ? "remaining" : "standard")} labor, excluding waits.";
        int days = (int)(tick / SimTime.TicksPerDay) - _session.Sim.Today;
        string when = days switch { 0 => "today", 1 => "tomorrow", _ => $"in {days} days" };
        long minutes = tick % SimTime.TicksPerDay / SimTime.TicksPerMinute;
        return $"{work} · {duration} left. Estimated finish {when} at {minutes / 60:00}:{minutes % 60:00} before any further delays.";
    }

    private void RefreshPlans(ReconRoiEstimate? quote)
    {
        var sim = _session.Sim;
        var planCars = sim.Cars.Values
            .Where(c => c.Id == _selectedCar && c.ActiveReconPlan is not null)
            .OrderByDescending(c => c.ActiveReconPlan!.AwaitingApproval)
            .ThenBy(c => c.Id)
            .ToList();

        bool group = Ui.TableSelection(_queue).Picked.Count > 1;
        string sig = group + string.Join(';', planCars.Select(c =>
        {
            var p = c.ActiveReconPlan!;
            return $"{c.Id}:{c.BuyersGuide}:{c.DiscloseProblems}:{sim.State.Rules.AsIsGoodwillLimit}:{sim.ArbitrableDefect(c)}:{sim.CanSkipRepairs(c)}:{sim.CanEditRepairMethods(c)}:{p.AwaitingApproval}:{p.EstimatedTotalCost}:{quote}:{c.FloorplanOwed}:{c.Status}:"
                   + string.Join(',', p.Items.Select(i => $"{(int)i.PartId}:{(int)i.Tier}:{i.Completed}:{(i.ManuallyEdited ? 1 : 0)}"));
        }));
        IReadOnlyList<RepairMethodQuote> methods = _comparePart is { } pick &&
            planCars.FirstOrDefault() is { } selected && selected.Id == pick.CarId
            ? sim.Guide.CompareRepairMethods(sim, selected, pick.Part) : [];
        if (methods.Count == 0) _comparePart = null;
        if (sig == _plansSignature && methods.SequenceEqual(_methods))
        {
            return;
        }

        _methods = methods;
        _plansSignature = sig;
        ClearChildren(_plansBox);

        if (planCars.Count == 0 || quote is null)
        {
            _plansBox.AddChild(Ui.Text("Repair plans appear after a mechanic inspects a car. Select a row to review that car.", 275, UiTheme.Muted, 13));
            return;
        }

        foreach (var car in planCars)
        {
            var plan = car.ActiveReconPlan!;
            string? arbitrable = sim.ArbitrableDefect(car);
            string alternative = quote.ImmediateWholesaleProfit > quote.UnrepairedRetailProfit ? "selling to a dealer" : "selling as-is at guide";
            string wait = quote.EstLeadDays switch { 0 => "", 1 => "1 day for parts and ", var n => $"{n} days for parts and " };
            var header = Ui.Column(6,
                Ui.Text(sim.Describe(car), 275, UiTheme.Accent, 18),
                Ui.Text($"Repair advantage · {Ui.SignedMoney(quote.RepairAdvantage)} vs {alternative}", 275,
                    quote.RepairAdvantage > 0 ? UiTheme.Positive : UiTheme.Accent, 15),
                Ui.Text($"Estimated gross at guide · {Ui.SignedMoney(quote.ProjectedRetailProfit)} after work at {Ui.Money(quote.ProjectedRetailValue)} · {Ui.SignedMoney(quote.UnrepairedRetailProfit)} as-is.", 275, null, 14),
                Ui.Text($"Dealer offer {Ui.Money(quote.ImmediateWholesaleValue)} · gross {Ui.SignedMoney(quote.ImmediateWholesaleProfit)} · cash after payoff {Ui.SignedMoney(quote.ImmediateWholesaleValue - car.FloorplanOwed)}.", 275, null, 14),
                Ui.Text($"Remaining work and cleaning ≈ {Ui.Money(quote.EstReconCost)}. Interest ≈ {Ui.Money(quote.EstCarryInterest)} for {wait}2 days to sell. Extra shop delays and warranty claims excluded.", 275, UiTheme.Muted, 13));
            if (arbitrable is not null)
            {
                int arbId = car.Id;
                string defectName = sim.Content.Defects.TryGet(arbitrable, out var def) ? def.Name : arbitrable;
                var arbBtn = UiTheme.Primary(Ui.Button("Return it to the auction", () => _session.Issue(new FileArbitrationCommand(arbId)),
                    $"The auction has to take it back and refund the {Ui.Money(car.PurchaseCost)} you bid. "
                    + $"You pay a {Ui.Money(_session.Content.Balance.Auction.ArbitrationFee)} fee and don't get back the buyer's fee, "
                    + $"interest or repairs. Open until day {car.ArbitrationUntilDay + 1}."));
                header.AddChild(Ui.Callout(Ui.Column(6,
                    Ui.Text($"The auction didn't mention its {defectName.ToLowerInvariant()}. You can still return it for a refund instead of paying for repairs.", 260, null, 13),
                    Ui.Row(0, arbBtn)), UiTheme.Accent));
            }
            var worn = plan.Items.Where(i => !i.Completed && !DiagnosticEngine.IsKnownBad(car.Part(i.PartId))).ToList();
            if (plan.AwaitingApproval)
            {
                header.AddChild(Ui.Text("Nothing starts until you approve. Check the parts below; Skip leaves a part as it is.", 275, UiTheme.Accent, 14));
                if (worn.Count > 0)
                {
                    header.AddChild(Ui.Text("Worn parts still work. Replacing them usually costs more than it adds to the price; it mostly helps a car you sell with a warranty.", 275, UiTheme.Muted, 13));
                }
                int id = car.Id;
                var approve = group ? Ui.Button("Review selected approvals…", () => OpenBatch(null))
                    : Ui.Button("Approve repairs", () => _session.Issue(new ApproveReconPlanCommand(id)));
                var sale = new SellPendingRepairCommand(id, quote.ImmediateWholesaleValue, car.FloorplanOwed, car.TotalInvested);
                string confirm = $"Sell {sim.Describe(car)} to a dealer for {Ui.Money(sale.Offer)}?\n"
                    + $"Gross {Ui.SignedMoney(quote.ImmediateWholesaleProfit)} · cash after payoff {Ui.SignedMoney(sale.Offer - sale.Payoff)}.\n"
                    + "This cancels the repairs and cannot be undone."
                    + (arbitrable is null ? "" : "\nYou will lose the option to return the car to auction.");
                header.AddChild(Ui.WrappingRow(6, arbitrable is null ? UiTheme.Primary(approve) : approve,
                    Ui.Button("Sell to dealer…", () => _session.RequestConfirm(confirm, () => _session.Issue(sale)))));
            }
            else if (plan.DeepTeardown)
            {
                header.AddChild(Ui.Label("Full inspection", UiTheme.Positive, 13));
            }

            var skipped = plan.Items.Where(i => !i.Completed && i.Tier == RepairTier.Skip).Select(i => i.PartId).ToArray();
            if (plan.AwaitingApproval && skipped.Length > 1)
            {
                int allId = car.Id;
                header.AddChild(Ui.Button($"Replace all {skipped.Length} skipped parts", () =>
                {
                    foreach (var part in skipped) _session.Issue(new SetReconPartTierCommand(allId, part, DiagnosticEngine.DefaultReplacement(part)));
                }));
            }

            if (sim.CanSkipRepairs(car))
            {
                int skipId = car.Id;
                header.AddChild(Ui.Button("Skip repairs", () => _session.Issue(new SkipRepairsOnCarsCommand([skipId])),
                    "Drop the rest of this plan. The car can be sold as it is."));
            }

            _plansBox.AddChild(header);

            bool editable = sim.CanEditRepairMethods(car);
            _plansBox.AddChild(Ui.Text(editable
                ? "Choose methods before parts are ordered or work starts. Skip leaves that repair undone."
                : "Methods are locked once parts are ordered or work starts. Unused kits return to stock if you cancel.", 275, UiTheme.Muted, 13));
            var headerPart = Ui.Label("Repair", UiTheme.Muted, 12);
            headerPart.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var headerCost = Ui.Label("Cost", UiTheme.Muted, 12);
            headerCost.CustomMinimumSize = new Vector2(54, 0);
            headerCost.HorizontalAlignment = HorizontalAlignment.Right;
            var headerMethod = Ui.Label("Method", UiTheme.Muted, 12);
            headerMethod.CustomMinimumSize = new Vector2(126, 0);
            _plansBox.AddChild(Ui.Row(8, headerPart, headerCost, headerMethod));

            foreach (var item in plan.Items)
            {
                string partNameOnly = sim.Content.VehicleParts[(int)item.PartId].Name;
                bool isBad = DiagnosticEngine.IsKnownBad(car.Part(item.PartId));
                string condText = item.Completed ? "Fixed" : isBad ? "Bad" : "Worn";
                Color condColor = item.Completed ? UiTheme.Positive : isBad ? UiTheme.Negative : UiTheme.Mixed;

                var partLabel = Ui.Text(partNameOnly, 115, UiTheme.TextPrimary, 13);
                partLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;

                var condLabel = Ui.Label(condText, condColor, 12);
                var metaRow = Ui.Row(6, condLabel);
                if (item.ManuallyEdited)
                {
                    var customTag = Ui.Label("Custom", UiTheme.Accent, 11);
                    customTag.TooltipText = "Manually chosen — store repair policy changes won't overwrite this part.";
                    customTag.MouseFilter = MouseFilterEnum.Pass;
                    metaRow.AddChild(customTag);
                }

                var costLabel = Ui.Label(item.Tier == RepairTier.Skip ? "$0" : Ui.Money(item.EstimatedCost),
                    item.Tier == RepairTier.Skip ? UiTheme.Muted : UiTheme.TextPrimary, 13);
                costLabel.CustomMinimumSize = new Vector2(54, 0);
                costLabel.HorizontalAlignment = HorizontalAlignment.Right;
                costLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;

                var leftCol = Ui.Column(2, partLabel, metaRow);
                leftCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;

                PanelContainer WrapCard(Control rowContent)
                {
                    var card = new PanelContainer();
                    var style = UiTheme.Box(new Color(0.13f, 0.16f, 0.20f, 0.92f), 8, 5);
                    style.BorderColor = UiTheme.PanelBorder;
                    style.SetBorderWidthAll(1);
                    card.AddThemeStyleboxOverride("panel", style);
                    card.AddChild(rowContent);
                    return card;
                }

                if (item.Completed || !editable)
                {
                    string method = FormatTier(item.Tier);
                    var methodLabel = Ui.Text(item.Completed ? $"Done ({method})" : item.StockKitCredit > 0 ? $"{method} · kit reserved" : method,
                        126, item.Completed ? UiTheme.Positive : UiTheme.Muted, 12);
                    methodLabel.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                    _plansBox.AddChild(WrapCard(Ui.Row(8, leftCol, costLabel, methodLabel)));
                }
                else
                {
                    int carId = car.Id;
                    var partId = item.PartId;
                    var choices = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(126, 28), SizeFlagsVertical = SizeFlags.ShrinkCenter };
                    choices.AddThemeFontSizeOverride("font_size", 13);
                    foreach (var tier in TierCycleOrder.Where(t => DiagnosticEngine.IsRepairTierAllowed(sim.Content, car, partId, t)))
                    {
                        choices.AddItem(FormatTier(tier), (int)tier);
                        if (tier == item.Tier) choices.Select(choices.ItemCount - 1);
                    }
                    void ApplyMethod(RepairTier tier)
                    {
                        _session.Issue(new SetReconPartTierCommand(carId, partId, tier));
                        _session.Sim.ProcessCommands();
                        Callable.From(Refresh).CallDeferred();
                    }
                    choices.ItemSelected += index => ApplyMethod((RepairTier)choices.GetItemId((int)index));
                    bool comparing = _comparePart == (carId, partId);
                    var compare = UiTheme.Ghost(Ui.Button(comparing ? "Hide options" : "Compare", () =>
                    {
                        _comparePart = comparing ? null : (carId, partId);
                        Callable.From(Refresh).CallDeferred();
                    }, $"Compare methods for {partNameOnly} without changing the plan."));
                    compare.AddThemeFontSizeOverride("font_size", 12);
                    compare.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
                    compare.Modulate = comparing ? UiTheme.Accent : UiTheme.Muted;
                    metaRow.AddChild(compare);
                    _plansBox.AddChild(WrapCard(Ui.Row(8, leftCol, costLabel, choices)));
                    if (comparing) ShowMethods(car, item.Tier, quote, ApplyMethod);
                }
            }
        }
    }

    private void ShowMethods(Car car, RepairTier current, ReconRoiEstimate baseline, Action<RepairTier> apply)
    {
        var box = Ui.Column(5, Ui.Text("Compare methods · Switching reprices the plan at today's rates. Cost and hours are for this part. Parts wait and gross change cover the whole car.", 310, UiTheme.Muted, 13));
        string terms = car.IsFactoryNew ? "Factory coverage" : car.BuyersGuide == BuyersGuide.Warranty30
            ? "30-day warranty" : $"As Is · Goodwill up to {Ui.Money(_session.Sim.State.Rules.AsIsGoodwillLimit)}";
        box.AddChild(Ui.Text($"Sale terms · {terms}", 310, UiTheme.Accent, 14));
        box.AddChild(Ui.Text("30-day comeback risk covers this part alone if sold immediately. Gross excludes claims.", 310, UiTheme.Muted, 13));
        var orderedMethods = _methods.OrderByDescending(m => m.Plan.ProjectedRetailProfit).ToList();
        for (int mi = 0; mi < orderedMethods.Count; mi++)
        {
            var option = orderedMethods[mi];
            var plan = option.Plan;
            long delta = plan.ProjectedRetailProfit - baseline.ProjectedRetailProfit;
            var button = Ui.Button(FormatTier(option.Tier), () => apply(option.Tier));
            button.CustomMinimumSize = new Vector2(130, 0);
            button.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            button.Disabled = option.Tier == current;
            string change = button.Disabled ? "Current" : Ui.SignedMoney(delta);
            var stats = Ui.Column(1,
                Ui.Text($"{Ui.Money(option.ItemCost)} · {option.LaborHours:0.0} h · {plan.EstLeadDays}d parts wait", 205, null, 13),
                Ui.Text($"Guide {Ui.Money(plan.ProjectedRetailValue)} · Gross {Ui.SignedMoney(plan.ProjectedRetailProfit)}", 205, null, 13),
                Ui.Text(button.Disabled ? "Current plan" : $"Change in gross {change}", 205,
                    button.Disabled || delta == 0 ? UiTheme.Muted : delta > 0 ? UiTheme.Positive : UiTheme.Negative, 13));
            var outcome = option.Outcome;
            string quality = outcome.MinHealth is null
                ? option.Tier == RepairTier.Skip ? "Left as-is" : "Symptoms masked"
                : outcome.MinHealth == outcome.MaxHealth ? $"Health {outcome.MinHealth}/100"
                : $"Health {outcome.MinHealth}–{outcome.MaxHealth}/100";
            var method = Ui.Column(2, button, Ui.Text(quality, 130, UiTheme.Muted, 13));
            if (outcome.CuresQuirk) method.AddChild(Ui.Text("Cures factory quirks", 130, UiTheme.Positive, 13));
            if (outcome.ComebackChance is > 0)
            {
                string payment = outcome.StorePays ? $"Store pays {Ui.Money(outcome.ClaimCost)} per claim"
                    : $"Above goodwill limit ({Ui.Money(outcome.ClaimCost)}). Refusal hurts reputation";
                stats.AddChild(Ui.Text($"{outcome.ComebackChance:P1} comeback risk · {payment}", 205, UiTheme.Negative, 13));
            }
            else if (option.Tier == RepairTier.Skip)
                stats.AddChild(Ui.Text(car.DiscloseProblems ? "Existing problems remain. Risk unknown."
                    : "Concealed faults can trigger penalties.", 205, UiTheme.Negative, 13));
            else if (option.Tier == RepairTier.Salvage && !car.IsFactoryNew)
                stats.AddChild(Ui.Text("Wear claims apply only under warranty.", 205, UiTheme.Muted, 13));
            if (mi > 0) box.AddChild(new HSeparator());
            box.AddChild(Ui.Row(8, method, stats));
        }
        _plansBox.AddChild(Ui.Callout(box, UiTheme.Accent));
    }

    private static void ClearChildren(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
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

    private static string FormatTier(RepairTier tier) => tier switch
    {
        RepairTier.Oem => "Best parts",
        RepairTier.Salvage => "Used part",
        RepairTier.Rebuild => "Rebuilt part",
        RepairTier.Skip => "Skip repair",
        RepairTier.BudgetAftermarket => "Cheap part",
        RepairTier.Upgraded => "Bulletproof",
        RepairTier.HackPatch => "Quick patch",
        _ => tier.ToString(),
    };

    /// <summary>The step as the list's column has room for it.</summary>
    private static string ShortStep(string step) => step switch
    {
        "Putting it on the lift" => "Going on the lift",
        "Waiting for opening time" => "Waiting to open",
        _ when step.StartsWith("Fixing: ", StringComparison.Ordinal) => step["Fixing: ".Length..].Replace(" more)", ")"),
        _ => step,
    };

    internal static string StepText(ReconStatus status) => status.Stage switch
    {
        ReconStage.GoingToLift => "Putting it on the lift",
        ReconStage.Inspecting => "Inspecting",
        ReconStage.Repairing => status.RepairsLeft > 1 ? $"Fixing: {status.Repair} (+{status.RepairsLeft - 1} more)" : $"Fixing: {status.Repair}",
        ReconStage.Detailing => "Cleaning",
        ReconStage.AfterHours => "Waiting for opening time",
        ReconStage.NoBay => "No repair bay",
        ReconStage.NoTech => "No mechanic",
        ReconStage.NoTechOnShift => "No mechanic on shift",
        ReconStage.WaitingForLift => "Waiting for a lift",
        ReconStage.WaitingForTech => "Waiting for a mechanic",
        ReconStage.WaitingForAssignedTech => "Reserved",
        ReconStage.WaitingForCar => "Car unavailable",
        ReconStage.OnBreak => "Mechanic on break",
        _ => "Ready for assignment",
    };

    internal static string? WaitExplanation(ReconStage stage) => stage switch
    {
        ReconStage.AfterHours => "The store is closed. The shop starts work again after opening.",
        ReconStage.NoBay => "There is no working repair bay. Build a room with a lift and a toolbox.",
        ReconStage.NoTech => "There is no mechanic on staff. Hire one to start work.",
        ReconStage.NoTechOnShift => "The store is open. Work can start once a mechanic arrives.",
        ReconStage.WaitingForLift => "All usable lifts are occupied or reserved. This car waits until one is free.",
        ReconStage.WaitingForTech => "A lift is free. This car waits until a mechanic is ready to start.",
        ReconStage.WaitingForAssignedTech => "The assigned mechanic is busy. Choose Any mechanic to let someone else start.",
        ReconStage.WaitingForCar => "Work can start once the car is parked and any sale or test drive is finished.",
        ReconStage.OnBreak => "The mechanic will resume this repair after their break.",
        ReconStage.Waiting => "The car is ready. A mechanic can take it when they reach it in the queue.",
        _ => null,
    };
}
