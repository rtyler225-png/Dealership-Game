using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Systems;

/// <summary>A porter walks to a car and drives it to the stall it was asked to go to.</summary>
internal static class PorterWork
{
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

        return false;
    }

    public static void Update(Simulation sim, StaffMember staff, Person person, StaffMind mind, double walk)
    {
        var car = sim.FindCar(mind.CarId);
        if (mind.TargetStallId == 0)
        {
            if (car is null || !car.BatteryFlat)
            {
                StaffSystem.BackToPost(sim, person, mind);
                return;
            }

            if (person.Advance(walk))
            {
                sim.JumpStartCar(car.Id);
                person.Think("Jump-started it", sim.Clock.Tick + SimTime.TicksPerMinute * 8, true);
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

/// <summary>A recon tech takes the next queued car onto a free lift, inspects it, fixes what's known and details it.</summary>
internal static class ReconWork
{
    public static bool TryStart(Simulation sim, Person person, StaffMind mind)
    {
        var busyCars = sim.CarOnLift.Values.ToHashSet();
        var carId = sim.State.ReconQueue.FirstOrDefault(id => !busyCars.Contains(id));
        if (carId == 0 || sim.FindCar(carId) is not { Status: CarStatus.InRecon } car)
        {
            return false;
        }

        var lift = sim.ReconLifts().FirstOrDefault(l => !sim.CarOnLift.ContainsKey(l.Id));
        if (lift is null)
        {
            return false;
        }

        sim.PutOnLift(lift.Id, car);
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

        // At closing time the car waits on the lift and work starts over tomorrow.
        if (!sim.IsStoreOpen)
        {
            sim.FreeLift(mind.LiftObjectId);
            StaffSystem.BackToPost(sim, person, mind);
            return;
        }

        double skillTime = (1.3 - 0.6 * staff.Skill) / speed;
        switch (mind.Task)
        {
            case StaffTask.GoingToLift:
                if (!person.Advance(walk))
                {
                    break;
                }

                if (car.ReconInspected)
                {
                    // Picking up where yesterday left off: the remaining known problems, then the detail.
                    foreach (var defect in car.Defects.Where(d => d.Known))
                    {
                        mind.MutableRepairsLeft.Enqueue(defect.DefectId);
                    }

                    person.Think("Back to it", now + SimTime.TicksPerMinute * 10);
                    NextRepair(sim, mind, car, now, skillTime);
                }
                else
                {
                    mind.Task = StaffTask.Inspecting;
                    mind.TaskStarted = now;
                    mind.TaskUntil = now + (long)(SimTime.TicksPerHour * skillTime);
                    person.Think("Let's see what we've got", now + SimTime.TicksPerMinute * 10);
                }

                break;

            case StaffTask.Inspecting:
                if (now < mind.TaskUntil)
                {
                    break;
                }

                int found = 0;
                foreach (var defect in car.Defects.Where(d => !d.Known))
                {
                    if (sim.State.Random.Chance(0.5 + 0.4 * staff.Skill))
                    {
                        defect.Known = true;
                        found++;
                    }
                }

                mind.DefectsFound = found;
                car.ReconInspected = true;
                foreach (var defect in car.Defects.Where(d => d.Known))
                {
                    mind.MutableRepairsLeft.Enqueue(defect.DefectId);
                }

                NextRepair(sim, mind, car, now, skillTime);
                break;

            case StaffTask.Repairing:
                if (now < mind.TaskUntil)
                {
                    break;
                }

                string id = mind.MutableRepairsLeft.Dequeue();
                if (sim.Content.Defects.TryGet(id, out var def) && sim.CanAfford(def.RepairCost))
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
                    mind.DefectsFixed++;
                }

                NextRepair(sim, mind, car, now, skillTime);
                break;

            case StaffTask.Detailing:
                if (now < mind.TaskUntil)
                {
                    break;
                }

                var balance = sim.Content.Balance.Staff;
                if (sim.CanAfford((long)balance.DetailCost))
                {
                    sim.Pay(LedgerCategory.Recon, (long)balance.DetailCost, $"Detail: {sim.Describe(car)}");
                    car.ReconSpent += (long)balance.DetailCost;
                    car.Condition = Math.Min(98, car.Condition + balance.DetailConditionGain);
                }

                sim.FreeLift(mind.LiftObjectId);
                car.ReconInspected = false;
                sim.ReturnFromRecon(car);
                sim.Publish(new ReconFinished(now, car.Id, mind.DefectsFound, mind.DefectsFixed, car.ReconSpent));
                person.Think("Good as new", now + SimTime.TicksPerMinute * 10, true);
                StaffSystem.BackToPost(sim, person, mind);
                break;
        }
    }

    private static void NextRepair(Simulation sim, StaffMind mind, Car car, long now, double skillTime)
    {
        if (mind.MutableRepairsLeft.TryPeek(out string? next) && sim.Content.Defects.TryGet(next, out var def))
        {
            mind.Task = StaffTask.Repairing;
            mind.TaskStarted = now;
            mind.TaskUntil = now + (long)(def.RepairHours * SimTime.TicksPerHour * skillTime);
        }
        else
        {
            mind.MutableRepairsLeft.Clear();
            mind.Task = StaffTask.Detailing;
            mind.TaskStarted = now;
            mind.TaskUntil = now + (long)(SimTime.TicksPerMinute * 45 * skillTime);
        }
    }
}
