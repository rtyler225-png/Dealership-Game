using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

/// <summary>A shopper who gives up can be seen doing it, and says why.</summary>
public class ShopperDepartureTests
{
    [Fact]
    public void Shopper_at_an_empty_lot_pauses_then_leaves_saying_there_were_no_cars()
    {
        var sim = TestContent.NewGame(3);
        StarterLot.Build(sim);
        while (!sim.IsStoreOpen) sim.Tick();
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        var shopper = CustomerSystem.Spawn(sim)!;
        long arrived = sim.Clock.Tick;
        events.Clear();

        for (int tick = 0; tick < 2000 && !events.OfType<CustomerLeft>().Any(e => e.PersonId == shopper.Id); tick++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }

        var left = events.OfType<CustomerLeft>().First(e => e.PersonId == shopper.Id);
        Assert.Equal("No cars for sale", left.Reason);
        Assert.False(left.Bought);
        Assert.True(left.Tick - arrived >= 30, "they stood there for a moment before going");
    }

    [Fact]
    public void Shopper_looks_over_a_car_they_are_shown_before_deciding()
    {
        var sim = TestContent.NewGame(3);
        StarterLot.Build(sim);
        for (int i = 0; i < 3; i++) InventoryTests.BuyCar(sim);
        var candidate = sim.State.Candidates.First(c => c.Role == "salesperson");
        InventoryTests.Run(sim, new HireCommand(candidate.Id));

        var arrivedAtCar = new Dictionary<int, long>();
        var looks = new List<long>();
        var events = new List<SimEvent>();
        for (int tick = 0; tick < 24 * 600 * 12; tick++)
        {
            sim.Tick();
            sim.DrainEvents(events);
            events.Clear();
            foreach (var seller in sim.People.Values.Where(p => p.Staff is not null))
            {
                var mind = seller.Staff!;
                var shopper = sim.FindPerson(mind.CustomerId);
                bool showing = mind.Task == StaffTask.ShowingCar && shopper is not null && !seller.IsMoving && !shopper.IsMoving;
                if (showing) arrivedAtCar.TryAdd(seller.Id, sim.Clock.Tick);
                else if (arrivedAtCar.Remove(seller.Id, out long since) && sim.IsStoreOpen && mind.Task != StaffTask.ShowingCar)
                    looks.Add(sim.Clock.Tick - since);
            }
        }

        Assert.NotEmpty(looks);
        Assert.All(looks, ticks => Assert.True(ticks >= 20, $"decided after {ticks} ticks"));
    }
}
