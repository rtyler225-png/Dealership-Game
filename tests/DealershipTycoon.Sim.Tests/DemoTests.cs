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
}
