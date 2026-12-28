using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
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
        // A freshly created starter career has 3 pre-stocked cars, but Goal 1 is still undone.
        var starter = PlayableScenarios.Create(TestContent.Database, "used_lot_1985", 3);
        var starterEvents = new List<SimEvent>();
        for (int t = 0; t < SimTime.TicksPerMinute; t++) { starter.Tick(); starter.DrainEvents(starterEvents); }
        Assert.False(starter.IsGoalDone(Goals.BuyThree));
        Assert.Empty(starterEvents.OfType<GoalCompleted>());

        // Acquiring a car from auction completes BuyThree exactly once.
        starter.State.Rules.Sandbox = true;
        var lot = starter.State.Auction.Lots.OrderBy(l => l.RivalTopBid).First();
        var buyEvents = InventoryTests.Run(starter, new PlaceBidCommand(lot.Id, lot.RivalTopBid + 100));
        Assert.True(starter.IsGoalDone(Goals.BuyThree));
        Assert.Single(buyEvents.OfType<GoalCompleted>(), e => e.GoalId == Goals.BuyThree);

        // Further ticks do not re-publish the completed goal.
        var laterEvents = new List<SimEvent>();
        for (int t = 0; t < SimTime.TicksPerMinute; t++) { starter.Tick(); starter.DrainEvents(laterEvents); }
        Assert.Empty(laterEvents.OfType<GoalCompleted>());

        // Selling a car for a profit, then enough profit overall.
        starter.Ledger.MutableDisposals.Add(new CarDisposal(starter.Today, DisposalKind.Retail, "test", 5_000, 3_500, 4));
        Goals.Check(starter);
        Assert.True(starter.IsGoalDone(Goals.SellForProfit));
        Assert.False(starter.IsGoalDone(Goals.ProfitTarget));
        starter.Ledger.MutableDisposals.Add(new CarDisposal(starter.Today, DisposalKind.Auction, "test", 4_000, 3_400, 9));
        Goals.Check(starter);
        Assert.True(starter.IsGoalDone(Goals.ProfitTarget));

        // Done means done: losing the cars and staff later doesn't undo anything.
        starter.State.MutableCars.Clear();
        starter.State.MutableStaff.Clear();
        Goals.Check(starter);
        Assert.True(starter.IsGoalDone(Goals.BuyThree));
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

        // Pre-Build-244 completed/established saves only stored LegacyAll; loading stays tutorial-free.
        var legacy = sim.CreateSave() with { Extra = sim.CreateSave().Extra with { CompletedGoals = Goals.LegacyAll.ToList() } };
        var legacyLoaded = Simulation.FromSave(sim.Content, legacy);
        Assert.All(Goals.All, g => Assert.True(legacyLoaded.IsGoalDone(g)));
    }

    [Fact]
    public void Check_stock_and_add_parking_complete_through_expected_actions()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "used_lot_1985", 3);
        Assert.False(sim.IsGoalDone(Goals.CheckStock));
        Assert.False(sim.IsGoalDone(Goals.AddParking));

        // Gameplay steps cannot be bypassed with CompleteTutorialStepCommand.
        Assert.False(new CompleteTutorialStepCommand(Goals.SellForProfit).Execute(sim).Succeeded);
        Assert.True(new CompleteTutorialStepCommand(Goals.CheckStock).Execute(sim).Succeeded);
        Assert.True(sim.IsGoalDone(Goals.CheckStock));

        // Pricing one car or bulk-pricing also completes CheckStock.
        var pricedSingle = PlayableScenarios.Create(TestContent.Database, "used_lot_1985", 3);
        var car = pricedSingle.Cars.Values.First();
        Assert.True(new SetStickerPriceCommand(car.Id, car.StickerPrice + 100).Execute(pricedSingle).Succeeded);
        Assert.True(pricedSingle.IsGoalDone(Goals.CheckStock));

        var pricedAll = PlayableScenarios.Create(TestContent.Database, "used_lot_1985", 3);
        Assert.True(new PriceAllAtGuideCommand(0.05).Execute(pricedAll).Succeeded);
        Assert.True(pricedAll.IsGoalDone(Goals.CheckStock));

        // Starter lot has 4 stalls; placing 2 more reaches StarterParkingGoalStalls (6).
        sim.State.Rules.Sandbox = true;
        Assert.Equal(4, sim.World.Ground.Stalls.Count);
        Goals.Check(sim);
        Assert.False(sim.IsGoalDone(Goals.AddParking));
        InventoryTests.Run(sim, new PlaceStallCommand(0, new DealershipTycoon.Sim.Grid.TileCoord(29, 28), DealershipTycoon.Sim.Grid.GridRotation.R180));
        Goals.Check(sim);
        Assert.False(sim.IsGoalDone(Goals.AddParking));
        InventoryTests.Run(sim, new PlaceStallCommand(0, new DealershipTycoon.Sim.Grid.TileCoord(32, 28), DealershipTycoon.Sim.Grid.GridRotation.R180));
        Goals.Check(sim);
        Assert.True(sim.IsGoalDone(Goals.AddParking));
    }

    [Fact]
    public void Skipping_tutorial_completes_goals_without_unlocking_career_milestones()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "used_lot_1985", 3);
        Assert.True(new SkipTutorialCommand().Execute(sim).Succeeded);
        Assert.All(Goals.All, g => Assert.True(sim.IsGoalDone(g)));
        Assert.False(sim.IsUnlocked(Unlocks.ScrapYardAuction));
        Assert.False(sim.IsUnlocked(Unlocks.RepoAuction));
        Assert.False(sim.IsUnlocked(Unlocks.SalvageAuction));
    }
}
