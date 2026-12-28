using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim;

public sealed partial class Simulation
{
    public string? NightSkipBlock => LiveAuctionBlock ?? (IsStoreOpen ? "Available after the store closes."
        : People.Count != 0 || Vehicles.Count != 0 ? "Wait for everyone to leave the lot."
        : null);

    public long NextOpeningTick()
    {
        var hours = State.StoreHours;
        int day = Clock.DayIndex;
        long opening = (long)day * SimTime.TicksPerDay + SimTime.TicksFromMinutes(hours.OpenMinute);
        while (opening <= Clock.Tick || !hours.OpenDays.Contains(Calendar.DayOfWeekOf(day)))
        {
            day++;
            opening += SimTime.TicksPerDay;
        }
        return opening;
    }

    /// <summary>Runs a bounded batch of ordinary closed-hours ticks. Stops if the store or lot becomes active.</summary>
    public int AdvanceClosedTime(long targetTick, int tickBudget, bool yieldAtMidnight = false)
    {
        int ticks = 0;
        while (ticks < tickBudget && Clock.Tick < targetTick && NightSkipBlock is null)
        {
            Tick();
            ticks++;
            if (yieldAtMidnight && Clock.Tick % SimTime.TicksPerDay == 0)
            {
                break;
            }
        }
        return ticks;
    }
}
