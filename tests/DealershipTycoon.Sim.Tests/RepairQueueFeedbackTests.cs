using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;
public class RepairQueueFeedbackTests
{
    [Fact]
    public void Queue_confirms_waiting_then_really_inspects_and_finishes_when_the_shop_opens()
    {
        var sim = TestContent.NewGame(3); DemoSetup.Build(sim); sim.ProcessCommands();
        var car = sim.Cars.Values.First();
        Assert.True(new SendToReconCommand(car.Id).Execute(sim).Succeeded);
        var events = new List<SimEvent>(); sim.DrainEvents(events);
        Assert.Contains(events, e => e is ReconQueued q && q.CarId == car.Id);
        Assert.Equal(CarStatus.InRecon, car.Status);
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
}
