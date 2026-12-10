using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class CustomerTests
{
    [Fact]
    public void Shopper_departures_survive_reload_and_age_out_of_the_seven_day_total()
    {
        var sim = TestContent.NewGame();
        const string missing = "No family car for sale";
        const string browsing = "Done browsing";
        void Depart(int personId, string reason, bool bought = false) =>
            sim.Publish(new CustomerLeft(sim.Clock.Tick, personId, bought, reason));

        Depart(1, missing);
        Depart(2, missing);
        Depart(3, "Bought a car", bought: true);
        for (int i = 0; i < SimTime.TicksPerDay; i++) sim.Clock.Advance();
        Depart(4, browsing);

        sim = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        var today = sim.ShopperDepartureReasons(includePreviousDays: false);
        Assert.Equal(1, Assert.Single(today).Value);
        Assert.Equal(1, today[browsing]);
        var week = sim.ShopperDepartureReasons(includePreviousDays: true);
        Assert.Equal(2, week.Count);
        Assert.Equal(2, week[missing]);
        Assert.Equal(1, week[browsing]);

        for (int i = 0; i < (Simulation.ShopperHistoryDays - 1) * SimTime.TicksPerDay; i++) sim.Clock.Advance();
        Assert.Empty(sim.ShopperDepartureReasons(includePreviousDays: false));
        Assert.Equal(browsing, Assert.Single(sim.ShopperDepartureReasons(includePreviousDays: true)).Key);
        Depart(5, missing);
        Assert.DoesNotContain(sim.State.ShopperDepartures, departure => departure.Day == 0);
        Assert.Equal(1, sim.ShopperDepartureReasons(includePreviousDays: true)[missing]);
    }

    /// <summary>A paved lot with stalls along the road, stocked from the auction and priced at <paramref name="markup"/>.</summary>
    internal static Simulation StockedLot(int cars = 8, double markup = 0.0, ulong seed = 7)
    {
        var sim = TestContent.NewGame(seed);
        sim.State.Rules.Sandbox = true;
        sim.State.Rules.MinSaleCondition = 0; // every car bought here is meant to be on sale
        InventoryTests.Run(sim, new PaintFloorCommand(0, new TileRect(8, 20, 40, 15), "asphalt"));
        for (int i = 0; i < 12; i++)
        {
            InventoryTests.Run(sim, new PlaceStallCommand(0, new TileCoord(9 + i * 3, 28), GridRotation.R180));
        }

        foreach (var lot in sim.State.Auction.Lots.Take(cars).ToList())
        {
            InventoryTests.Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid + 100));
        }

        InventoryTests.Run(sim, new PriceAllAtGuideCommand(markup));
        return sim;
    }

    private static List<SimEvent> RunDays(Simulation sim, int days)
    {
        var events = new List<SimEvent>();
        for (int i = 0; i < SimTime.TicksPerDay * days; i++)
        {
            sim.Tick();
            if (sim.PendingEventCount > 100)
            {
                sim.DrainEvents(events);
            }
        }

        sim.DrainEvents(events);
        return events;
    }

    [Fact]
    public void Customers_arrive_during_open_hours_browse_and_buy_fairly_priced_cars()
    {
        var sim = StockedLot(cars: 8, markup: -0.05);
        long cashBefore = sim.Ledger.Cash;

        var events = RunDays(sim, 3);

        int arrivals = events.OfType<CustomerArrived>().Count();
        var sales = events.OfType<CarSold>().ToList();
        Assert.InRange(arrivals, 10, 200);
        Assert.NotEmpty(sales);
        Assert.All(sales, s => Assert.True(s.Price > 0));
        Assert.True(sim.Ledger.Cash > cashBefore);

        // Sold cars left the books and freed their stalls.
        foreach (var sale in sales)
        {
            Assert.Null(sim.FindCar(sale.CarId));
            Assert.DoesNotContain(sim.World.Ground.Stalls, s => s.CarId == sale.CarId);
        }
    }

    [Fact]
    public void Overpriced_cars_sell_slower_than_cheap_ones()
    {
        int cheapSales = RunDays(StockedLot(cars: 10, markup: -0.08, seed: 11), 3).OfType<CarSold>().Count();
        int pricySales = RunDays(StockedLot(cars: 10, markup: 0.35, seed: 11), 3).OfType<CarSold>().Count();

        Assert.True(cheapSales > pricySales, $"cheap {cheapSales} vs pricey {pricySales}");
    }

    [Fact]
    public void Nobody_comes_while_closed_and_everyone_has_left_by_night()
    {
        var sim = StockedLot();

        // Still before opening on day one.
        for (int i = 0; i < SimTime.TicksPerMinute * 50; i++)
        {
            sim.Tick();
        }

        Assert.Equal(0, sim.CustomersOnLot);

        RunDays(sim, 1); // now 08:50 the next day, so last night's crowd is gone
        Assert.Equal(0, sim.CustomersOnLot);
    }

    [Fact]
    public void Customers_think_out_loud()
    {
        var sim = StockedLot(markup: 0.6);
        var thoughts = new HashSet<string>();
        for (int i = 0; i < SimTime.TicksPerDay; i++)
        {
            sim.Tick();
            foreach (var person in sim.People.Values)
            {
                if (person.Thought is { } thought)
                {
                    thoughts.Add(thought);
                }
            }
        }

        Assert.Contains(thoughts, t => t.StartsWith("Not worth") || t == "Too pricey for me");
    }

    [Fact]
    public void Paths_go_around_walls_and_through_doors()
    {
        var sim = TestContent.NewGame();
        BuildingTests.BuildRoom(sim, 10, 10);
        var nav = sim.NavOn(0);
        var inside = new TileCoord(12, 12);
        var outside = new TileCoord(12, 20);

        Assert.Null(nav.FindPath(outside, inside, NavMode.Walk));

        InventoryTests.Run(sim, new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(12, 14), Direction.South)], EdgeKind.Door));
        var path = sim.NavOn(0).FindPath(outside, inside, NavMode.Walk);
        Assert.NotNull(path);
        Assert.Contains(new TileCoord(12, 14), path!);
        Assert.Contains(new TileCoord(12, 15), path!);
    }

    [Fact]
    public void Cars_only_drive_on_pavement()
    {
        var sim = TestContent.NewGame();
        var nav = sim.NavOn(0);

        // Gravel (10..39, 20..34) reaches the sidewalk at row 35; grass does not drive.
        Assert.NotNull(nav.FindPath(new TileCoord(15, 25), new TileCoord(15, 37), NavMode.Drive));
        Assert.Null(nav.FindPath(new TileCoord(5, 12), new TileCoord(15, 37), NavMode.Drive));
    }

    [Fact]
    public void Busy_lots_stop_new_arrivals_an_hour_before_closing_and_engaged_showings_finish()
    {
        var sim = Building.PlayableScenarios.Create(TestContent.Database, "regional_late", 17);
        int totalArrivals = 0;
        int crowdedLateArrivals = 0;
        var events = new List<Events.SimEvent>();
        for (int tick = 0; tick < SimTime.TicksPerDay; tick++)
        {
            int customersBeforeTick = sim.CustomersOnLot;
            int minsLeft = sim.State.StoreHours.CloseMinute - sim.Clock.MinuteOfDay;
            sim.Tick();
            events.Clear();
            sim.DrainEvents(events);
            int arrived = events.OfType<Events.CustomerArrived>().Count();
            totalArrivals += arrived;
            if (arrived > 0 && customersBeforeTick >= 12 && minsLeft < 60)
            {
                crowdedLateArrivals += arrived;
            }
        }

        Assert.True(totalArrivals >= 20);
        Assert.Equal(0, crowdedLateArrivals);
    }

    [Fact]
    public void Single_overpriced_outlier_car_does_not_halve_traffic_for_fairly_priced_lot()
    {
        var sim = Building.PlayableScenarios.Create(TestContent.Database, "route9_early", 7);
        var cars = sim.Cars.Values.Where(c => !c.IsServiceVehicle && sim.IsForSale(c)).ToList();
        Assert.True(cars.Count >= 4);
        foreach (var c in cars)
        {
            c.StickerPrice = sim.Guide.Retail(c);
        }
        double baseline = sim.ExpectedArrivalsPerHour;

        cars[0].StickerPrice = sim.Guide.Retail(cars[0]) * 5;
        double oneOutlier = sim.ExpectedArrivalsPerHour;
        Assert.True(oneOutlier > baseline * 0.65, $"Expected single 5x outlier to avoid the 0.5x floor ({oneOutlier:0.00} vs {baseline:0.00}).");

        foreach (var c in cars)
        {
            c.StickerPrice = (long)(sim.Guide.Retail(c) * 1.5);
        }
        double allHigh = sim.ExpectedArrivalsPerHour;
        Assert.True(allHigh < baseline * 0.55, $"Expected lot-wide 1.5x markup to trigger strong price penalty ({allHigh:0.00} vs {baseline:0.00}).");
    }
}
