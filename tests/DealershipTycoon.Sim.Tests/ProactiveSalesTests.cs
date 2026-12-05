using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class ProactiveSalesTests
{
    [Fact]
    public void Salesperson_approaches_a_browsing_customer_and_shows_the_matching_car()
    {
        var sim = OpenStockedLot();
        var cars = sim.Cars.Values.Where(c => c.Status == CarStatus.OnStall).ToList();
        var wanted = cars.First(c => c.Condition >= 30 && cars.Any(other => Kind(sim, other) != Kind(sim, c)));
        var wrong = cars.First(c => Kind(sim, c) != Kind(sim, wanted));
        foreach (var car in cars) car.StickerPrice = car.Id == wanted.Id ? 1000 : 100_000;

        var visitor = Visitor(sim, wrong, Kind(sim, wanted));
        var seller = StaffTests.Hire(sim, "salesperson");
        bool approached = false, showed = false;
        for (int t = 0; t < SimTime.TicksPerHour * 3; t++)
        {
            sim.Tick();
            var staff = sim.FindPerson(seller.PersonId)?.Staff;
            if (staff?.CustomerId != visitor.Id) continue;
            approached |= staff.Task == StaffTask.GoingToCustomer;
            showed |= staff.Task == StaffTask.ShowingCar && staff.CarId == wanted.Id;
            if (staff.Task == StaffTask.TestDrive && staff.CarId == wanted.Id) break;
        }

        Assert.True(approached);
        Assert.True(showed);
        Assert.True(visitor.Customer!.GreetedBySalesperson);
        Assert.Equal(wanted.Id, visitor.Customer.TargetCarId);
        Assert.Equal(CarStatus.OnTestDrive, wanted.Status);
    }

    [Fact]
    public void An_unmatched_customer_is_greeted_once_and_can_continue_browsing()
    {
        var sim = OpenStockedLot();
        var car = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall);
        string unstocked = Demographics.All.First(id => sim.Cars.Values.All(c => Kind(sim, c) != id));
        var visitor = Visitor(sim, car, unstocked);
        var seller = StaffTests.Hire(sim, "salesperson");
        for (int t = 0; t < SimTime.TicksPerHour * 2; t++) sim.Tick();

        Assert.True(visitor.Customer!.GreetedBySalesperson);
        Assert.Equal(0, visitor.Customer.GuidedCarsShown);
        Assert.Equal(0, visitor.Customer.SalespersonId);
        Assert.NotEqual(CustomerState.WithSalesperson, visitor.Customer.State);
        Assert.NotEqual(visitor.Id, sim.FindPerson(seller.PersonId)?.Staff?.CustomerId);
    }

    [Fact]
    public void Even_tired_porters_walk_faster_than_customers()
    {
        var sim = TestContent.NewGame();
        var porter = StaffTests.Hire(sim, "porter");
        porter.Energy = 0;
        Assert.True(StaffSystem.WalkSpeed(sim.Content, porter) > sim.Content.Balance.Customers.WalkMetersPerTick);
    }

    private static Simulation OpenStockedLot()
    {
        var sim = CustomerTests.StockedLot(cars: 8, markup: -.1);
        while (!sim.IsStoreOpen) sim.Tick();
        return sim;
    }

    private static string Kind(Simulation sim, Car car) => sim.Guide.SegmentIdFor(car);

    private static Person Visitor(Simulation sim, Car current, string demographic)
    {
        var entrance = new TileCoord(10, sim.World.LotBounds.Bottom);
        var person = sim.AddPerson(PersonKind.Customer, entrance.Center);
        person.Customer = new CustomerMind
        {
            Budget = 20_000, WantedDemographic = demographic, PatienceMinutes = 120, Haggle = HaggleStyle.Normal,
            CarsToBrowse = 3, Entrance = entrance, State = CustomerState.Browsing, TargetCarId = current.Id,
        };
        person.Customer.MutableSeenCars.Add(current.Id);
        Assert.True(sim.WalkTo(person, sim.ViewingSpot(current, person.Position)!.Value));
        return person;
    }
}
