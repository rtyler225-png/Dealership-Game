using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim.Tests;

/// <summary>The demo dealership is a full end-to-end run of every system together.</summary>
public class DemoTests
{
    [Theory]
    [InlineData(2024UL)]
    [InlineData(1UL)]
    [InlineData(77UL)]
    [InlineData(31337UL)]
    public void Demo_store_builds_cleanly_and_trades_for_a_week(ulong seed)
    {
        var sim = TestContent.NewGame(seed);
        DemoSetup.Build(sim);
        var events = new List<SimEvent>();
        sim.ProcessCommands();
        sim.DrainEvents(events);
        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Equal(3, sim.Staff.Count);
        Assert.Equal(8, sim.Cars.Count);

        for (int i = 0; i < SimTime.TicksPerDay * 7; i++)
        {
            sim.Tick();
            sim.DrainEvents(events);
            if (i % SimTime.TicksPerMinute == 0)
            {
                var staffPeople = sim.People.Values.Where(p => p.Kind == PersonKind.Staff).ToList();
                Assert.True(staffPeople.Count <= sim.Staff.Count, $"{staffPeople.Count} staff on the map for {sim.Staff.Count} hired at {sim.Clock}");
            }
        }

        Assert.NotEmpty(events.OfType<CarSold>());
    }

    [Fact]
    public void A_busy_store_saved_mid_day_loads_and_keeps_trading()
    {
        var sim = TestContent.NewGame(99);
        DemoSetup.Build(sim);
        sim.ProcessCommands();

        // Midday Tuesday: people everywhere, deals and test drives in progress.
        for (int i = 0; i < SimTime.TicksPerDay + SimTime.TicksPerHour * 5; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        var json = Save.SaveSerializer.Serialize(sim.CreateSave());
        var loaded = Simulation.FromSave(TestContent.Database, Save.SaveSerializer.Deserialize(json));
        Assert.Equal(sim.Cars.Count, loaded.Cars.Count);
        Assert.Equal(sim.Staff.Count, loaded.Staff.Count);
        Assert.All(loaded.Cars.Values, c => Assert.NotEqual(Inventory.CarStatus.OnTestDrive, c.Status));

        var events = new List<SimEvent>();
        for (int i = 0; i < SimTime.TicksPerDay * 2; i++)
        {
            loaded.Tick();
            loaded.DrainEvents(events);
        }

        Assert.Contains(events, e => e is CustomerArrived);
    }
}
