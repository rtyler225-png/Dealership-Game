using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class GoalsTests
{
    [Fact]
    public void A_new_career_starts_with_no_goals_done()
    {
        var sim = TestContent.NewGame(3);
        Assert.Empty(sim.State.CompletedGoals);
        Goals.Check(sim);
        Assert.Empty(sim.State.CompletedGoals);
    }

    [Fact]
    public void Goals_are_recorded_once_from_real_state_and_stay_done()
    {
        var sim = CustomerTests.StockedLot(cars: 3);
        var events = new List<SimEvent>();
        for (int t = 0; t < SimTime.TicksPerMinute; t++) { sim.Tick(); sim.DrainEvents(events); }
        Assert.True(sim.IsGoalDone(Goals.BuyThree));
        Assert.Single(events.OfType<GoalCompleted>(), e => e.GoalId == Goals.BuyThree);

        // Selling a car for a profit, then enough profit overall.
        sim.Ledger.MutableDisposals.Add(new CarDisposal(sim.Today, DisposalKind.Retail, "test", 5_000, 3_500, 4));
        Goals.Check(sim);
        Assert.True(sim.IsGoalDone(Goals.SellForProfit));
        Assert.False(sim.IsGoalDone(Goals.ProfitTarget));
        sim.Ledger.MutableDisposals.Add(new CarDisposal(sim.Today, DisposalKind.Auction, "test", 4_000, 3_400, 9));
        Goals.Check(sim);
        Assert.True(sim.IsGoalDone(Goals.ProfitTarget));

        // Done means done: losing the cars and staff later doesn't undo anything.
        sim.State.MutableCars.Clear();
        sim.State.MutableStaff.Clear();
        Goals.Check(sim);
        Assert.True(sim.IsGoalDone(Goals.BuyThree));
    }

    [Fact]
    public void Finishing_a_repair_completes_fix_one_up()
    {
        var sim = TestContent.NewGame(3); DemoSetup.Build(sim); sim.ProcessCommands();
        sim.State.MutableCompletedGoals.Clear(); // treat the demo as a fresh career for this check
        var car = sim.Cars.Values.First();
        Assert.True(new Commands.SendToReconCommand(car.Id).Execute(sim).Succeeded);
        for (int t = 0; t < SimTime.TicksPerDay * 4 && !sim.IsGoalDone(Goals.FixOne); t++) sim.Tick();
        Assert.True(sim.IsGoalDone(Goals.FixOne));
    }

    [Fact]
    public void Established_stores_have_no_goals_and_old_saves_load_with_all_done()
    {
        var late = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 3);
        Assert.All(Goals.All, g => Assert.True(late.IsGoalDone(g)));

        var sim = TestContent.NewGame(3);
        sim.CompleteGoal(Goals.HireSalesperson);
        var restored = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal([Goals.HireSalesperson], restored.State.CompletedGoals.ToArray());

        var old = sim.CreateSave() with { Extra = sim.CreateSave().Extra with { CompletedGoals = null } };
        Assert.All(Goals.All, g => Assert.True(Simulation.FromSave(sim.Content, old).IsGoalDone(g)));
    }
}
