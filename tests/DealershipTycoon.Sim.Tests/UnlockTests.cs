using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class UnlockTests
{
    [Fact]
    public void A_new_career_starts_locked_and_unlocks_the_market_when_the_first_month_ends_once()
    {
        var sim = TestContent.NewGame(3);
        Assert.Empty(sim.State.Unlocked);
        var events = new List<SimEvent>();
        int days = 0;
        while (!sim.IsUnlocked(Unlocks.Market) && days++ < 40)
        {
            for (int t = 0; t < SimTime.TicksPerDay; t++) { sim.Tick(); sim.DrainEvents(events); }
        }

        Assert.True(sim.IsUnlocked(Unlocks.Market));
        Assert.True(sim.Calendar.IsMonthStart(sim.Today));
        for (int t = 0; t < SimTime.TicksPerDay * 40; t++) { sim.Tick(); sim.DrainEvents(events); }
        Assert.Single(events.OfType<SystemUnlocked>(), e => e.UnlockId == Unlocks.Market);
    }

    [Fact]
    public void Established_stores_start_unlocked_and_never_show_intro_cards()
    {
        var demo = TestContent.NewGame(3); DemoSetup.Build(demo); demo.ProcessCommands();
        var late = PlayableScenarios.Create(TestContent.Database, "regional_late", 3);
        foreach (var sim in new[] { demo, late })
        {
            Assert.All(Unlocks.All, id => Assert.True(sim.IsUnlocked(id)));
            var events = new List<SimEvent>();
            for (int t = 0; t < SimTime.TicksPerDay * 2; t++) { sim.Tick(); sim.DrainEvents(events); }
            Assert.Empty(events.OfType<SystemUnlocked>());
        }
    }

    [Fact]
    public void Unlocks_survive_saving_and_older_saves_load_fully_unlocked()
    {
        var sim = TestContent.NewGame(3);
        sim.Unlock(Unlocks.TradeIns);
        var restored = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal([Unlocks.TradeIns], restored.State.Unlocked.ToArray());

        var old = sim.CreateSave() with { Extra = sim.CreateSave().Extra with { Unlocked = null } };
        var migrated = Simulation.FromSave(sim.Content, old);
        Assert.All(Unlocks.All, id => Assert.True(migrated.IsUnlocked(id)));
    }

    [Fact]
    public void Checking_unlocks_reads_state_without_using_randomness()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 5);
        var before = sim.State.Random.GetState();
        Unlocks.CheckDaily(sim);
        Assert.Equal(before, sim.State.Random.GetState());
    }
}
