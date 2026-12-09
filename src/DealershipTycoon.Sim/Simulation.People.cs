using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim;

// People and moving cars. The departure summary is saved, but live customers and vehicles are not.
public sealed partial class Simulation
{
    private readonly Dictionary<int, Person> _people = [];
    private readonly List<Vehicle> _vehicles = [];
    private readonly Dictionary<int, NavGrid> _navGrids = [];

    public IReadOnlyDictionary<int, Person> People => _people;

    public IReadOnlyList<Vehicle> Vehicles => _vehicles;

    public const int ShopperHistoryDays = 7;

    /// <summary>Counts today or the last seven calendar days, including the current day.</summary>
    public IReadOnlyDictionary<string, int> ShopperDepartureReasons(bool includePreviousDays)
    {
        int firstDay = includePreviousDays ? Today - ShopperHistoryDays + 1 : Today;
        return State.ShopperDepartures.Where(entry => entry.Day >= firstDay && entry.Day <= Today)
            .GroupBy(entry => entry.Reason, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(entry => entry.Count), StringComparer.Ordinal);
    }

    private void RecordShopperDeparture(CustomerLeft departure)
    {
        var history = State.MutableShopperDepartures;
        history.RemoveAll(entry => entry.Day <= Today - ShopperHistoryDays);
        int index = history.FindIndex(entry => entry.Day == Today && entry.Reason == departure.Reason);
        if (index < 0) history.Add(new ShopperDeparture(Today, departure.Reason, 1));
        else history[index] = history[index] with { Count = history[index].Count + 1 };
    }

    /// <summary>Walk-ins per hour expected right now, from stock, sign, prices, lights and reputation.</summary>
    public double ExpectedArrivalsPerHour => Systems.CustomerSystem.ArrivalsPerHour(this);

    /// <summary>Median budget used to generate shoppers in this market.</summary>
    public double TypicalBuyerBudget => Content.Balance.Customers.MedianBudget * (Scenario?.BuyerBudgetMultiplier ?? 1);

    /// <summary>The middle budget of shoppers after this kind of car; null is a shopper open to anything.</summary>
    public double TypicalBudgetFor(string? demographic) => TypicalBuyerBudget
        * (demographic is not null && Content.Segments.TryGet(demographic, out var buyers) ? buyers.BudgetFactor : 1.0);

    public int CustomersOnLot => _people.Values.Count(p => p.Kind == PersonKind.Customer);

    public Person? FindPerson(int id) => _people.GetValueOrDefault(id);

    /// <summary>Walking and driving map for a floor, rebuilt only when the floor has changed.</summary>
    public NavGrid NavOn(int level)
    {
        var grid = World.Floors[level];
        if (!_navGrids.TryGetValue(level, out var nav) || nav.Revision != grid.Revision)
        {
            nav = NavGrid.Build(grid, Content);
            _navGrids[level] = nav;
        }

        return nav;
    }

    internal Person AddPerson(PersonKind kind, WorldPos position)
    {
        var person = new Person(State.NewId(), kind, position);
        _people.Add(person.Id, person);
        return person;
    }

    internal void RemovePerson(Person person) => _people.Remove(person.Id);

    /// <summary>Sends someone walking to a tile. False if there's no way there.</summary>
    internal bool WalkTo(Person person, TileCoord goal)
    {
        var path = NavOn(0).FindPath(TileCoord.FromWorld(person.Position), goal, NavMode.Walk);
        if (path is null)
        {
            return false;
        }

        person.SetPath(path);
        return true;
    }

    /// <summary>Where someone stands to look at or wait by a car: the open tile next to its stall nearest to them.</summary>
    internal TileCoord? ViewingSpot(Car car, WorldPos from)
    {
        if (World.FindStall(car.StallId) is not { } stall)
        {
            return null;
        }

        var r = stall.Rect;
        var around = new List<TileCoord>();
        for (int x = r.X - 1; x <= r.Right; x++)
        {
            around.Add(new TileCoord(x, r.Y - 1));
            around.Add(new TileCoord(x, r.Bottom));
        }

        for (int y = r.Y; y < r.Bottom; y++)
        {
            around.Add(new TileCoord(r.X - 1, y));
            around.Add(new TileCoord(r.Right, y));
        }

        return NavOn(stall.Level).NearestOpen(around, from, NavMode.Walk);
    }

    /// <summary>Completes a sale: money in, floorplan paid off, the buyer drives the car away.</summary>
    internal void CompleteSale(Person buyer, Car car, long price, int salespersonStaffId)
    {
        ReleaseCarFromWork(car);
        string description = Describe(car);
        long profit = price - car.TotalInvested;
        var departFrom = car.Position;
        Systems.Comebacks.RecordSale(this, car, description, price);
        int buyerPersonId = Systems.PeopleDirectory.RecordCustomerSale(this, buyer, car, price, isStoreLoan: false);
        DealershipTycoon.Sim.City.CitySystem.RecordDealershipSale(this, buyer.Customer?.CityCitizenId ?? 0, buyerPersonId, car.ModelId, car.Year, car.ActualMileage, car.Condition, price, isStoreLoan: false, loanApr: null);
        string buyerName = State.PeopleRegistry[buyerPersonId].Name;
        RemoveCar(car, price, LedgerCategory.CarSales, $"Sold {description}");
        Ledger.MutableDisposals[^1] = Ledger.MutableDisposals[^1] with { BuyerPersonId = buyerPersonId, BuyerName = buyerName };
        Publish(new CarSold(Clock.Tick, car.Id, description, price, profit, salespersonStaffId));
        State.Reputation = Math.Clamp(State.Reputation + 0.01, 0, 1);

        if (buyer.Customer is { } mind)
        {
            mind.Bought = true;
        }

        // The buyer gets in and drives off.
        car.Position = departFrom;
        DriveAway(car);
        RemovePerson(buyer);
        Publish(new CustomerLeft(Clock.Tick, buyer.Id, true, "Bought a car"));
    }

    /// <summary>A car leaves the map by road. If it can't find a way, it simply goes.</summary>
    internal void DriveAway(Car car)
    {
        var start = TileCoord.FromWorld(car.Position);
        var nav = NavOn(0);
        var exit = World.VehicleExit;
        var roadTile = new TileCoord(Math.Clamp(start.X, 0, World.Width - 1), exit.Y);
        var path = nav.FindPath(start, roadTile, NavMode.Drive);
        if (path is null)
        {
            return;
        }

        // Then along the road to the explicit vehicle exit node.
        int step = exit.X >= roadTile.X ? 1 : -1;
        for (int x = roadTile.X + step; step > 0 ? x <= exit.X : x >= exit.X; x += step)
        {
            path.Add(new TileCoord(x, exit.Y));
        }

        _vehicles.Add(new Vehicle(car.Id, new VehicleVisual(car.ModelId, car.PaintId), VehicleTripKind.ExitRoad, path)
        {
            Position = car.Position,
            Heading = car.Heading,
        });
    }

    internal void AddVehicle(Vehicle vehicle) => _vehicles.Add(vehicle);

    internal void TickVehicles()
    {
        double speed = Content.Balance.Customers.DriveMetersPerTick;
        for (int i = _vehicles.Count - 1; i >= 0; i--)
        {
            var vehicle = _vehicles[i];
            if (vehicle.Advance(speed))
            {
                _vehicles.RemoveAt(i);
                vehicle.Done = true;
                if (vehicle.TripKind == VehicleTripKind.PorterMove)
                {
                    CompletePorterDrive(vehicle);
                }
            }
            else if (FindCar(vehicle.CarId) is { } car)
            {
                car.Position = vehicle.Position;
                car.Heading = vehicle.Heading;
            }
        }
    }

    private void CompletePorterDrive(Vehicle vehicle)
    {
        if (FindCar(vehicle.CarId) is { } car && World.FindStall(vehicle.TargetStallId) is { } stall)
        {
            ParkCar(car, stall);
            if (FindPerson(vehicle.DriverId) is { } driver)
            {
                driver.Position = ViewingSpot(car, car.Position)?.Center ?? car.Position;
                if (driver.Staff is { } mind)
                {
                    if (FindStaff(mind.StaffId) is { } staff)
                    {
                        staff.CarsMoved++;
                        double care = staff.Modifier(Content, DealershipTycoon.Sim.Content.TraitModifiers.CarefulHandling);
                        if (care < 0 && State.Random.Chance(-care * 0.25) && car.Condition > 15)
                        {
                            car.Condition--;
                        }
                        else if (care > 0 && State.Random.Chance(care * 0.15) && car.Condition < 98)
                        {
                            car.Condition++;
                        }

                        if (staff.GainExperience(0.25))
                        {
                            Publish(new StaffSkillImproved(Clock.Tick, staff.Id, staff.Name, staff.SkillScore));
                        }
                    }

                    Systems.StaffSystem.BackToPost(this, driver, mind);
                }
            }

            return;
        }

        if (FindPerson(vehicle.DriverId) is { Staff: { } fallbackMind } person)
        {
            Systems.StaffSystem.BackToPost(this, person, fallbackMind);
        }
    }

    internal void ChangeReputation(double delta) => State.Reputation = Math.Clamp(State.Reputation + delta, 0, 1);
}
