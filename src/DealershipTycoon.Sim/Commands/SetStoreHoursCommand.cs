using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.State;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Sets when the store is open. If that opens or closes the store right now, the matching event fires.</summary>
public sealed record SetStoreHoursCommand(TimeOnly OpenTime, TimeOnly CloseTime, IReadOnlyList<DayOfWeek> OpenDays) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        if (StoreHoursRules.Check(OpenTime, CloseTime, OpenDays) is { } problem)
        {
            return CommandResult.Fail($"Can't set those hours: {problem}");
        }

        bool wasOpen = sim.IsStoreOpen;
        sim.State.StoreHours = new StoreHours(OpenTime, CloseTime, OpenDays);
        long tick = sim.Clock.Tick;
        sim.Publish(new StoreHoursChanged(tick));

        bool isOpen = sim.IsStoreOpen;
        if (isOpen != wasOpen)
        {
            sim.Publish(isOpen ? new StoreOpened(tick) : new StoreClosed(tick));
        }

        return CommandResult.Ok;
    }
}
