using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class OvernightSkipTests
{
    [Fact]
    public void Skip_requires_closed_hours_and_an_empty_lot_and_keeps_working_in_batches()
    {
        var sim = TestContent.NewGame();
        var save = sim.CreateSave();
        int openMinute = sim.State.StoreHours.OpenMinute;
        long opening = SimTime.TicksFromMinutes(openMinute);
        Assert.Equal(opening, sim.NextOpeningTick());

        var person = sim.AddPerson(PersonKind.Customer, default);
        long clock = sim.Clock.Tick;
        Assert.NotNull(sim.NightSkipBlock);
        Assert.Equal(0, sim.AdvanceClosedTime(opening, 50));
        Assert.Equal(clock, sim.Clock.Tick);
        sim.RemovePerson(person);
        Assert.Equal(50, sim.AdvanceClosedTime(opening, 50));

        sim = Simulation.FromSave(sim.Content, save with { Clock = save.Clock with { Tick = opening - 1 } });
        Assert.Equal(1, sim.AdvanceClosedTime(opening + 500, 500));
        Assert.Equal(opening, sim.Clock.Tick);
        Assert.True(sim.IsStoreOpen);
        Assert.NotNull(sim.NightSkipBlock);
    }

    [Fact]
    public void Skipping_after_saturday_closing_stops_at_monday_opening()
    {
        var sim = TestContent.NewGame();
        var save = sim.CreateSave();
        var hours = sim.State.StoreHours;
        long saturdayClose = 5L * SimTime.TicksPerDay + SimTime.TicksFromMinutes(hours.CloseMinute);
        sim = Simulation.FromSave(sim.Content, save with { Clock = save.Clock with { Tick = saturdayClose } });

        long opening = sim.NextOpeningTick();
        Assert.Equal(7L * SimTime.TicksPerDay + SimTime.TicksFromMinutes(hours.OpenMinute), opening);
        Assert.Equal(opening - saturdayClose, (long)sim.AdvanceClosedTime(opening, 50_000));
        Assert.Equal(DayOfWeek.Monday, sim.Clock.DayOfWeek);
        Assert.True(sim.IsStoreOpen);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        Assert.Equal(2, events.OfType<DayStarted>().Count());
        Assert.Single(events.OfType<StoreOpened>());
    }

    [Fact]
    public void Overnight_skip_runs_the_normal_two_am_theft_and_charges_the_deductible()
    {
        var sim = CustomerTests.StockedLot(cars: 1);
        sim.State.Rules.Sandbox = false;
        var car = sim.Cars.Values.Single();
        Assert.True(TheftSystem.RiskFor(sim, car) > 0);
        var save = sim.CreateSave();
        long theftTick = SimTime.TicksPerDay + 2 * SimTime.TicksPerHour;
        // This state deliberately puts the next theft roll below the unlit risk threshold.
        sim = Simulation.FromSave(sim.Content, save with { Clock = save.Clock with { Tick = theftTick }, Random = [1, 1, 1, 1] });
        long cash = sim.Ledger.Cash;

        Assert.Equal(1, sim.AdvanceClosedTime(sim.NextOpeningTick(), 1));

        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        var theft = Assert.Single(events.OfType<CarStolen>());
        Assert.Equal((car.Id, theftTick), (theft.CarId, theft.Tick));
        Assert.Empty(sim.Cars);
        Assert.Equal(cash - TheftSystem.Deductible, sim.Ledger.Cash);
    }

    [Fact]
    public void Advance_closed_time_yields_at_midnight_when_requested()
    {
        var sim = TestContent.NewGame();
        var save = sim.CreateSave();
        long midnight = SimTime.TicksPerDay;
        sim = Simulation.FromSave(sim.Content, save with { Clock = save.Clock with { Tick = midnight - 5 } });

        int ran = sim.AdvanceClosedTime(sim.NextOpeningTick(), tickBudget: 80, yieldAtMidnight: true);

        Assert.Equal(5, ran);
        Assert.Equal(midnight, sim.Clock.Tick);
        Assert.Equal(0, sim.Clock.Tick % SimTime.TicksPerDay);
    }
}
