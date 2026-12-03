using DealershipTycoon.Sim.Events;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// A piece of sim logic that runs every tick, in a fixed order set by <see cref="Simulation"/>.
/// Systems hold no state of their own that matters across ticks; anything that must survive a save
/// lives in <see cref="State.SimState"/>.
/// </summary>
internal interface ISimSystem
{
    void Tick(Simulation sim);
}

/// <summary>Moves time forward one tick and announces new days and the store opening or closing. Runs last.</summary>
internal sealed class ClockSystem : ISimSystem
{
    public void Tick(Simulation sim)
    {
        var clock = sim.Clock;
        int dayBefore = clock.DayIndex;
        bool openBefore = sim.IsStoreOpen;

        clock.Advance();

        if (clock.DayIndex != dayBefore)
        {
            sim.Publish(new DayStarted(clock.Tick, clock.DayIndex, clock.CurrentDate));
        }

        bool openAfter = sim.IsStoreOpen;
        if (openAfter != openBefore)
        {
            sim.Publish(openAfter ? new StoreOpened(clock.Tick) : new StoreClosed(clock.Tick));
        }
    }
}
