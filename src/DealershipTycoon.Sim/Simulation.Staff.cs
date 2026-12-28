using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim;

// Staff-related state and the hooks inventory uses: porter jobs, the recon queue, lifts.
public sealed partial class Simulation
{
    private readonly List<(int CarId, int StallId)> _porterJobs = [];
    private readonly Dictionary<int, int> _carOnLift = []; // lift object id -> car id

    public IReadOnlyList<StaffMember> Staff => State.Staff;

    public StaffMember? FindStaff(int staffId) => State.Staff.FirstOrDefault(s => s.Id == staffId);

    /// <summary>Staff members at work right now (on the map and not heading home).</summary>
    public IEnumerable<StaffMember> StaffOnShift(string role) =>
        State.Staff.Where(s => s.Role == role && s.PersonId != 0
            && FindPerson(s.PersonId)?.Staff is { Task: not StaffTask.Leaving });

    /// <summary>True when a salesperson is at work to look after customers.</summary>
    public bool HasSalesStaffOnShift => StaffOnShift("salesperson").Any();

    internal IReadOnlyList<(int CarId, int StallId)> PorterJobs => _porterJobs;

    internal IReadOnlyDictionary<int, int> CarOnLift => _carOnLift;

    /// <summary>Gives a car move to a porter if one is at work. False if nobody can take it.</summary>
    internal bool TryAssignPorter(Car car, ParkingStall stall)
    {
        if (!StaffOnShift("porter").Any())
        {
            return false;
        }

        stall.ReservedForCarId = car.Id;
        car.Status = CarStatus.Moving;
        _porterJobs.Add((car.Id, stall.Id));
        return true;
    }

    internal void RequeuePorterMove(int carId, int stallId)
    {
        if (!_porterJobs.Contains((carId, stallId)))
        {
            _porterJobs.Add((carId, stallId));
        }
    }

    internal bool TakePorterJob(out int carId, out int stallId)
    {
        if (_porterJobs.Count == 0)
        {
            carId = stallId = 0;
            return false;
        }

        (carId, stallId) = _porterJobs[0];
        _porterJobs.RemoveAt(0);
        return true;
    }

    /// <summary>Finishes queued moves at once (no porter left to do them).</summary>
    internal void FlushPorterJobs()
    {
        foreach (var (carId, stallId) in _porterJobs.ToList())
        {
            if (FindCar(carId) is { } car && World.FindStall(stallId) is { } stall)
            {
                ParkCar(car, stall);
            }
        }

        _porterJobs.Clear();
    }

    /// <summary>Lifts in recon bays: the objects tagged "lift" inside a room recognized as a recon bay.</summary>
    internal IEnumerable<PlacedObject> ReconLifts()
    {
        var rooms = RoomsOn(0);
        return World.Ground.Objects.Where(o => o.DefId == "vehicle_lift"
            && rooms.RoomAt(new TileCoord(o.Footprint.X, o.Footprint.Y))?.TypeId == "recon_bay");
    }

    public int ReconLiftCount => ReconLifts().Count();

    internal void PutOnLift(int liftId, Car car)
    {
        _carOnLift[liftId] = car.Id;
        if (World.FindObject(liftId) is { } lift)
        {
            car.Position = new WorldPos(lift.Footprint.X + lift.Footprint.Width / 2.0, lift.Footprint.Y + lift.Footprint.Height / 2.0);
            car.Heading = lift.Footprint.Height >= lift.Footprint.Width ? 0 : Math.PI / 2;
        }
    }

    internal void FreeLift(int liftId) => _carOnLift.Remove(liftId);

    /// <summary>Holds a lift for a car that stays on its space until the mechanic gets there.</summary>
    internal void ReserveLift(int liftId, Car car) => _carOnLift[liftId] = car.Id;

    /// <summary>
    /// True when a mechanic may start (or resume) work on a queued car: it's half done in the shop already, or it's
    /// parked with no shopper in the middle of buying it.
    /// </summary>
    internal bool CanTakeIntoShop(Car car) => car.Status == CarStatus.InRecon
        || car.Status is CarStatus.OnStall or CarStatus.AwaitingStall && !HasShopper(car.Id);

    internal bool HasShopper(int carId) =>
        _deals.Values.Any(d => d.Status == DealStatus.Open && d.CarId == carId)
        || _people.Values.Any(p => p.Customer is { State: CustomerState.GoingToWait or CustomerState.WaitingForHelp
            or CustomerState.WithSalesperson or CustomerState.Signing } customer && customer.TargetCarId == carId)
        || _people.Values.Any(p => p.Staff is { Task: StaffTask.GoingToCustomer or StaffTask.Talking or StaffTask.ShowingCar
            or StaffTask.TestDrive or StaffTask.Negotiating or StaffTask.GoingToOffice or StaffTask.Signing } mind && mind.CarId == carId);

    /// <summary>True for a car still waiting its turn: queued, and no mechanic has started on it.</summary>
    public bool CanPullFromRepairLine(Car car) => State.ReconQueue.Contains(car.Id) && UnstartedRepair(car.Id);

    public IEnumerable<int> WaitingRepairIds() => State.ReconQueue.Where(UnstartedRepair);

    private bool UnstartedRepair(int id) => FindCar(id) is { } car && car.Status != CarStatus.InRecon
        && !CarOnLift.Values.Contains(id)
        && car.ActiveReconPlan is null && car.ReconStep is null;

    private int FirstWaitingRepairIndex() => State.MutableReconQueue.FindIndex(UnstartedRepair);

    internal void RemoveEmployee(StaffMember staff)
    {
        State.MutableStaff.Remove(staff);
        if (staff.Role != "recon_tech") return;
        foreach (var car in Cars.Values.Where(c => c.RepairMechanicId == staff.Id))
            car.RepairMechanicId = null;
    }

    public bool CanAssignRepairMechanic(Car car) => IsAwaitingRepair(car)
        && !CarOnLift.Values.Contains(car.Id) && ReconWorker(car.Id) is null;

    internal CommandResult AssignRepairMechanic(IReadOnlyList<int> ids, int? staffId)
    {
        if (staffId is { } id && FindStaff(id) is not { Role: "recon_tech" })
            return CommandResult.Fail("Choose a mechanic on your staff.");
        if (ids.Count == 0) return CommandResult.Fail("Choose a repair first.");
        var jobs = new List<Car>();
        foreach (int carId in ids.Distinct())
        {
            if (FindCar(carId) is not { } car || !CanAssignRepairMechanic(car))
                return CommandResult.Fail("The shop changed. Only jobs without a mechanic already working on them can be assigned.");
            jobs.Add(car);
        }
        foreach (var car in jobs) car.RepairMechanicId = staffId;
        return CommandResult.Ok;
    }

    public bool CanPrioritizeRepair(Car car) => CanPullFromRepairLine(car)
        && State.ReconQueue[FirstWaitingRepairIndex()] != car.Id;

    internal CommandResult MoveRepairs(IReadOnlyList<int> carIds, RepairMove move)
    {
        var selected = carIds.ToHashSet();
        if (selected.Count == 0) return CommandResult.Fail("Select a waiting repair first.");
        var queue = State.MutableReconQueue;
        var slots = Enumerable.Range(0, queue.Count)
            .Where(i => UnstartedRepair(queue[i])).ToArray();
        var jobs = slots.Select(i => queue[i]).ToArray();
        if (!selected.IsSubsetOf(jobs))
            return CommandResult.Fail("The repair line changed. Select only jobs that are still waiting.");

        // Work in dispatch order regardless of the player's table sort or click order.
        switch (move)
        {
            case RepairMove.Front:
                jobs = jobs.OrderByDescending(selected.Contains).ToArray();
                break;
            case RepairMove.Back:
                jobs = jobs.OrderBy(selected.Contains).ToArray();
                break;
            case RepairMove.Earlier:
                for (int i = 1; i < jobs.Length; i++)
                    if (selected.Contains(jobs[i]) && !selected.Contains(jobs[i - 1]))
                        (jobs[i], jobs[i - 1]) = (jobs[i - 1], jobs[i]);
                break;
            case RepairMove.Later:
                for (int i = jobs.Length - 2; i >= 0; i--)
                    if (selected.Contains(jobs[i]) && !selected.Contains(jobs[i + 1]))
                        (jobs[i], jobs[i + 1]) = (jobs[i + 1], jobs[i]);
                break;
            case RepairMove.OldestStockFirst:
                var oldest = jobs.Where(selected.Contains).OrderBy(id => FindCar(id)!.AcquiredDay).ToArray();
                int next = 0;
                for (int i = 0; i < jobs.Length; i++)
                    if (selected.Contains(jobs[i])) jobs[i] = oldest[next++];
                break;
            default:
                return CommandResult.Fail("Unknown repair line action.");
        }
        for (int i = 0; i < jobs.Length; i++) queue[slots[i]] = jobs[i];
        return CommandResult.Ok;
    }

    internal CommandResult PullFromRepairLine(int carId)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (!CanPullFromRepairLine(car))
        {
            return CommandResult.Fail("Only a car still waiting its turn can come out of the repair line.");
        }

        car.DeepTeardownRequested = false;
        car.RepairMechanicId = null;
        State.MutableReconQueue.Remove(car.Id);
        MoveToFittingSpace(car);
        return CommandResult.Ok;
    }

    /// <summary>
    /// True for a car with a repair plan nobody is working on: it's waiting for the owner's OK or for parts.
    /// </summary>
    public bool CanSkipRepairs(Car car) => car.ActiveReconPlan is { } plan
        && car.Status is not (CarStatus.Sublet or CarStatus.Consigned or CarStatus.Moving)
        && (plan.AwaitingApproval || car.Status != CarStatus.InRecon);

    /// <summary>Drops the rest of a repair plan, so the car can be sold as it is.</summary>
    internal CommandResult SkipRepairs(int carId)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (!CanSkipRepairs(car))
        {
            return CommandResult.Fail("Only repairs waiting for your OK or for parts can be skipped.");
        }

        bool inShop = car.Status == CarStatus.InRecon;
        ReleaseCarFromWork(car);
        car.ActiveReconPlan = null;
        car.WaitingForPartsUntilDay = 0;
        car.DeepTeardownRequested = false;
        if (inShop)
        {
            ReturnFromRecon(car);
        }
        else
        {
            MoveToFittingSpace(car);
        }

        return CommandResult.Ok;
    }

    /// <summary>True when there's a recon bay and a recon tech on staff.</summary>
    public bool CanRecon => ReconLifts().Any() && State.Staff.Any(s => s.Role == "recon_tech");

    /// <summary>
    /// Whether the shop could still do something for a car, going only by what the store knows: it hasn't had this
    /// kind of look yet, or it has a known problem or a symptom nobody has explained. Hidden faults don't count.
    /// </summary>
    public bool ShopCouldHelp(Car car, bool fullInspection = false)
    {
        // A car straight from the factory needs no ordinary fix-up, though it can still have a full inspection.
        var had = car.IsFactoryNew && car.ShopChecked == ShopCheck.None ? ShopCheck.Standard : car.ShopChecked;
        return had < (fullInspection ? ShopCheck.Full : ShopCheck.Standard)
            || Guide.KnownRepairCost(car) > 0 || car.ObservedSymptoms.Count > 0;
    }

    internal CommandResult QueueRecon(int carId, bool deepTeardown = false)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (car.Status == CarStatus.InRecon)
        {
            return CommandResult.Fail("It's already in recon.");
        }

        if (State.ReconQueue.Contains(car.Id))
        {
            return CommandResult.Fail("It's already in line for the shop.");
        }

        if (car.Status is not (CarStatus.OnStall or CarStatus.AwaitingStall))
        {
            return CommandResult.Fail("Wait until the car is parked.");
        }

        if (IsBeingBought(car.Id))
        {
            return CommandResult.Fail("A shopper is in the middle of buying it.");
        }

        if (!ReconLifts().Any())
        {
            return CommandResult.Fail("You need a repair shop: a room with a two-post lift and a toolbox.");
        }

        if (!State.Staff.Any(s => s.Role == "recon_tech"))
        {
            return CommandResult.Fail("Hire a mechanic first (H).");
        }

        if (car.ActiveReconPlan is { AwaitingApproval: true }) return CommandResult.Fail("Review and approve the existing repair plan in Shop first.");
        if (car.WaitingForPartsUntilDay > Today) return CommandResult.Fail("Parts are already on order. Work resumes when they arrive.");
        if (car.ActiveReconPlan is not null) return CommandResult.Fail("This car already has a repair plan. Resume or cancel it in Repairs.");
        if (!ShopCouldHelp(car, deepTeardown))
        {
            return CommandResult.Fail("Your shop has already done what it can on this car.");
        }

        car.DeepTeardownRequested = deepTeardown;
        car.ReconInspected = false;
        car.ReconStep = null;
        car.ReconTicksLeft = 0;
        car.ReconDefectsFound = 0;
        car.ReconDefectsFixed = 0;
        car.WaitingForPartsUntilDay = 0;
        car.ActiveReconPlan = null;
        // Off sale from now until it's repaired. It waits parked, in a repair space if there's one free.
        State.MutableReconQueue.Add(car.Id);
        Publish(new Events.ReconQueued(Clock.Tick, car.Id, deepTeardown));
        MoveToFittingSpace(car);

        return CommandResult.Ok;
    }

    /// <summary>
    /// True when the shop has looked at this parked car and noted parts that could be replaced, so the owner can
    /// pick from them. Covers worn parts, which an ordinary fix-up leaves alone.
    /// </summary>
    public bool CanPlanRepairs(Car car) => CanRecon && car.Status is CarStatus.OnStall or CarStatus.AwaitingStall
        && (car.ReconInspected || car.ShopChecked != ShopCheck.None) && car.ActiveReconPlan is null
        && car.WaitingForPartsUntilDay <= Today && !State.ReconQueue.Contains(car.Id) && !IsBeingBought(car.Id)
        && DiagnosticEngine.ShopFindings(car).Any();

    internal CommandResult PlanRepairs(int carId)
    {
        if (FindCar(carId) is not { } car)
        {
            return CommandResult.Fail("That car isn't in stock.");
        }

        if (IsBeingBought(car.Id))
        {
            return CommandResult.Fail("A shopper is in the middle of buying it.");
        }

        if (!CanPlanRepairs(car))
        {
            return CommandResult.Fail("There's nothing your shop can list for this car right now.");
        }

        DiagnosticEngine.BuildPlanFromFindings(this, car);
        car.ReconInspected = true; // the mechanic works from these findings instead of starting over
        car.ReconStep = null;
        car.ReconTicksLeft = 0;
        car.WaitingForPartsUntilDay = 0;
        car.DeepTeardownRequested = false;
        MoveToFittingSpace(car);
        return CommandResult.Ok;
    }

    internal CommandResult SetReconPolicy(ReconPolicyBand band, ReconPreset preset, bool enableAutoCutoff, double autoCutoffMaxPctOfRetail)
    {
        if (autoCutoffMaxPctOfRetail is < 0.05 or > 1.0)
        {
            return CommandResult.Fail("Auto-cutoff threshold must be between 5% and 100% of retail.");
        }

        var rule = State.ReconPolicies.ForBand(band);
        rule.Preset = preset;
        rule.EnableAutoCutoff = enableAutoCutoff;
        rule.AutoCutoffMaxPctOfRetail = autoCutoffMaxPctOfRetail;

        var bayTools = DiagnosticEngine.CollectBayToolTags(this);
        foreach (var car in State.Cars.Values)
        {
            if (!CanEditRepairMethods(car) || State.ReconPolicies.ForRetail(Guide.Retail(car)).Band != band)
            {
                continue;
            }

            var plan = car.ActiveReconPlan!;
            bool changed = false;
            foreach (var item in plan.Items)
            {
                if (item.Completed || item.ManuallyEdited)
                {
                    continue;
                }

                var nextTier = DiagnosticEngine.PolicyTierForItem(Content, State.Catalog, car, item.PartId, preset, item.IsMisdiagnosis);
                if (item.Tier != nextTier)
                {
                    item.Tier = nextTier;
                    changed = true;
                }
            }

            if (changed)
            {
                plan.RecalculateTotals(Content, State.Catalog, car, State.PartsMarket, bayTools);
            }
        }

        return CommandResult.Ok;
    }

    public bool CanEditRepairMethods(Car car) => car.ActiveReconPlan is not null
        && car.WaitingForPartsUntilDay == 0 && car.ActiveReconPlan.Items.All(i => i.StockKitCredit == 0 && !i.Completed);

    internal CommandResult SetReconPartTier(int carId, PartId partId, RepairTier tier)
    {
        if (FindCar(carId) is not { } car || car.ActiveReconPlan is not { } plan)
        {
            return CommandResult.Fail("That car has no repair plan.");
        }

        if (!CanEditRepairMethods(car))
            return CommandResult.Fail("Parts have been ordered or work has started. Repair methods are locked for this visit.");

        if (!DiagnosticEngine.IsRepairTierAllowed(Content, car, partId, tier))
        {
            return CommandResult.Fail($"Repair tier {tier} is not valid for {Content.VehicleParts[(int)partId].Name}.");
        }

        var item = plan.Items.FirstOrDefault(i => i.PartId == partId);
        if (item is null)
        {
            if (tier == RepairTier.Skip)
            {
                return CommandResult.Ok;
            }

            item = new ReconPlanItem(partId, tier, 0, 0, 0, manuallyEdited: true);
            plan.MutableItems.Add(item);
        }
        else if (item.Completed)
        {
            return CommandResult.Fail("That repair has already been completed.");
        }
        else
        {
            item.Tier = tier;
            item.ManuallyEdited = true;
        }

        plan.RecalculateTotals(Content, State.Catalog, car, State.PartsMarket, DiagnosticEngine.CollectBayToolTags(this));
        return CommandResult.Ok;
    }

    internal CommandResult ApproveReconPlan(int carId)
    {
        if (FindCar(carId) is not { } car || car.ActiveReconPlan is not { AwaitingApproval: true } plan)
        {
            return CommandResult.Fail("No repairs are waiting for your OK.");
        }

        if (car.Status is CarStatus.Sublet or CarStatus.Consigned)
        {
            return CommandResult.Fail("Wait until the car is back on your lot.");
        }

        plan.AwaitingApproval = false;
        if (car.Status != CarStatus.InRecon && !State.ReconQueue.Contains(car.Id))
        {
            State.MutableReconQueue.Add(car.Id);
        }

        return CommandResult.Ok;
    }

    /// <summary>Takes a car out of any porter or recon work (it's being sold or wholesaled).</summary>
    internal void ReleaseCarFromWork(Car car)
    {
        PartsMarket.ReturnUnusedKits(car.ActiveReconPlan);
        car.RepairMechanicId = null;
        car.ReconStep = null;
        car.ReconTicksLeft = 0;
        _porterJobs.RemoveAll(j => j.CarId == car.Id);
        State.MutableReconQueue.Remove(car.Id);
        foreach (var lift in _carOnLift.Where(kv => kv.Value == car.Id).Select(kv => kv.Key).ToList())
        {
            _carOnLift.Remove(lift);
        }

        foreach (var stall in World.Floors.SelectMany(f => f.Stalls).Where(s => s.ReservedForCarId == car.Id))
        {
            stall.ReservedForCarId = 0;
        }

        // Anyone working on it stops.
        foreach (var person in _people.Values)
        {
            if (person.Staff is { } mind && mind.CarId == car.Id && mind.Task is not (StaffTask.Signing or StaffTask.Negotiating))
            {
                mind.Reset();
                person.OnMap = true;
            }
        }
    }

    /// <summary>
    /// Where each car in the recon queue stands, in queue order: who's on it, what step, how far along
    /// (0 to 1), or why it's waiting. For the recon screen.
    /// </summary>
    public IReadOnlyList<ReconStatus> ReconStatuses() => ReconStatuses(out _);

    public IReadOnlyList<ReconStatus> ReconStatuses(out ReconCapacity capacity)
    {
        long now = Clock.Tick;
        var lifts = ReconLifts().ToList();
        var onShift = StaffOnShift("recon_tech").ToList();
        capacity = new ReconCapacity(lifts.Count, lifts.Count(lift => !_carOnLift.ContainsKey(lift.Id)),
            State.Staff.Count(s => s.Role == "recon_tech"), onShift.Count,
            onShift.Count(s => FindPerson(s.PersonId)?.Staff?.Task == StaffTask.Idle));
        var result = new List<ReconStatus>();
        foreach (int carId in State.ReconQueue)
        {
            if (ReconWorker(carId) is { } mind)
            {
                string? techName = FindStaff(mind.StaffId)?.Name;
                if (!IsReconTask(mind.Task))
                {
                    result.Add(new ReconStatus(carId, ReconStage.OnBreak, 0, techName, null, 0));
                    continue;
                }

                double progress = mind.Task == StaffTask.GoingToLift || mind.TaskUntil <= mind.TaskStarted
                    ? 0
                    : Math.Clamp((now - mind.TaskStarted) / (double)(mind.TaskUntil - mind.TaskStarted), 0, 1);
                string? repair = null;
                if (mind.Task == StaffTask.Repairing && mind.MutableRepairsLeft.TryPeek(out var repairId))
                {
                    repair = VehicleComponentCatalog.TryFromContentId(repairId, out var partId)
                        ? Content.VehicleParts[(int)partId].Name
                        : Content.Defects.TryGet(repairId, out var def) ? def.Name : null;
                }
                result.Add(new ReconStatus(carId, (ReconStage)mind.Task, progress, techName, repair,
                    mind.Task == StaffTask.Repairing ? mind.RepairsLeft.Count : 0));
                continue;
            }

            var reserved = FindCar(carId)?.RepairMechanicId is { } id ? FindStaff(id) : null;
            var waiting = capacity.UsableLifts == 0 ? ReconStage.NoBay
                : capacity.Mechanics == 0 ? ReconStage.NoTech
                : !IsStoreOpen ? ReconStage.AfterHours
                : capacity.OnShift == 0 ? ReconStage.NoTechOnShift
                : FindCar(carId) is { } car && !CanTakeIntoShop(car) ? ReconStage.WaitingForCar
                : capacity.FreeLifts == 0 ? ReconStage.WaitingForLift
                : reserved is not null && FindPerson(reserved.PersonId)?.Staff?.Task != StaffTask.Idle ? ReconStage.WaitingForAssignedTech
                : capacity.Idle == 0 ? ReconStage.WaitingForTech
                : ReconStage.Waiting;
            result.Add(new ReconStatus(carId, waiting, 0, reserved?.Name, null, 0));
        }

        return result;
    }

    private StaffMind? ReconWorker(int carId) => _people.Values.FirstOrDefault(p => p.Staff is { } m && m.CarId == carId
        && (IsReconTask(m.Task) || IsReconTask(m.ResumeTask)))?.Staff;

    public RepairForecast ForecastRepair(Car car)
    {
        var mind = ReconWorker(car.Id);
        long labor = Systems.ReconWork.LaborLeft(this, car, mind);
        bool running = mind?.Task is StaffTask.Inspecting or StaffTask.Repairing or StaffTask.Detailing;
        return new(labor, !car.ReconInspected && car.ActiveReconPlan is null, mind is not null || car.RepairMechanicId.HasValue,
            running && IsStoreOpen ? ProjectShopFinish(labor) : null);
    }

    // Project uninterrupted work only. Waiting, walking, breaks and dispatch cannot be scheduled exactly.
    internal long ProjectShopFinish(long labor)
    {
        var hours = State.StoreHours;
        for (int day = Today; ; day++)
        {
            if (!hours.OpenDays.Contains(Calendar.DayOfWeekOf(day))) continue;
            long midnight = (long)day * Core.SimTime.TicksPerDay;
            long start = Math.Max(Clock.Tick, midnight + Core.SimTime.TicksFromMinutes(hours.OpenMinute));
            long close = midnight + Core.SimTime.TicksFromMinutes(hours.CloseMinute);
            if (start >= close) continue;
            if (labor < close - start) return start + labor;
            labor -= close - start;
        }
    }

    private static bool IsReconTask(StaffTask? task) =>
        task is StaffTask.GoingToLift or StaffTask.Inspecting or StaffTask.Repairing or StaffTask.Detailing;

    /// <summary>Brings a car back from recon to its stall, or the best free one, or off-site.</summary>
    internal void ReturnFromRecon(Car car)
    {
        State.MutableReconQueue.Remove(car.Id);
        if (car.ActiveReconPlan is null) car.RepairMechanicId = null;
        if (World.FindStall(car.StallId) is { } stall && stall.CarId == car.Id)
        {
            // It goes on to the kind of space that suits it now, freeing a repair space.
            var better = FreeStallFor(car);
            ParkCar(car, better is not null && SpaceRank(car, better.Role) < SpaceRank(car, stall.Role) ? better : stall);
        }
        else if (FreeStallFor(car) is { } free)
        {
            car.StallId = 0;
            ParkCar(car, free);
        }
        else
        {
            car.StallId = 0;
            car.Status = CarStatus.AwaitingStall;
        }
    }
}
