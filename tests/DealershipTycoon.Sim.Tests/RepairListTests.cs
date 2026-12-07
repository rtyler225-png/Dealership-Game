using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

/// <summary>After the shop has looked at a car, the owner can still pick parts to replace from what it found.</summary>
public class RepairListTests
{
    private static (Simulation Sim, Car Car) LookedAtCar()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        var car = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall && !c.IsFactoryNew);
        car.MutableDefects.Clear();
        car.MutableObservedSymptoms.Clear();
        foreach (var part in car.Parts)
        {
            part.ExactHealth = 90;
            part.FaultState = PartFaultState.Healthy;
            part.Knowledge = PartKnowledge.Verified;
        }

        car.ReconInspected = true;
        car.ShopChecked = ShopCheck.Standard;
        return (sim, car);
    }

    private static PartState Worn(Car car, PartId id, PartKnowledge knowledge, int reading = 0)
    {
        var part = car.Part(id);
        part.ExactHealth = 50;
        part.FaultState = PartFaultState.Worn;
        part.Knowledge = knowledge;
        part.CheckedHealth = reading;
        return part;
    }

    [Fact]
    public void Only_what_the_shop_noted_is_listed()
    {
        var (sim, car) = LookedAtCar();
        Assert.False(sim.CanPlanRepairs(car));

        Worn(car, PartId.Radiator, PartKnowledge.Checked, reading: 80); // worn, but it read as fine
        Worn(car, PartId.Alternator, PartKnowledge.Unknown);
        Assert.False(sim.CanPlanRepairs(car));
        Assert.False(new PlanRepairsCommand(car.Id).Execute(sim).Succeeded);

        Worn(car, PartId.StarterMotor, PartKnowledge.Checked, reading: 55);
        var brakes = Worn(car, PartId.Brakes, PartKnowledge.Verified);
        brakes.ExactHealth = 20;
        brakes.FaultState = PartFaultState.Failing;
        Assert.True(new PlanRepairsCommand(car.Id).Execute(sim).Succeeded);

        var plan = car.ActiveReconPlan!;
        Assert.True(plan.AwaitingApproval);
        Assert.Equal([PartId.StarterMotor, PartId.Brakes], plan.Items.Select(i => i.PartId).OrderBy(p => p != PartId.StarterMotor));
        // The bad part starts picked; the worn one waits for the owner to ask.
        Assert.NotEqual(RepairTier.Skip, plan.Items.Single(i => i.PartId == PartId.Brakes).Tier);
        Assert.Equal(RepairTier.Skip, plan.Items.Single(i => i.PartId == PartId.StarterMotor).Tier);
        Assert.True(plan.EstimatedTotalCost > 0);
        Assert.False(sim.IsForSale(car));
    }

    [Fact]
    public void Approving_the_list_replaces_the_parts_without_inspecting_again()
    {
        var (sim, car) = LookedAtCar();
        var radiator = Worn(car, PartId.Radiator, PartKnowledge.Verified);
        car.RecalculateCondition(sim.Content);
        int before = car.Condition;
        Assert.True(new PlanRepairsCommand(car.Id).Execute(sim).Succeeded);
        Assert.True(new SetReconPartTierCommand(car.Id, PartId.Radiator, RepairTier.Oem).Execute(sim).Succeeded);
        // A part that still works adds far less to the price than it costs.
        Assert.InRange(sim.Guide.ProjectedGain(car, car.ActiveReconPlan!), 0, car.ActiveReconPlan!.EstimatedTotalCost);
        Assert.True(new ApproveReconPlanCommand(car.Id).Execute(sim).Succeeded);

        var events = new List<SimEvent>();
        bool inspected = false;
        for (int tick = 0; tick < SimTime.TicksPerDay * 12 && !events.OfType<ReconFinished>().Any(e => e.CarId == car.Id); tick++)
        {
            sim.Tick();
            sim.DrainEvents(events);
            inspected |= sim.ReconStatuses().Any(s => s.CarId == car.Id && s.Stage == ReconStage.Inspecting);
        }

        Assert.Contains(events, e => e is ReconFinished r && r.CarId == car.Id && r.DefectsFixed == 1);
        Assert.False(inspected);
        Assert.Equal(PartFaultState.Healthy, radiator.FaultState);
        Assert.True(car.Condition > before);
        Assert.False(sim.CanPlanRepairs(car));
    }

    [Fact]
    public void A_resumed_work_order_reports_repairs_completed_before_and_after_loading()
    {
        var (sim, car) = LookedAtCar();
        Worn(car, PartId.Radiator, PartKnowledge.Verified);
        Worn(car, PartId.Alternator, PartKnowledge.Verified);
        Assert.True(new PlanRepairsCommand(car.Id).Execute(sim).Succeeded);
        var plan = car.ActiveReconPlan!;
        plan.DiagnosedCount = 2; // findings carried by an inspection plan before approval
        Assert.True(new SetReconPartTierCommand(car.Id, PartId.Radiator, RepairTier.Oem).Execute(sim).Succeeded);
        Assert.True(new SetReconPartTierCommand(car.Id, PartId.Alternator, RepairTier.Oem).Execute(sim).Succeeded);
        Assert.True(new ApproveReconPlanCommand(car.Id).Execute(sim).Succeeded);
        for (int tick = 0; tick < SimTime.TicksPerDay * 5 && !plan.Items.Any(item => item.Completed); tick++) sim.Tick();
        Assert.Single(plan.Items, item => item.Completed);

        var resumed = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        var events = new List<SimEvent>();
        for (int tick = 0; tick < SimTime.TicksPerDay * 5 && !events.OfType<ReconFinished>().Any(); tick++)
        {
            resumed.Tick();
            resumed.DrainEvents(events);
        }

        var finished = Assert.Single(events.OfType<ReconFinished>(), result => result.CarId == car.Id);
        Assert.Equal(2, finished.DefectsFound);
        Assert.Equal(2, finished.DefectsFixed);
        Assert.True(finished.Cleaned);
    }

    [Fact]
    public void Skipping_the_list_leaves_the_car_for_sale_and_the_list_available()
    {
        var (sim, car) = LookedAtCar();
        Worn(car, PartId.Radiator, PartKnowledge.Verified);
        Assert.True(new PlanRepairsCommand(car.Id).Execute(sim).Succeeded);

        Assert.True(new SkipRepairsOnCarsCommand([car.Id]).Execute(sim).Succeeded);

        Assert.Null(car.ActiveReconPlan);
        Assert.True(sim.CanPlanRepairs(car));
    }

    [Fact]
    public void A_full_inspection_settles_parts_that_were_only_suspected_or_estimated()
    {
        var (sim, car) = LookedAtCar();
        car.Part(PartId.EngineMounts).Knowledge = PartKnowledge.Suspected;
        car.Part(PartId.Radiator).Knowledge = PartKnowledge.Checked;

        DiagnosticEngine.RecordReadings(car, new StaffMember(99, "Tech", "recon_tech", 0.5, [], 80), deepTeardown: true, new SimRandom(3));

        Assert.All(car.Parts, p => Assert.Equal(PartKnowledge.Verified, p.Knowledge));
    }
}
