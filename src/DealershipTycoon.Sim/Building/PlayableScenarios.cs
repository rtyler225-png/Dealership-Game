using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Building;

/// <summary>Playable starting businesses. Buildings are existing assets; inventory carries normal car loans.</summary>
public static class PlayableScenarios
{
    public static Simulation Create(ContentDatabase content, string scenarioId, ulong seed)
    {
        var sim = Simulation.NewGame(content, scenarioId, seed);
        Build(sim);
        return sim;
    }
    public static void Build(Simulation sim)
    {
        var layout = sim.Content.Scenarios.Get(sim.State.ScenarioId).Layout;
        if (layout == ScenarioLayout.Starter)
        {
            StarterLot.Build(sim);
            // Three spaces, so one car for each of the three kinds of buyer most likely to walk in.
            foreach (string demographic in MostWanted(sim).Take(3)) Stock(sim, FirstSaleCar(sim, demographic));
            // The lot comes stocked, so the first-week list starts at selling one.
            sim.State.MutableCompletedGoals.Add(Goals.BuyThree);
            return;
        }
        sim.MarkEstablished(); // an established dealership already uses every system

        var plan = new LotPlan(sim.World.LotBounds);
        int used, fresh, sales, porters, techs;
        if (layout == ScenarioLayout.UsedLot)
        {
            Early(plan);
            used = 8; fresh = 0; sales = porters = techs = 1;
        }
        else if (layout == ScenarioLayout.MixedDealer)
        {
            Mid(plan);
            used = 18; fresh = 8; sales = 3; porters = 2; techs = 2;
        }
        else
        {
            Late(plan);
            used = 36; fresh = 24; sales = 6; porters = 3; techs = 6;
        }

        // Every wall and door goes up before any furniture, so nothing is put where a later room hangs its door.
        sim.RunFree(plan.Commands());
        foreach (var (role, spaces) in plan.Marked(sim.World.Ground))
        {
            sim.RunFree([new SetStallRoleCommand(spaces, role)]);
        }
        LightParking(sim);
        void Hire(string role,int count)
        {
            for(int i=0;i<count;i++)
            {
                if(!sim.State.Candidates.Any(c=>c.Role==role)) StaffPayroll.PostCandidates(sim);
                var candidate=sim.State.Candidates.Where(c=>c.Role==role).OrderByDescending(c=>c.Skill).First();
                var result=new HireCommand(candidate.Id).Execute(sim);
                if(!result.Succeeded) throw new InvalidOperationException(result.Error);
            }
        }
        Hire("salesperson",sales); Hire("porter",porters); Hire("recon_tech",techs);
        var lineup=sim.CurrentFactoryLineup();
        for(int i=0;i<fresh;i++)
        {
            var result=new OrderNewCarCommand(lineup[(i * 7) % lineup.Count].Id).Execute(sim);
            if(!result.Succeeded) throw new InvalidOperationException(result.Error);
        }
        var demographics=MostWanted(sim).ToList();
        for(int i=0;i<used;i++)
        {
            // The first few cover every kind of buyer, priced to sell where that kind of car can be; the rest are
            // whatever came along.
            Stock(sim, i<demographics.Count ? FirstSaleCar(sim,demographics[i])
                : CarFactory.Create(sim.Content,sim.State.Catalog,sim.State.Random,sim.State.NewId(),sim.Clock.CurrentDate.Year));
        }
        sim.State.Reputation = layout == ScenarioLayout.UsedLot ? .5 : layout == ScenarioLayout.MixedDealer ? .7 : .85;
        // The first lists were drawn up before the lot was built.
        StaffPayroll.TopUpCandidates(sim);
        AuctionSystem.TopUp(sim);
    }

    private static void Stock(Simulation sim, Car car)
    {
        long cost = sim.Guide.AuctionWholesale(car);
        if (cost > sim.Ledger.FloorplanAvailable) throw new InvalidOperationException("Scenario stock exceeds the car-loan limit.");
        sim.AcquireCar(car, cost, Simulation.StartingStock);
    }

    private static IEnumerable<string> MostWanted(Simulation sim) =>
        sim.Content.Segments.OrderByDescending(d => d.BuyerShare).Select(d => d.Id);

    /// <summary>
    /// A used car for this kind of buyer, in fair shape, that a typical walk-in can afford. Where none is that cheap
    /// (a premium car can be out of reach of an early lot's shoppers) it's the cheapest one found.
    /// </summary>
    private static Car FirstSaleCar(Simulation sim, string demographic)
    {
        int id = sim.State.NewId();
        double affordable = sim.TypicalBuyerBudget / (1 + sim.Content.Balance.Inventory.DefaultMarkup);
        Car? cheapest = null;
        for (int attempt = 0; attempt < 60; attempt++)
        {
            var car = CarFactory.Create(sim.Content, sim.State.Catalog, sim.State.Random, id, sim.Clock.CurrentDate.Year, demographic);
            if (car.Condition >= 45 && sim.Guide.Retail(car) <= affordable) return car;
            if (cheapest is null || sim.Guide.Retail(car) < sim.Guide.Retail(cheapest)) cheapest = car;
        }

        return cheapest!;
    }

    // Every premade lot reads the same way from the road: cars for sale out front, one building with the showroom,
    // the staff rooms and the shop side by side, repair spaces beside the shop and off-sale parking behind it.
    // Positions are meters from the lot's north-west corner.

    private static void Early(LotPlan p)
    {
        p.Paint(0, 0, p.Width, p.Height, "asphalt");
        p.Showroom(4, 12, 18, 14, [6, 14], [18]);
        p.Office(22, 12, 12, 5, Direction.West);
        p.Break(22, 17, 12, 9, Direction.West);
        p.Restroom(22, 23, Direction.West); // in the break room's front corner
        p.Parts(34, 12, 6, 14, Direction.East, 3);
        p.Door(34, 19, Direction.West); // parts room to break room
        p.Bay(40, 12, 10, 14, Direction.South, equipped: false, specialty: 0);
        p.Paint(4, 26, 46, 2, "concrete");

        p.Row(8, 32, 12, GridRotation.R180);
        p.Column(54, 12, 3, StallRole.ServiceQueue);
        p.Row(34, 0, 5, GridRotation.R0, StallRole.OffSale);
        p.Object("lot_sign", 1, p.Height - 2);
    }

    private static void Mid(LotPlan p)
    {
        p.Paint(0, 0, p.Width, p.Height, "asphalt");
        p.Showroom(2, 12, 32, 18, [4, 12, 20, 28], [18]);
        p.Corridor(34, 12, 3, 18, showroomDoorRow: 20);
        p.Office(37, 12, 13, 5, Direction.West);
        p.Office(37, 17, 13, 5, Direction.West);
        p.Break(37, 22, 13, 8, Direction.West);
        p.Restroom(37, 27, Direction.West);
        p.Parts(50, 12, 8, 18, Direction.East, 6);
        p.Door(50, 27, Direction.West); // parts room to break room
        p.Bay(58, 12, 10, 18, Direction.South, equipped: true, specialty: 1);
        p.Bay(68, 12, 10, 18, Direction.South, equipped: true, specialty: 2);
        p.Paint(2, 30, 76, 2, "concrete");

        p.Row(14, 36, 16, GridRotation.R180);
        p.Row(14, 48, 16, GridRotation.R180);
        p.Column(82, 12, 6, StallRole.ServiceQueue);
        p.Row(52, 0, 8, GridRotation.R0, StallRole.OffSale);
        p.Object("lot_sign", 1, p.Height - 2);
    }

    private static void Late(LotPlan p)
    {
        p.Paint(0, 0, p.Width, p.Height, "asphalt");
        p.Showroom(2, 12, 48, 28, [4, 12, 20, 28, 36, 44], [18, 28]);
        p.Corridor(50, 12, 3, 28, showroomDoorRow: 25);
        p.Office(53, 12, 13, 6, Direction.West);
        p.Office(53, 18, 13, 6, Direction.West);
        p.Office(53, 24, 13, 6, Direction.West);
        p.Break(53, 30, 13, 10, Direction.West);
        p.Restroom(53, 37, Direction.West);
        // A second break room and restroom beside the shop, so mechanics aren't crossing the building for lunch.
        p.Break(66, 12, 8, 10, Direction.East);
        p.Restroom(71, 19, Direction.East);
        p.Parts(66, 22, 8, 18, Direction.East, 9);
        p.Door(66, 37, Direction.West); // parts room to the other break room
        for (int bay = 0; bay < 3; bay++)
        {
            p.Bay(74 + 10 * bay, 12, 10, 14, Direction.North, equipped: true, specialty: bay);
            p.Bay(74 + 10 * bay, 26, 10, 14, Direction.South, equipped: true, specialty: bay);
        }

        p.Paint(2, 40, 102, 2, "concrete");

        // Two double rows, nose to nose, each with its own aisle.
        p.Row(12, 46, 29, GridRotation.R180);
        p.Row(12, 52, 29, GridRotation.R0);
        p.Row(12, 64, 29, GridRotation.R180);
        p.Row(12, 70, 29, GridRotation.R0);
        p.Column(110, 12, 9, StallRole.ServiceQueue);
        p.Row(57, 0, 18, GridRotation.R0, StallRole.OffSale);
        p.Object("lot_sign", 0, p.Height - 2);
    }

    /// <summary>
    /// Lights every outdoor parking space the plan left dark: for each, a pole goes in the first legal gap beside its row,
    /// as far along as it can stand and still reach it, so one pole covers as many spaces as possible.
    /// </summary>
    private static void LightParking(Simulation sim)
    {
        var poles = sim.World.Floors[0].Objects.Where(o => o.DefId == "light_pole")
            .Select(o => new WorldPos(o.Footprint.X + 0.5, o.Footprint.Y + 0.5)).ToList();
        var dark = sim.World.Floors[0].Stalls
            .Where(s => !sim.RoomsOn(0).IsIndoor(new(s.Rect.X, s.Rect.Y)))
            .Where(s => !poles.Any(pole => pole.DistanceTo(s.Center) <= Simulation.LightPoleRadius))
            .OrderBy(s => s.Rect.Y).ThenBy(s => s.Rect.X).ToList();
        int reach = (int)Simulation.LightPoleRadius;
        while (dark.Count > 0)
        {
            var stall = dark[0];
            for (int x = (int)stall.Center.X + reach; x >= (int)stall.Center.X - reach; x--)
            {
                var tile = new TileCoord(x, (int)stall.Center.Y);
                var spot = new WorldPos(tile.X + 0.5, tile.Y + 0.5);
                if (spot.DistanceTo(stall.Center) > Simulation.LightPoleRadius
                    || !BuildRules.PlaceObject(sim, 0, "light_pole", tile, GridRotation.R0, free: true).Ok) continue;
                sim.RunFree([new PlaceObjectCommand(0, "light_pole", tile, GridRotation.R0)]);
                dark.RemoveAll(s => spot.DistanceTo(s.Center) <= Simulation.LightPoleRadius);
                break;
            }

            dark.Remove(stall); // lit now, or there's nowhere to put a pole for it
        }
    }
}
