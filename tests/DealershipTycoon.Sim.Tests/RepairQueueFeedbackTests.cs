using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;
public class RepairQueueFeedbackTests
{
    [Fact]
    public void Balancing_previews_without_double_counting_and_preserves_other_reservations_and_queue_order()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var first = Assert.Single(sim.Staff, s => s.Role == "recon_tech");
        var second = new StaffMember(sim.State.NewId(), "Second", "recon_tech", first.Skill, [], 100)
            { RepairSkill = first.RepairSkill };
        sim.State.MutableStaff.Add(second);
        var ids = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(3).Select(c => c.Id).ToArray();
        Assert.Equal(3, ids.Length);
        foreach (int id in ids) Assert.True(new SendToReconCommand(id, true).Execute(sim).Succeeded);
        Assert.True(new AssignRepairMechanicCommand(ids, first.Id).Execute(sim).Succeeded);
        long each = sim.ForecastRepair(sim.Cars[ids[0]]).LaborTicks;
        var preview = sim.PreviewRepairAssignments([ids[1], ids[0], ids[1]]);
        var load = preview.Loads.Single(l => l.Mechanic.Id == first.Id);
        Assert.Equal(3 * each, load.CurrentTicks);
        Assert.Equal(load.CurrentTicks, load.WithAllTicks);
        Assert.Equal(2, preview.Assignments.Length);
        Assert.Contains(preview.Assignments, a => a.StaffId == second.Id);
        Assert.All(ids, id => Assert.Equal(first.Id, sim.Cars[id].RepairMechanicId));
        var command = new BalanceRepairJobsCommand(preview.Assignments);
        Assert.True(command.Execute(sim).Succeeded);
        Assert.Equal(ids, sim.WaitingRepairIds());
        Assert.Equal(first.Id, sim.Cars[ids[2]].RepairMechanicId);
        foreach (var tech in preview.Loads)
            Assert.Equal(tech.BalancedTicks, ids.Select(id => sim.Cars[id]).Where(c => c.RepairMechanicId == tech.Mechanic.Id)
                .Sum(c => sim.ForecastRepair(c).LaborTicks));
        Assert.False(command.Execute(sim).Succeeded);
        Assert.True(new AssignRepairMechanicCommand(ids, null).Execute(sim).Succeeded);
        var stale = new BalanceRepairJobsCommand(sim.PreviewRepairAssignments(ids).Assignments);
        Assert.True(sim.PullFromRepairLine(ids[2]).Succeeded);
        Assert.False(stale.Execute(sim).Succeeded);
        Assert.All(ids, id => Assert.Null(sim.Cars[id].RepairMechanicId));
    }

    [Fact]
    public void Dealer_sale_rechecks_the_approval_and_finances_then_frees_the_job()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var car = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall);
        Assert.True(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);
        car.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        var sale = new SellPendingRepairCommand(car.Id, sim.Guide.Wholesale(car), car.FloorplanOwed, car.TotalInvested);
        Assert.False((sale with { Offer = sale.Offer + 1 }).Execute(sim).Succeeded);
        Assert.False((sale with { Payoff = sale.Payoff + 1 }).Execute(sim).Succeeded);
        Assert.False((sale with { Invested = sale.Invested + 1 }).Execute(sim).Succeeded);
        car.ActiveReconPlan.AwaitingApproval = false;
        Assert.False(sale.Execute(sim).Succeeded);
        Assert.Contains(car.Id, sim.State.ReconQueue);
        car.ActiveReconPlan.AwaitingApproval = true;
        long cash = sim.Ledger.Cash;
        Assert.True(sale.Execute(sim).Succeeded);
        Assert.DoesNotContain(car.Id, sim.State.ReconQueue);
        Assert.Null(sim.FindCar(car.Id));
        Assert.Equal(cash + sale.Offer - sale.Payoff, sim.Ledger.Cash);
        Assert.Equal(sale.Offer - sale.Invested, sim.Ledger.Disposals[^1].Profit);
        Assert.False(sale.Execute(sim).Succeeded);
    }

    [Fact]
    public void Another_mechanic_can_take_the_next_job_but_cannot_claim_reserved_work()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var first = Assert.Single(sim.Staff, s => s.Role == "recon_tech");
        var second = new StaffMember(sim.State.NewId(), "Second", "recon_tech", .95, [], 100);
        sim.State.MutableStaff.Add(second);
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToArray();
        foreach (var car in cars) Assert.True(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);
        Assert.True(new AssignRepairMechanicCommand([cars[0].Id], second.Id).Execute(sim).Succeeded);
        Assert.True(sim.ForecastRepair(cars[0]).LaborTicks < sim.ForecastRepair(cars[1]).LaborTicks);
        StaffSystem.ClockIn(sim, first);
        var worker = sim.FindPerson(first.PersonId)!;
        Assert.True(ReconWork.TryStart(sim, worker, worker.Staff!));
        Assert.Equal(cars[1].Id, Assert.Single(sim.CarOnLift).Value);
        Assert.False(new AssignRepairMechanicCommand([cars[0].Id, cars[1].Id], null).Execute(sim).Succeeded);
        Assert.Equal(second.Id, cars[0].RepairMechanicId);
        Assert.True(new FireCommand(first.Id).Execute(sim).Succeeded);
        StaffSystem.ClockIn(sim, second);
        var specialist = sim.FindPerson(second.PersonId)!;
        Assert.True(ReconWork.TryStart(sim, specialist, specialist.Staff!));
        Assert.Equal(cars[0].Id, Assert.Single(sim.CarOnLift).Value);
        Assert.True(new FireCommand(second.Id).Execute(sim).Succeeded);
        Assert.Null(cars[0].RepairMechanicId);
        Assert.Empty(sim.CarOnLift);
    }

    [Fact]
    public void Reservations_survive_approval_parts_and_reload_and_end_with_the_visit()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var tech = Assert.Single(sim.Staff, s => s.Role == "recon_tech");
        var other = sim.Staff.First(s => s.Role != "recon_tech");
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToArray();
        var ids = cars.Select(c => c.Id).ToArray();
        Assert.False(new AssignRepairMechanicCommand(ids, tech.Id).Execute(sim).Succeeded);
        foreach (var car in cars) Assert.True(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);
        Assert.False(new AssignRepairMechanicCommand(ids, other.Id).Execute(sim).Succeeded);
        Assert.True(new AssignRepairMechanicCommand(ids, tech.Id).Execute(sim).Succeeded);
        cars[0].ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        cars[0].ReconInspected = true;
        sim.ReturnFromRecon(cars[0]);
        Assert.Equal(tech.Id, cars[0].RepairMechanicId);
        Assert.True(new ApproveReconPlanCommand(ids[0]).Execute(sim).Succeeded);
        cars[0].WaitingForPartsUntilDay = sim.Today + 2;
        sim.ReturnFromRecon(cars[0]);
        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(save)));
        Assert.All(ids, id => Assert.Equal(tech.Id, loaded.Cars[id].RepairMechanicId));
        Assert.True(new AssignRepairMechanicCommand(ids, null).Execute(loaded).Succeeded);
        Assert.All(ids, id => Assert.Null(loaded.Cars[id].RepairMechanicId));
        Assert.True(new AssignRepairMechanicCommand(ids, tech.Id).Execute(loaded).Succeeded);
        Assert.True(loaded.PullFromRepairLine(ids[1]).Succeeded);
        Assert.True(loaded.SkipRepairs(ids[0]).Succeeded);
        Assert.All(ids, id => Assert.Null(loaded.Cars[id].RepairMechanicId));
    }

    [Fact]
    public void Forecast_stops_at_diagnosis_and_uses_the_running_or_paused_timer()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var car = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall);
        Assert.True(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);
        Assert.Equal(new RepairForecast(3 * SimTime.TicksPerHour, true, false, null), sim.ForecastRepair(car));
        for (int i = 0; i < SimTime.TicksPerDay && car.ReconStep != "teardown"; i++) sim.Tick();
        var mind = Assert.Single(sim.People.Values, p => p.Staff?.Task == StaffTask.Inspecting).Staff!;
        var active = sim.ForecastRepair(car);
        Assert.True(active.InspectionOnly);
        Assert.Equal(mind.TaskUntil - sim.Clock.Tick, active.LaborTicks);
        Assert.Equal(mind.TaskUntil, active.FinishTick);
        sim.Tick();
        Assert.Equal(active.LaborTicks - 1, sim.ForecastRepair(car).LaborTicks);
        mind.ResumeTask = mind.Task;
        mind.Task = StaffTask.UsingNeed;
        mind.ResumeRemaining = 234;
        Assert.Equal(new RepairForecast(234, true, true, null), sim.ForecastRepair(car));
        var other = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall && !sim.IsAwaitingRepair(c));
        Assert.True(new SendToReconCommand(other.Id).Execute(sim).Succeeded);
        var preview = sim.PreviewRepairAssignments([car.Id, other.Id]);
        Assert.Equal(other.Id, Assert.Single(preview.Assignments).CarId);
        Assert.Equal(234, Assert.Single(preview.Loads).CurrentTicks);
    }

    [Fact]
    public void Plan_forecast_uses_saved_partial_work_and_excludes_completed_and_skipped_items()
    {
        var sim = CustomerTests.StockedLot(1);
        var car = Assert.Single(sim.Cars.Values);
        var plan = new ReconPlan { AwaitingApproval = true };
        plan.MutableItems.Add(new ReconPlanItem(PartId.Tires, RepairTier.Oem, 100, 3, 0));
        plan.MutableItems.Add(new ReconPlanItem(PartId.Radiator, RepairTier.Skip, 0, 6, 0));
        plan.MutableItems.Add(new ReconPlanItem(PartId.WaterPump, RepairTier.Oem, 150, 5, 0) { Completed = true });
        plan.MutableItems.Add(new ReconPlanItem(PartId.StarterMotor, RepairTier.Oem, 120, 1, 0));
        car.ReconInspected = true;
        car.ActiveReconPlan = plan;
        Assert.Equal(new RepairForecast(SimTime.TicksFromMinutes(285), false, false, null), sim.ForecastRepair(car));
        car.ReconStep = $"repair:{VehicleComponentCatalog.ToContentId(PartId.Tires)}:{RepairTier.Oem}";
        car.ReconTicksLeft = SimTime.TicksFromMinutes(10);
        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(save)));
        Assert.Equal(SimTime.TicksFromMinutes(115), loaded.ForecastRepair(loaded.Cars[car.Id]).LaborTicks);
    }

    [Fact]
    public void Finish_projection_skips_nights_and_closed_days()
    {
        var sim = TestContent.NewGame(3);
        int day = sim.Today + 1;
        Assert.True(new SetStoreHoursCommand(new TimeOnly(9, 0), new TimeOnly(11, 0),
            [sim.Calendar.DayOfWeekOf(day), sim.Calendar.DayOfWeekOf(day + 3)]).Execute(sim).Succeeded);
        long nextShift = (long)(day + 3) * SimTime.TicksPerDay + 9 * SimTime.TicksPerHour;
        Assert.Equal(nextShift, sim.ProjectShopFinish(2 * SimTime.TicksPerHour));
        Assert.Equal(nextShift + 123, sim.ProjectShopFinish(2 * SimTime.TicksPerHour + 123));
    }

    [Fact]
    public void A_queue_distinguishes_mechanic_availability_a_reserved_lift_and_a_break()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToArray();
        foreach (var car in cars) Assert.True(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);

        var beforeOpening = sim.ReconStatuses(out var capacity);
        Assert.All(beforeOpening, status => Assert.Equal(ReconStage.AfterHours, status.Stage));
        Assert.Equal(1, capacity.FreeLifts);
        bool sawMechanicUnavailable = false;
        for (int tick = 0; tick < SimTime.TicksPerDay && sim.CarOnLift.Count == 0; tick++)
        {
            sim.Tick();
            var current = sim.ReconStatuses(out capacity);
            sawMechanicUnavailable |= capacity.FreeLifts == 1 && current.Any(s => s.Stage == ReconStage.WaitingForTech);
        }

        Assert.True(sawMechanicUnavailable);
        var assignment = Assert.Single(sim.CarOnLift);
        Assert.Equal(cars[0].Id, assignment.Value);
        var queued = sim.ReconStatuses(out capacity);
        Assert.Equal(0, capacity.FreeLifts);
        Assert.Equal(ReconStage.WaitingForLift, queued.Single(s => s.CarId == cars[1].Id).Stage);

        var worker = Assert.Single(sim.People.Values, p => p.Staff is { Role: "recon_tech" }).Staff!;
        worker.ResumeTask = worker.Task;
        worker.Task = StaffTask.UsingNeed;
        var paused = sim.ReconStatuses(out capacity);
        Assert.Equal(ReconStage.OnBreak, paused.Single(s => s.CarId == cars[0].Id).Stage);
        Assert.Equal(ReconStage.WaitingForLift, paused.Single(s => s.CarId == cars[1].Id).Stage);
        Assert.Equal(0, capacity.FreeLifts);
    }

    [Fact]
    public void Queue_confirms_waiting_then_really_inspects_and_finishes_when_the_shop_opens()
    {
        var sim = TestContent.NewGame(3); DemoSetup.Build(sim); sim.ProcessCommands();
        var car = sim.Cars.Values.First();
        Assert.True(new SendToReconCommand(car.Id).Execute(sim).Succeeded);
        var events = new List<SimEvent>(); sim.DrainEvents(events);
        Assert.Contains(events, e => e is ReconQueued q && q.CarId == car.Id);
        Assert.Equal(CarStatus.OnStall, car.Status);
        Assert.Equal(ReconStage.AfterHours, sim.ReconStatuses().Single(s => s.CarId == car.Id).Stage);
        Assert.False(new SendToReconCommand(car.Id).Execute(sim).Succeeded);
        Assert.Single(sim.State.ReconQueue, id => id == car.Id);
        for (int tick = 0; tick < SimTime.TicksPerDay * 4 && !events.OfType<ReconFinished>().Any(e => e.CarId == car.Id); tick++)
        { sim.Tick(); sim.DrainEvents(events); }
        Assert.Contains(events, e => e is ReconFinished r && r.CarId == car.Id);
        Assert.True(car.ReconInspected);
        Assert.DoesNotContain(car.Id, sim.State.ReconQueue);
    }
    [Fact]
    public void Reinspection_cannot_discard_a_paused_estimate_or_bypass_ordered_parts()
    {
        var sim = CustomerTests.StockedLot(cars: 1); var car = sim.Cars.Values.First();
        var plan = new ReconPlan { AwaitingApproval = true }; car.ActiveReconPlan = plan;
        Assert.False(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);
        Assert.Same(plan, car.ActiveReconPlan);
        plan.AwaitingApproval = false; car.WaitingForPartsUntilDay = sim.Today + 2;
        Assert.False(new SendToReconCommand(car.Id).Execute(sim).Succeeded);
        Assert.Equal(sim.Today + 2, car.WaitingForPartsUntilDay);
    }

    [Fact]
    public void A_car_still_waiting_its_turn_can_leave_the_line_but_one_being_worked_on_cannot()
    {
        var sim = TestContent.NewGame(3); DemoSetup.Build(sim); sim.ProcessCommands();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToList();
        var stalls = cars.Select(c => c.StallId).ToList();
        foreach (var car in cars) Assert.True(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);
        Assert.All(cars, c => Assert.True(sim.CanPullFromRepairLine(c)));

        new PullCarsFromRepairLineCommand([cars[1].Id]).Execute(sim);
        Assert.Equal(CarStatus.OnStall, cars[1].Status);
        Assert.Equal(stalls[1], cars[1].StallId);
        Assert.False(cars[1].DeepTeardownRequested);
        Assert.DoesNotContain(cars[1].Id, sim.State.ReconQueue);

        for (int tick = 0; tick < SimTime.TicksPerDay && cars[0].Status != CarStatus.InRecon; tick++) sim.Tick();
        Assert.Equal(CarStatus.InRecon, cars[0].Status);
        Assert.False(sim.CanPullFromRepairLine(cars[0]));
        var events = new List<SimEvent>(); sim.DrainEvents(events); events.Clear();
        new PullCarsFromRepairLineCommand([cars[0].Id]).Execute(sim); sim.DrainEvents(events);
        Assert.Single(events.OfType<BulkActionFinished>().Single().Skipped);
        Assert.Equal(CarStatus.InRecon, cars[0].Status);
    }

    [Fact]
    public void A_waiting_car_can_still_sell_and_then_leaves_the_line()
    {
        var sim = TestContent.NewGame(3); DemoSetup.Build(sim); sim.ProcessCommands();
        var car = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall);
        Assert.True(new SendToReconCommand(car.Id).Execute(sim).Succeeded);

        Assert.True(new WholesaleCarCommand(car.Id).Execute(sim).Succeeded);

        Assert.Null(sim.FindCar(car.Id));
        Assert.DoesNotContain(car.Id, sim.State.ReconQueue);
    }

    [Fact]
    public void A_waiting_car_stays_parked_through_a_save_and_so_does_an_older_unstarted_one()
    {
        var sim = TestContent.NewGame(3); DemoSetup.Build(sim); sim.ProcessCommands();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(2).ToList();
        foreach (var car in cars) Assert.True(new SendToReconCommand(car.Id).Execute(sim).Succeeded);
        cars[1].Status = CarStatus.InRecon; // how earlier builds saved a car that was only waiting

        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        Assert.Equal(cars.Select(c => c.Id), loaded.State.ReconQueue);
        Assert.All(cars, c => Assert.Equal(CarStatus.OnStall, loaded.FindCar(c.Id)!.Status));
    }

    [Theory]
    [InlineData(RepairMove.Front, "31", "1302")]
    [InlineData(RepairMove.Back, "20", "1302")]
    [InlineData(RepairMove.Earlier, "21", "1203")]
    [InlineData(RepairMove.Later, "21", "0312")]
    [InlineData(RepairMove.Earlier, "31", "1032")]
    [InlineData(RepairMove.Later, "20", "1032")]
    [InlineData(RepairMove.OldestStockFirst, "320", "2130")]
    public void Group_moves_preserve_dispatch_order_and_unselected_jobs(RepairMove move, string selection, string expected)
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(4).ToArray();
        foreach (var car in cars) Assert.True(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);
        cars[0].AcquiredDay = sim.Today;
        cars[2].AcquiredDay = cars[3].AcquiredDay = sim.Today - 5;
        int[] Ids(string indexes) => indexes.Select(i => cars[i - '0'].Id).ToArray();
        Assert.True(new MoveRepairsCommand(Ids(selection), move).Execute(sim).Succeeded);
        Assert.Equal(Ids(expected), sim.WaitingRepairIds());
        Assert.False(new MoveRepairsCommand([cars[3].Id, -1], RepairMove.Front).Execute(sim).Succeeded);
        Assert.Equal(Ids(expected), sim.State.ReconQueue);
    }

    [Fact]
    public void Priority_survives_a_reload_and_does_not_displace_assigned_work()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).Take(4).ToArray();
        Assert.Equal(4, cars.Length);
        foreach (var car in cars) Assert.True(new SendToReconCommand(car.Id, true).Execute(sim).Succeeded);
        Assert.False(sim.CanPrioritizeRepair(cars[0]));
        Assert.True(sim.CanPrioritizeRepair(cars[2]));
        Assert.True(new PrioritizeRepairCommand(cars[2].Id).Execute(sim).Succeeded);

        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(save)));
        Assert.Equal(new[] { cars[2].Id, cars[0].Id, cars[1].Id, cars[3].Id }, loaded.State.ReconQueue);
        for (int tick = 0; tick < SimTime.TicksPerDay && loaded.CarOnLift.Count == 0; tick++) loaded.Tick();
        var assignment = Assert.Single(loaded.CarOnLift);
        Assert.Equal(cars[2].Id, assignment.Value);
        Assert.False(new PrioritizeRepairCommand(cars[2].Id).Execute(loaded).Succeeded);
        Assert.False(new MoveRepairsCommand([cars[2].Id, cars[3].Id], RepairMove.Back).Execute(loaded).Succeeded);
        Assert.Equal(new[] { cars[0].Id, cars[1].Id, cars[3].Id }, loaded.WaitingRepairIds());
        Assert.True(new PrioritizeRepairCommand(cars[3].Id).Execute(loaded).Succeeded);
        Assert.Equal(assignment, Assert.Single(loaded.CarOnLift));
        Assert.Equal(new[] { cars[2].Id, cars[3].Id, cars[0].Id, cars[1].Id }, loaded.State.ReconQueue);
    }
}
