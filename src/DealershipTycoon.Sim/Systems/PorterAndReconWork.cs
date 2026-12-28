using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Systems;

/// <summary>A porter walks to a car and drives it to the stall it was asked to go to.</summary>
internal static class PorterWork
{
    internal const int LotStartDays = 10;

    public static bool TryStart(Simulation sim, Person person, StaffMind mind)
    {
        while (sim.TakePorterJob(out int carId, out int stallId))
        {
            if (sim.FindCar(carId) is not { Status: CarStatus.Moving } car || sim.World.FindStall(stallId) is null)
            {
                continue;
            }

            mind.CarId = carId;
            mind.TargetStallId = stallId;
            mind.Task = StaffTask.GoingToCar;
            if (sim.ViewingSpot(car, person.Position) is not { } spot || !sim.WalkTo(person, spot))
            {
                person.StopMoving();
            }

            return true;
        }

        // Move overflow sellable cars into open For sale spaces as soon as one frees up.
        if (sim.FreeDisplayStall() is { } display)
        {
            var overflow = sim.Cars.Values
                .Where(sim.NeedsDisplayStall)
                .OrderBy(c => c.AcquiredDay)
                .ThenBy(c => c.Id)
                .FirstOrDefault();
            if (overflow is not null)
            {
                display.ReservedForCarId = overflow.Id;
                overflow.Status = CarStatus.Moving;
                mind.CarId = overflow.Id;
                mind.TargetStallId = display.Id;
                mind.Task = StaffTask.GoingToCar;
                if (sim.ViewingSpot(overflow, person.Position) is not { } spot || !sim.WalkTo(person, spot))
                {
                    person.StopMoving();
                }

                return true;
            }
        }

        // Idle porters also walk over and jump-start cars whose batteries went flat on the lot.
        var flatCar = sim.Cars.Values
            .Where(c => c.Status == CarStatus.OnStall && c.BatteryFlat && c.StallId != 0
                        && !sim.People.Values.Any(p => p.Staff is { Role: "porter", Task: StaffTask.GoingToCar, TargetStallId: 0 } other && other.CarId == c.Id))
            .OrderBy(c => c.Id)
            .FirstOrDefault();
        if (flatCar is not null)
        {
            mind.CarId = flatCar.Id;
            mind.TargetStallId = 0;
            mind.Task = StaffTask.GoingToCar;
            if (sim.ViewingSpot(flatCar, person.Position) is not { } spot || !sim.WalkTo(person, spot))
            {
                person.StopMoving();
            }

            return true;
        }

        // Proactively start parked cars that have been sitting unstarted so weak batteries don't go flat.
        var staleCar = sim.Cars.Values
            .Where(c => c.Status == CarStatus.OnStall && !c.BatteryFlat && c.DaysSinceStarted >= LotStartDays && c.StallId != 0
                        && !sim.HasShopper(c.Id)
                        && !sim.People.Values.Any(p => p.Staff is { Role: "porter", Task: StaffTask.GoingToCar, TargetStallId: 0 } other && other.CarId == c.Id))
            .OrderByDescending(c => c.DaysSinceStarted)
            .ThenBy(c => c.Id)
            .FirstOrDefault();
        if (staleCar is not null)
        {
            mind.CarId = staleCar.Id;
            mind.TargetStallId = 0;
            mind.Task = StaffTask.GoingToCar;
            if (sim.ViewingSpot(staleCar, person.Position) is not { } spot || !sim.WalkTo(person, spot))
            {
                person.StopMoving();
            }

            return true;
        }

        return false;
    }

    public static void Update(Simulation sim, StaffMember staff, Person person, StaffMind mind, double walk)
    {
        var car = sim.FindCar(mind.CarId);
        if (mind.TargetStallId == 0)
        {
            if (car is null || (!car.BatteryFlat && (car.DaysSinceStarted < LotStartDays || car.Status != CarStatus.OnStall)))
            {
                StaffSystem.BackToPost(sim, person, mind);
                return;
            }

            if (person.Advance(walk))
            {
                if (car.BatteryFlat)
                {
                    sim.JumpStartCar(car.Id);
                    staff.CarsMoved++;
                    if (staff.GainExperience(0.20))
                    {
                        sim.Publish(new StaffSkillImproved(sim.Clock.Tick, staff.Id, staff.Name, staff.SkillScore));
                    }

                    person.Think("Jump-started it", sim.Clock.Tick + SimTime.TicksPerMinute * 8, true);
                }
                else
                {
                    car.DaysSinceStarted = 0;
                    if (staff.GainExperience(0.08))
                    {
                        sim.Publish(new StaffSkillImproved(sim.Clock.Tick, staff.Id, staff.Name, staff.SkillScore));
                    }

                    person.Think("Warmed up the battery", sim.Clock.Tick + SimTime.TicksPerMinute * 8, true);
                }

                StaffSystem.BackToPost(sim, person, mind);
            }

            return;
        }

        var stall = sim.World.FindStall(mind.TargetStallId);
        if (car is null || stall is null)
        {
            StaffSystem.BackToPost(sim, person, mind);
            return;
        }

        switch (mind.Task)
        {
            case StaffTask.GoingToCar:
                if (!person.Advance(walk))
                {
                    break;
                }

                // Get in and drive. The old stall frees up as the car pulls out.
                if (sim.World.FindStall(car.StallId) is { } old && old.CarId == car.Id)
                {
                    old.CarId = 0;
                }

                var nav = sim.NavOn(stall.Level);
                var path = nav.FindPath(TileCoord.FromWorld(car.Position), TileCoord.FromWorld(stall.Center), NavMode.Drive);
                if (path is null)
                {
                    // No drivable way there (grass in between): it gets there anyway, slowly, off-screen.
                    sim.ParkCar(car, stall);
                    StaffSystem.BackToPost(sim, person, mind);
                    break;
                }

                mind.Task = StaffTask.Driving;
                person.OnMap = false;
                person.StopMoving();
                sim.AddVehicle(new Vehicle(car.Id, new VehicleVisual(car.ModelId, car.PaintId), VehicleTripKind.PorterMove, path)
                {
                    Position = car.Position,
                    Heading = car.Heading,
                    DriverId = person.Id,
                    TargetStallId = stall.Id,
                });
                break;

            case StaffTask.Driving:
                // The vehicle system moves the car and calls back on arrival.
                break;
        }
    }
}

/// <summary>A recon tech takes the next queued car that's free onto a free lift, inspects it, fixes what's known and details it.</summary>
internal static class ReconWork
{
    internal const double MaxPartsMultiplier = 1.25;

    internal static long PartsBill(ReconPlanItem item, double multiplier) =>
        (long)Math.Round(Math.Max(0, item.EstimatedCost - item.StockKitCredit) * multiplier);

    public static bool TryStart(Simulation sim, Person person, StaffMind mind)
    {
        var busyCars = sim.CarOnLift.Values.ToHashSet();
        var car = sim.State.ReconQueue.Where(id => !busyCars.Contains(id)).Select(sim.FindCar)
            .FirstOrDefault(c => c is not null && (c.RepairMechanicId is null || c.RepairMechanicId == mind.StaffId)
                && sim.CanTakeIntoShop(c));
        if (car is null)
        {
            return false;
        }

        var lift = sim.ReconLifts().FirstOrDefault(l => !sim.CarOnLift.ContainsKey(l.Id));
        if (lift is null)
        {
            return false;
        }

        if (car.Status == CarStatus.InRecon) sim.PutOnLift(lift.Id, car);
        else sim.ReserveLift(lift.Id, car);
        mind.CarId = car.Id;
        mind.LiftObjectId = lift.Id;
        mind.Task = StaffTask.GoingToLift;
        var spot = sim.NavOn(0).NearestOpen(SalesWork.Around(lift.Footprint), person.Position, NavMode.Walk);
        if (spot is not { } tile || !sim.WalkTo(person, tile))
        {
            person.StopMoving();
        }

        return true;
    }

    public static void Update(Simulation sim, StaffMember staff, Person person, StaffMind mind, double walk, double speed)
    {
        long now = sim.Clock.Tick;
        if (sim.FindCar(mind.CarId) is not { } car)
        {
            sim.FreeLift(mind.LiftObjectId);
            StaffSystem.BackToPost(sim, person, mind);
            return;
        }

        if (mind.Task is StaffTask.Inspecting or StaffTask.Repairing or StaffTask.Detailing)
        {
            // Keep one tick until the step can actually finish and bill. Time spent closed or on a
            // break does not consume work because those jobs leave the timed task until work resumes.
            car.ReconTicksLeft = Math.Max(1, mind.TaskUntil - now);
        }

        // Release the lift at closing. Its next technician resumes from the car's remaining work.
        if (!sim.IsStoreOpen)
        {
            sim.FreeLift(mind.LiftObjectId);
            StaffSystem.BackToPost(sim, person, mind);
            return;
        }

        double skillTime = LaborFactor(staff, speed);
        switch (mind.Task)
        {
            case StaffTask.GoingToLift:
                if (!person.Advance(walk))
                {
                    break;
                }

                if (car.Status != CarStatus.InRecon)
                {
                    // Someone started buying it, or moved it, on the way over: leave it in line and take another.
                    if (!sim.CanTakeIntoShop(car))
                    {
                        sim.FreeLift(mind.LiftObjectId);
                        StaffSystem.BackToPost(sim, person, mind);
                        return;
                    }

                    car.Status = CarStatus.InRecon;
                    sim.PutOnLift(mind.LiftObjectId, car);
                }

                if (car.ReconInspected)
                {
                    // Picking up where yesterday left off (or resuming an approved plan): enqueue remaining work.
                    if (car.ActiveReconPlan is { } existingPlan)
                    {
                        foreach (var item in existingPlan.Items.Where(i => !i.Completed && i.Tier != RepairTier.Skip))
                        {
                            mind.MutableRepairsLeft.Enqueue(VehicleComponentCatalog.ToContentId(item.PartId));
                        }
                    }
                    else
                    {
                        foreach (var defect in car.Defects.Where(d => d.Known))
                        {
                            mind.MutableRepairsLeft.Enqueue(defect.DefectId);
                        }
                    }

                    person.Think("Back to it", now + SimTime.TicksPerMinute * 10);
                    if (!TryPauseForOrderedParts(sim, person, mind, car, now))
                    {
                        NextRepair(sim, staff, mind, car, now, skillTime);
                    }
                }
                else
                {
                    var inspection = Inspection(car, skillTime);
                    StartTimedStep(car, mind, StaffTask.Inspecting, inspection.Step, now, inspection.Ticks);
                    person.Think(car.DeepTeardownRequested ? "Doing a deep teardown..." : "Let's see what we've got", now + SimTime.TicksPerMinute * 10);
                }

                break;

            case StaffTask.Inspecting:
                if (now < mind.TaskUntil)
                {
                    break;
                }

                if (!string.IsNullOrEmpty(car.ModelYearSpecId))
                {
                    var bayTools = DiagnosticEngine.CollectBayToolTags(sim);
                    long baseRetail = sim.Guide.Retail(car);
                    var policy = sim.State.ReconPolicies.ForRetail(baseRetail);
                    var plan = DiagnosticEngine.BuildReconPlan(
                        sim.Content,
                        sim.State.Catalog,
                        car,
                        staff,
                        bayTools,
                        policy,
                        car.DeepTeardownRequested,
                        baseRetail,
                        sim.State.Random,
                        sim.State.PartsMarket);

                    car.ReconInspected = true;

                    long? shortfallQuote = null;
                    if (policy.ReviewLowAdvantage && plan.Items.Any(i => !i.Completed && i.Tier != RepairTier.Skip))
                    {
                        long advantage = sim.Guide.EstimateReconRoi(sim, car).RepairAdvantage;
                        if (policy.NeedsReview(advantage))
                        {
                            plan.AwaitingApproval = true;
                            shortfallQuote = advantage;
                        }
                    }

                    if (plan.AwaitingApproval)
                    {
                        sim.FreeLift(mind.LiftObjectId);
                        sim.ReturnFromRecon(car);
                        sim.Publish(new ReconApprovalNeeded(now, car.Id, plan.EstimatedTotalCost, baseRetail,
                            shortfallQuote, shortfallQuote.HasValue ? policy.MinimumAdvantage : null));
                        person.Think("Estimate needs sign-off", now + SimTime.TicksPerMinute * 12, false);
                        StaffSystem.BackToPost(sim, person, mind);
                        return;
                    }

                    foreach (var item in plan.Items.Where(i => !i.Completed && i.Tier != RepairTier.Skip))
                    {
                        mind.MutableRepairsLeft.Enqueue(VehicleComponentCatalog.ToContentId(item.PartId));
                    }

                    if (!TryPauseForOrderedParts(sim, person, mind, car, now))
                    {
                        NextRepair(sim, staff, mind, car, now, skillTime);
                    }
                    break;
                }

                int found = 0;
                double diagChance = Math.Clamp(0.5 + 0.4 * (staff.DiagnosticsSkill / 100.0) + staff.Modifier(sim.Content, TraitModifiers.DiagnosticAccuracy), 0.2, 0.96);
                foreach (var defect in car.Defects.Where(d => !d.Known))
                {
                    if (sim.State.Random.Chance(diagChance))
                    {
                        defect.Known = true;
                        found++;
                    }
                }

                car.ReconDefectsFound = found;
                car.ReconInspected = true;
                foreach (var defect in car.Defects.Where(d => d.Known))
                {
                    mind.MutableRepairsLeft.Enqueue(defect.DefectId);
                }

                NextRepair(sim, staff, mind, car, now, skillTime);
                break;

            case StaffTask.Repairing:
                if (now < mind.TaskUntil)
                {
                    break;
                }

                string id = mind.MutableRepairsLeft.Dequeue();
                var plannedItem = car.ActiveReconPlan?.Items
                    .FirstOrDefault(i => !i.Completed && VehicleComponentCatalog.ToContentId(i.PartId) == id);
                if (plannedItem is not null)
                {
                    // A kit from the Parts Room has already been paid for. Bill only any parts cost above it.
                    double partsMod = Math.Clamp(1 - staff.Modifier(sim.Content, TraitModifiers.RepairQuality), 0.75, MaxPartsMultiplier);
                    long bill = PartsBill(plannedItem, partsMod);
                    if (sim.CanAfford(bill))
                    {
                        string partName = sim.Content.VehicleParts[(int)plannedItem.PartId].Name;
                        string kitNote = plannedItem.StockKitCredit > 0 ? " (part from stock)" : string.Empty;
                        sim.Pay(LedgerCategory.Recon, bill, $"Repair{kitNote}: {partName}, {sim.Describe(car)}");
                        car.ReconSpent += bill + plannedItem.StockKitCredit;
                        string? newQuirkId = DiagnosticEngine.ApplyPartRepair(sim.Content, sim.State.Catalog, car, plannedItem, sim.State.Random, sim.Today);
                        if (plannedItem.StockKitCredit > 0 && plannedItem.Completed)
                            sim.PartsMarket.RecordInstallation(sim.Today, plannedItem.PartId);
                        if (newQuirkId is not null && sim.State.Catalog.FindQuirk(newQuirkId) is { } quirk)
                        {
                            sim.Publish(new KnownIssueDiscovered(now, newQuirkId, quirk.Name));
                        }

                    }
                }
                else if (sim.Content.Defects.TryGet(id, out var def) && sim.CanAfford(def.RepairCost))
                {
                    sim.Pay(LedgerCategory.Recon, def.RepairCost, $"Parts: {def.Name}, {sim.Describe(car)}");
                    car.ReconSpent += def.RepairCost;
                    car.MutableDefects.RemoveAll(d => d.DefectId == id);
                    for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
                    {
                        var part = car.Parts[i];
                        if (sim.Content.VehicleParts[i].LegacyDefectId == id
                            && part.FaultState is PartFaultState.Failing or PartFaultState.Failed)
                        {
                            part.ReplaceWith(PartQualityTier.Oem, 96, car.ActualMileage, curesQuirk: false);
                        }
                    }

                    car.RecalculateCondition(sim.Content);
                    SymptomEngine.PruneResolvedSymptoms(sim.Content, car);
                    car.ReconDefectsFixed++;
                }

                NextRepair(sim, staff, mind, car, now, skillTime);
                break;

            case StaffTask.Detailing:
                if (now < mind.TaskUntil)
                {
                    break;
                }

                var balance = sim.Content.Balance.Staff;
                bool cleaned = !car.Detailed && sim.CanAfford((long)balance.DetailCost);
                if (cleaned)
                {
                    sim.Pay(LedgerCategory.Recon, (long)balance.DetailCost, $"Cleaning: {sim.Describe(car)}");
                    car.ReconSpent += (long)balance.DetailCost;
                    int qualityBonus = staff.Modifier(sim.Content, TraitModifiers.RepairQuality) > 0 ? 1 : 0;
                    car.Condition = Math.Min(99, car.Condition + balance.DetailConditionGain + qualityBonus);
                    car.Detailed = true;
                }

                sim.FreeLift(mind.LiftObjectId);
                car.ReconStep = null;
                car.ReconTicksLeft = 0;
                car.ReconInspected = true;
                var check = car.DeepTeardownRequested ? ShopCheck.Full : ShopCheck.Standard;
                if (check > car.ShopChecked) car.ShopChecked = check;
                car.DeepTeardownRequested = false;
                car.WaitingForPartsUntilDay = 0;
                var completedPlan = car.ActiveReconPlan;
                // An unaffordable repair can finish the visit without installing its kit.
                sim.PartsMarket.ReturnUnusedKits(completedPlan);
                int foundProblems = completedPlan is null ? car.ReconDefectsFound : completedPlan.DiagnosedCount + completedPlan.MisdiagnosedCount;
                int repairs = completedPlan?.Items.Count(item => item.Completed && item.Tier != RepairTier.Skip) ?? car.ReconDefectsFixed;
                car.ReconDefectsFound = 0;
                car.ReconDefectsFixed = 0;
                car.ActiveReconPlan = null;
                sim.ReleaseIfUpToStandard(car);
                sim.ReturnFromRecon(car);
                var price = sim.FollowRepairWithPrice(car);
                sim.Publish(new ReconFinished(now, car.Id, foundProblems, repairs, car.ReconSpent, price.Old, price.New, cleaned));
                sim.CompleteGoal(Goals.FixOne);
                staff.CarsRepaired++;
                if (staff.GainExperience(0.40))
                {
                    sim.Publish(new StaffSkillImproved(now, staff.Id, staff.Name, staff.SkillScore));
                }

                person.Think("Good as new", now + SimTime.TicksPerMinute * 10, true);
                StaffSystem.BackToPost(sim, person, mind);
                break;
        }
    }

    private static bool TryPauseForOrderedParts(Simulation sim, Person person, StaffMind mind, Car car, long now)
    {
        if (car.ActiveReconPlan is not { } plan || car.WaitingForPartsUntilDay < 0)
        {
            return false;
        }

        if (car.WaitingForPartsUntilDay > sim.Today)
        {
            sim.FreeLift(mind.LiftObjectId);
            sim.ReturnFromRecon(car);
            StaffSystem.BackToPost(sim, person, mind);
            return true;
        }

        if (car.WaitingForPartsUntilDay > 0)
        {
            // The ordered parts already arrived (the car came back to recon by hand): don't order them again.
            car.WaitingForPartsUntilDay = -1;
            return false;
        }

        int maxLead = 0;
        string? slowestPart = null;
        foreach (var item in plan.Items.Where(i => !i.Completed && i.Tier != RepairTier.Skip))
        {
            int lead = DiagnosticEngine.ComputeLeadDays(sim.Content, sim.State.Catalog, sim.State.PartsMarket, car, item.PartId, item.Tier);
            if (lead <= 0)
            {
                continue;
            }

            string catId = PartCategoryCatalog.CategoryOf(item.PartId);
            int stocked = sim.State.PartsMarket.StockCount(catId);
            sim.PartsMarket.RecordRequest(sim.Today, catId, stocked > 0 ? 0 : lead);
            if (stocked > 0)
            {
                sim.State.PartsMarket.MutableStockUnits[catId] = stocked - 1;
                if (sim.Content.PartCategories.TryGet(catId, out var catDef))
                {
                    item.StockKitCredit = catDef.StockUnitCost;
                }

                continue;
            }

            if (lead > maxLead)
            {
                maxLead = lead;
                slowestPart = sim.Content.VehicleParts[(int)item.PartId].Name;
            }
        }

        if (maxLead <= 0)
        {
            car.WaitingForPartsUntilDay = -1;
            return false;
        }

        car.WaitingForPartsUntilDay = sim.Today + maxLead;
        sim.FreeLift(mind.LiftObjectId);
        sim.ReturnFromRecon(car);
        sim.Publish(new CarWaitingForParts(now, car.Id, slowestPart ?? "parts", car.WaitingForPartsUntilDay));
        person.Think($"Waiting {maxLead}d for {slowestPart ?? "parts"}", now + SimTime.TicksPerMinute * 12, false);
        StaffSystem.BackToPost(sim, person, mind);
        return true;
    }

    private static void NextRepair(Simulation sim, StaffMember staff, StaffMind mind, Car car, long now, double skillTime)
    {
        if (mind.MutableRepairsLeft.TryPeek(out string? next))
        {
            var repair = Repair(sim, staff, car, next, skillTime);
            if (repair.Ticks > 0)
            {
                StartTimedStep(car, mind, StaffTask.Repairing, repair.Step, now, repair.Ticks);
                return;
            }
        }

        mind.MutableRepairsLeft.Clear();
        StartTimedStep(car, mind, StaffTask.Detailing, "cleaning", now, CleaningTicks(skillTime));
    }

    private static double LaborFactor(StaffMember staff, double speed) => (1.3 - 0.6 * (staff.RepairSkill / 100.0)) / speed;

    private static (string Step, long Ticks) Inspection(Car car, double factor) => car.DeepTeardownRequested
        ? ("teardown", (long)(SimTime.TicksPerHour * 3.0 * factor))
        : ("inspection", (long)(SimTime.TicksPerHour * factor));

    private static long CleaningTicks(double factor) => (long)(SimTime.TicksPerMinute * 45 * factor);

    private static (string Step, long Ticks) Repair(Simulation sim, StaffMember? staff, Car car, string id, double factor)
    {
        string step = $"repair:{id}";
        double hours;
        if (car.ActiveReconPlan?.Items.FirstOrDefault(i => VehicleComponentCatalog.ToContentId(i.PartId) == id) is { } item)
        {
            double specialty = staff is null ? 1 : DiagnosticEngine.SpecialtyLaborMultiplier(sim.State.Catalog, staff, car, item.PartId);
            hours = Math.Max(0.25, item.LaborHours * specialty);
            step += $":{item.Tier}";
        }
        else hours = sim.Content.Defects.TryGet(id, out var def) ? def.RepairHours : 0;
        return (step, (long)(hours * SimTime.TicksPerHour * factor));
    }

    // Only forecast work that the player knows about. Until assignment use standard labor times.
    internal static long LaborLeft(Simulation sim, Car car, StaffMind? mind, StaffMember? candidate = null)
    {
        var tech = candidate ?? ((mind?.StaffId ?? car.RepairMechanicId) is { } techId ? sim.FindStaff(techId) : null);
        double factor = tech is null ? 1 : LaborFactor(tech, tech.WorkSpeed(sim.Content));
        var task = mind?.ResumeTask ?? mind?.Task;
        long Current(string step, long duration)
        {
            if (step != car.ReconStep) return duration;
            if (mind is not null && task is StaffTask.Inspecting or StaffTask.Repairing or StaffTask.Detailing)
                return Math.Max(0, mind.ResumeTask is null ? mind.TaskUntil - sim.Clock.Tick : mind.ResumeRemaining);
            return car.ReconTicksLeft > 0 ? car.ReconTicksLeft : duration;
        }

        if (!car.ReconInspected && car.ActiveReconPlan is null)
        {
            var inspection = Inspection(car, factor);
            return Current(inspection.Step, inspection.Ticks);
        }

        long ticks = Current("cleaning", CleaningTicks(factor));
        if (task == StaffTask.Detailing) return ticks;
        IEnumerable<string> jobs = task == StaffTask.Repairing ? mind!.RepairsLeft
            : car.ActiveReconPlan is { } plan
                ? plan.Items.Where(i => !i.Completed && i.Tier != RepairTier.Skip).Select(i => VehicleComponentCatalog.ToContentId(i.PartId))
                : car.Defects.Where(d => d.Known).Select(d => d.DefectId);
        bool first = true;
        foreach (string id in jobs)
        {
            var repair = Repair(sim, tech, car, id, factor);
            if (repair.Ticks <= 0) break;
            ticks += first ? Current(repair.Step, repair.Ticks) : repair.Ticks;
            first = false;
        }
        return ticks;
    }

    private static void StartTimedStep(Car car, StaffMind mind, StaffTask task, string step, long now, long duration)
    {
        long remaining = car.ReconStep == step && car.ReconTicksLeft > 0 ? car.ReconTicksLeft : duration;
        car.ReconStep = step;
        car.ReconTicksLeft = remaining;
        mind.Task = task;
        mind.TaskStarted = now - Math.Max(0, duration - remaining);
        mind.TaskUntil = now + remaining;
    }
}
