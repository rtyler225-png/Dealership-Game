using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Tests;

/// <summary>The one-drag room tool, taking up floors, and the starter lot (ideas merged from the Gemini Edition).</summary>
public class RoomToolTests
{
    private static List<SimEvent> Run(Simulation sim, params ISimCommand[] commands)
    {
        foreach (var command in commands)
        {
            sim.Commands.Enqueue(command);
        }

        sim.ProcessCommands();
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        return events;
    }

    [Fact]
    public void One_drag_builds_floor_walls_and_a_door_that_furniture_turns_into_a_room()
    {
        var sim = TestContent.NewGame();
        long cash = sim.Ledger.Cash;
        var rect = new TileRect(10, 10, 5, 4);

        Assert.Empty(Run(sim, new BuildRoomCommand(0, rect, "linoleum", Direction.South)).OfType<CommandRejected>());

        var grid = sim.World.Ground;
        var balance = sim.Content.Balance.Building;
        Assert.Equal(EdgeKind.Door, grid.GetEdge(EdgeCoord.Of(new TileCoord(12, 13), Direction.South)));
        Assert.Equal(EdgeKind.Wall, grid.GetEdge(EdgeCoord.Of(new TileCoord(10, 10), Direction.North)));
        Assert.Equal("linoleum", sim.Content.FloorType(grid.GetFloor(new TileCoord(14, 13)))!.Id);
        long expected = 20 * sim.Content.FloorTypes.Get("linoleum").Cost + 18 * balance.WallCost + balance.DoorCost;
        Assert.Equal(cash - expected, sim.Ledger.Cash);

        Run(sim,
            new PlaceObjectCommand(0, "toilet", new TileCoord(10, 10), GridRotation.R0),
            new PlaceObjectCommand(0, "sink", new TileCoord(11, 10), GridRotation.R0));
        Assert.Equal("restroom", Assert.Single(sim.RoomsOn(0).Rooms).TypeId);
    }

    [Theory]
    [InlineData(Direction.North, 12, 10)]
    [InlineData(Direction.West, 10, 11)]
    [InlineData(Direction.East, 14, 11)]
    public void The_door_goes_in_the_middle_of_the_chosen_side(Direction side, int x, int y)
    {
        var sim = TestContent.NewGame();
        Run(sim, new BuildRoomCommand(0, new TileRect(10, 10, 5, 4), "carpet", side));

        Assert.Equal(EdgeKind.Door, sim.World.Ground.GetEdge(EdgeCoord.Of(new TileCoord(x, y), side)));
    }

    [Fact]
    public void A_room_that_cant_be_paid_for_or_cuts_a_stall_builds_nothing()
    {
        var sim = TestContent.NewGame();
        sim.Ledger.Post(0, 0, Economy.LedgerCategory.Construction, -sim.Ledger.Cash + 50, "test: almost broke");
        var rejected = Run(sim, new BuildRoomCommand(0, new TileRect(10, 10, 5, 4), "carpet", Direction.South)).OfType<CommandRejected>();
        Assert.Contains("Not enough cash", Assert.Single(rejected).Reason);
        Assert.Equal(EdgeKind.None, sim.World.Ground.GetEdge(EdgeCoord.Of(new TileCoord(10, 10), Direction.North)));

        var rich = TestContent.NewGame();
        Run(rich, new PlaceStallCommand(0, new TileCoord(20, 22), GridRotation.R0));
        var cut = Run(rich, new BuildRoomCommand(0, new TileRect(18, 20, 4, 4), "carpet", Direction.South)).OfType<CommandRejected>();
        Assert.Contains("cut through", Assert.Single(cut).Reason);
        Assert.Equal("gravel", rich.Content.FloorType(rich.World.Ground.GetFloor(new TileCoord(18, 20)))!.Id);
    }

    [Fact]
    public void Demolishing_an_empty_tile_takes_up_the_floor_back_to_the_original_ground()
    {
        var sim = TestContent.NewGame();
        Run(sim, new PaintFloorCommand(0, new TileRect(50, 12, 1, 1), "concrete"));
        long cash = sim.Ledger.Cash;

        Assert.Empty(Run(sim, new DemolishAtCommand(0, new TileCoord(50, 12))).OfType<CommandRejected>());

        // (50, 12) was dirt in the scenario, under the grass fill.
        Assert.Equal("dirt", sim.Content.FloorType(sim.World.Ground.GetFloor(new TileCoord(50, 12)))!.Id);
        Assert.Equal(cash + (long)Math.Round(sim.Content.FloorTypes.Get("concrete").Cost * sim.Content.Balance.Building.DemolishRefundRate), sim.Ledger.Cash);

        var again = Run(sim, new DemolishAtCommand(0, new TileCoord(50, 12))).OfType<CommandRejected>();
        Assert.Contains("Nothing to demolish", Assert.Single(again).Reason);
    }

    [Fact]
    public void Dragging_demolish_over_a_room_clears_it_all_and_refunds_half()
    {
        var sim = TestContent.NewGame();
        var rect = new TileRect(10, 10, 5, 4);
        Run(sim,
            new BuildRoomCommand(0, rect, "carpet", Direction.South),
            new PlaceObjectCommand(0, "desk", new TileCoord(11, 11), GridRotation.R0));
        long afterBuild = sim.Ledger.Cash;
        var (check, plan) = BuildRules.DemolishArea(sim, 0, rect);
        Assert.True(check.Ok);
        Assert.Equal(18, plan!.Edges.Count);
        Assert.Equal(20, plan.Floors.Count);

        Assert.Empty(Run(sim, new DemolishAreaCommand(0, rect)).OfType<CommandRejected>());

        var grid = sim.World.Ground;
        Assert.Empty(grid.Objects);
        Assert.Empty(grid.BuiltEdges());
        Assert.Empty(sim.RoomsOn(0).Rooms);
        Assert.Equal("grass", sim.Content.FloorType(grid.GetFloor(new TileCoord(12, 12)))!.Id);
        Assert.Equal(afterBuild - check.Cost, sim.Ledger.Cash);
    }

    [Fact]
    public void Clearing_an_area_keeps_stalls_with_cars_and_the_paving_under_them()
    {
        var sim = TestContent.NewGame();
        StarterLot.Build(sim);
        var stall = sim.World.Ground.Stalls.First();
        stall.CarId = 999; // pretend a car is parked there

        var (check, plan) = BuildRules.DemolishArea(sim, 0, stall.Rect);

        Assert.False(check.Ok);
        Assert.Contains("Move the cars", check.Reason);
        Assert.Null(plan);
    }

    [Fact]
    public void The_heatmap_score_is_the_stall_score_and_lights_and_the_road_raise_it()
    {
        var sim = TestContent.NewGame();
        StarterLot.Build(sim);
        foreach (var stall in sim.World.Ground.Stalls)
        {
            Assert.Equal(sim.StallVisibility(stall), sim.VisibilityAt(0, stall.Center, new TileCoord(stall.Rect.X, stall.Rect.Y)));
        }

        var nearRoad = sim.VisibilityAt(0, new WorldPos(40.5, 33.5), new TileCoord(40, 33));
        var backCorner = sim.VisibilityAt(0, new WorldPos(50.5, 9.5), new TileCoord(50, 9));
        var underLight = sim.VisibilityAt(0, new WorldPos(24.5, 27.5), new TileCoord(24, 27));
        var sameRowNoLight = sim.VisibilityAt(0, new WorldPos(45.5, 27.5), new TileCoord(45, 27));
        Assert.True(nearRoad > backCorner);
        Assert.True(underLight > sameRowNoLight);
    }

    [Fact]
    public void Moving_a_stall_is_free_and_its_parked_car_comes_along()
    {
        var sim = TestContent.NewGame();
        StarterLot.Build(sim);
        var stall = sim.World.Ground.Stalls.First();
        var lot = sim.State.Auction.Lots[0];
        Run(sim, new PlaceBidCommand(lot.Id, lot.RivalTopBid + 500));
        var car = sim.FindCar(lot.CarId)!;
        Assert.Equal(stall.Id, car.StallId);
        long cash = sim.Ledger.Cash;

        Assert.Empty(Run(sim, new MoveStallCommand(0, stall.Id, new TileCoord(32, 28), GridRotation.R180)).OfType<CommandRejected>());

        var moved = sim.World.Ground.FindStall(stall.Id)!;
        Assert.Equal(new TileRect(32, 28, 3, 6), moved.Rect);
        Assert.Equal(car.Id, moved.CarId);
        Assert.Equal(moved.Center, car.Position);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Equal(0, sim.World.Ground.StallIdAt(new TileCoord(stall.Rect.X, stall.Rect.Y)));
    }

    [Fact]
    public void Moving_onto_something_or_off_the_paving_leaves_it_where_it_was()
    {
        var sim = TestContent.NewGame();
        StarterLot.Build(sim);
        var stalls = sim.World.Ground.Stalls.ToList();
        var first = stalls[0];
        var before = first.Rect;

        var blocked = Run(sim, new MoveStallCommand(0, first.Id, new TileCoord(stalls[1].Rect.X, 28), GridRotation.R180)).OfType<CommandRejected>();
        Assert.Single(blocked);
        var offPaving = Run(sim, new MoveStallCommand(0, first.Id, new TileCoord(50, 12), GridRotation.R0)).OfType<CommandRejected>();
        Assert.Contains("pavement", Assert.Single(offPaving).Reason);
        Assert.Equal(before, sim.World.Ground.FindStall(first.Id)!.Rect);

        first.ReservedForCarId = 42;
        var busy = Run(sim, new MoveStallCommand(0, first.Id, new TileCoord(32, 28), GridRotation.R180)).OfType<CommandRejected>();
        Assert.Contains("on its way", Assert.Single(busy).Reason);
    }

    [Fact]
    public void Moving_furniture_keeps_it_and_follows_the_room_rules()
    {
        var sim = TestContent.NewGame();
        StarterLot.Build(sim);
        var desk = sim.World.Ground.Objects.Single(o => o.DefId == "desk");
        long cash = sim.Ledger.Cash;

        // Outside the trailer: a desk goes indoors.
        var outdoors = Run(sim, new MoveObjectCommand(0, desk.Id, new TileCoord(35, 22), GridRotation.R0)).OfType<CommandRejected>();
        Assert.Contains("indoors", Assert.Single(outdoors).Reason);

        // Turned and moved along inside: fine, free, same object.
        var target = new TileCoord(StarterLot.Trailer.X + 3, StarterLot.Trailer.Y + 2);
        Assert.Empty(Run(sim, new MoveObjectCommand(0, desk.Id, target, GridRotation.R0)).OfType<CommandRejected>());
        var moved = sim.World.Ground.FindObject(desk.Id)!;
        Assert.Equal(target.X, moved.Footprint.X);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Equal("sales_office", sim.RoomsOn(0).RoomAt(target)?.TypeId);
    }

    [Fact]
    public void A_new_career_starts_with_a_free_sales_office_washroom_and_parking()
    {
        var sim = TestContent.NewGame();
        long cash = sim.Ledger.Cash;

        StarterLot.Build(sim);

        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Equal(["restroom", "sales_office"], sim.RoomsOn(0).Rooms.Select(r => r.TypeId).Order());
        Assert.Equal(3, sim.World.Ground.Stalls.Count(s => s.Role == StallRole.Display));
        Assert.Single(sim.World.Ground.Stalls, s => s.Role == StallRole.OffSale);
        Assert.Contains(sim.World.Ground.Objects, o => o.DefId == "light_pole");

        // Spending works normally afterwards.
        Run(sim, new PlaceStallCommand(0, new TileCoord(29, 28), GridRotation.R180));
        Assert.Equal(cash - sim.Content.Balance.Building.StallCost, sim.Ledger.Cash);
    }
}
