using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Building;

/// <summary>
/// The answer to "can I build this here, and what does it cost?". Used by the build commands and by
/// Build mode's preview, so the preview never promises something the command will refuse.
/// <see cref="Cost"/> is money out; a negative cost is a refund.
/// </summary>
public readonly record struct BuildCheck(bool Ok, long Cost, string? Reason, int Count = 0)
{
    public static BuildCheck Fail(string reason) => new(false, 0, reason);
}

/// <summary>What <see cref="BuildRules.BuildRoom"/> found needs building: only the parts not already there.</summary>
public sealed record RoomPlan(
    TileRect Rect,
    FloorTypeHandle Floor,
    string FloorName,
    IReadOnlyList<TileCoord> FloorTiles,
    IReadOnlyList<EdgeCoord> NewWalls,
    EdgeCoord Door,
    bool NewDoor)
{
    /// <summary>The name of the room being made bigger, or null for a new room.</summary>
    public string? Extends { get; init; }

    /// <summary>Walls, doors and windows that come down because both sides end up in the same room.</summary>
    public IReadOnlyList<EdgeCoord> RemovedEdges { get; init; } = [];
}

/// <summary>What <see cref="BuildRules.DemolishArea"/> would remove.</summary>
public sealed record DemolishPlan(
    IReadOnlyList<int> ObjectIds,
    IReadOnlyList<int> StallIds,
    IReadOnlyList<EdgeCoord> Edges,
    IReadOnlyList<(TileCoord Tile, FloorTypeHandle Ground)> Floors,
    int StallsKeptForCars);

/// <summary>A side of the lot that can grow. The road is on the south side.</summary>
public enum LandSide
{
    West,
    North,
    East,
}

public static class BuildRules
{
    public const int StallWidth = 3;
    public const int StallLength = 6;

    /// <summary>The most spaces one drag lays out.</summary>
    public const int MaxStallRow = 40;

    public static TileRect ObjectFootprint(ObjectDef def, TileCoord origin, GridRotation rotation)
    {
        var (w, h) = rotation.RotateSize(def.Width, def.Height);
        return new TileRect(origin.X, origin.Y, w, h);
    }

    public static TileRect StallFootprint(TileCoord origin, GridRotation rotation)
    {
        var (w, h) = rotation.RotateSize(StallWidth, StallLength);
        return new TileRect(origin.X, origin.Y, w, h);
    }

    /// <summary>Paints every paintable tile in the rectangle; other tiles are skipped.</summary>
    public static BuildCheck PaintFloor(Simulation sim, int level, TileRect rect, string floorTypeId)
    {
        if (!sim.Content.FloorTypes.TryGet(floorTypeId, out var floorDef))
        {
            return BuildCheck.Fail($"Unknown floor '{floorTypeId}'.");
        }

        if (floorDef.Layer == FloorLayer.Terrain || !floorDef.Buildable)
        {
            return BuildCheck.Fail($"{floorDef.Name} can't be painted.");
        }

        var grid = sim.World.Floors[level];
        var handle = sim.Content.FloorHandle(floorTypeId);
        int count = 0;
        string? firstProblem = null;
        foreach (var tile in rect.Tiles())
        {
            string? problem = CheckPaintTile(sim, grid, tile, handle);
            if (problem is null)
            {
                count++;
            }
            else if (problem.Length > 0)
            {
                firstProblem ??= problem;
            }
        }

        if (count == 0)
        {
            return BuildCheck.Fail(firstProblem ?? $"Already {floorDef.Name}.");
        }

        return Affordable(sim, new BuildCheck(true, (long)count * floorDef.Cost, null, count));
    }

    /// <summary>Null if the tile can be painted, "" if it already has this floor, or the reason it can't.</summary>
    internal static string? CheckPaintTile(Simulation sim, FloorGrid grid, TileCoord tile, FloorTypeHandle handle)
    {
        if (!grid.InBounds(tile) || !sim.World.LotBounds.Contains(tile))
        {
            return "You can only build on your lot.";
        }

        var current = grid.GetFloor(tile);
        if (current == handle)
        {
            return string.Empty;
        }

        var currentDef = sim.Content.FloorType(current);
        if (currentDef is { Buildable: false })
        {
            return $"You can't build on {currentDef.Name.ToLowerInvariant()}.";
        }

        return null;
    }

    /// <summary>Builds walls (on empty edges) or doors/windows (into existing walls). Edges that don't fit are skipped.</summary>
    public static BuildCheck BuildEdges(Simulation sim, int level, IReadOnlyList<EdgeCoord> edges, EdgeKind kind)
    {
        if (kind == EdgeKind.None)
        {
            return BuildCheck.Fail("Nothing to build.");
        }

        var grid = sim.World.Floors[level];
        long unitCost = EdgeCost(sim.Content.Balance.Building, kind);
        int count = 0;
        string? firstProblem = null;
        foreach (var edge in edges.Distinct())
        {
            string? problem = CheckEdge(sim, grid, edge, kind);
            if (problem is null)
            {
                count++;
            }
            else if (problem.Length > 0)
            {
                firstProblem ??= problem;
            }
        }

        if (count == 0)
        {
            return BuildCheck.Fail(firstProblem ?? "Already built.");
        }

        return Affordable(sim, new BuildCheck(true, count * unitCost, null, count));
    }

    internal static string? CheckEdge(Simulation sim, FloorGrid grid, EdgeCoord edge, EdgeKind kind)
    {
        if (!grid.InBounds(edge))
        {
            return "That's off the map.";
        }

        var (a, b) = edge.AdjacentTiles;
        var lot = sim.World.LotBounds;
        if (!lot.Contains(a) && !lot.Contains(b))
        {
            return "You can only build on your lot.";
        }

        var current = grid.GetEdge(edge);
        if (current == kind)
        {
            return string.Empty;
        }

        if (kind == EdgeKind.Wall && current != EdgeKind.None)
        {
            return string.Empty; // a door or window is already a kind of wall; leave it
        }

        if (kind is EdgeKind.Door or EdgeKind.Window && current != EdgeKind.Wall)
        {
            return kind == EdgeKind.Door ? "Doors go into walls." : "Windows go into walls.";
        }

        if (grid.InBounds(a) && grid.InBounds(b))
        {
            int objA = grid.ObjectIdAt(a), objB = grid.ObjectIdAt(b);
            int stallA = grid.StallIdAt(a), stallB = grid.StallIdAt(b);
            if ((objA != 0 && objA == objB) || (stallA != 0 && stallA == stallB))
            {
                return "A wall can't cut through an object or parking space.";
            }
        }

        return null;
    }

    /// <summary>
    /// A whole room in one go: the floor inside the rectangle, walls all around it and a door on one side.
    /// All or nothing: if any part can't be built, nothing is. Existing walls and floor are reused for free.
    /// </summary>
    public static (BuildCheck Check, RoomPlan? Plan) BuildRoom(Simulation sim, int level, TileRect rect, string floorTypeId, Direction doorSide)
    {
        if (!sim.Content.FloorTypes.TryGet(floorTypeId, out var floorDef) || floorDef.Layer == FloorLayer.Terrain || !floorDef.Buildable)
        {
            return (BuildCheck.Fail($"'{floorTypeId}' isn't a floor you can build."), null);
        }

        var grid = sim.World.Floors[level];

        // A box that overlaps a room and reaches outside it makes that room bigger.
        var rooms = sim.RoomsOn(level);
        var touched = rect.Tiles().Select(rooms.RoomAt).OfType<Room>().Distinct().ToList();
        if (touched.Count > 0 && rect.Tiles().Any(tile => !rooms.IsIndoor(tile)))
        {
            return ExtendRoom(sim, level, rect, touched, doorSide);
        }

        // A new room needs space to stand in. Widening one by a single row, above, doesn't.
        if (rect.Width < 2 || rect.Height < 2)
        {
            return (BuildCheck.Fail("Drag at least 2×2 tiles for a room."), null);
        }

        var handle = sim.Content.FloorHandle(floorTypeId);
        var floorTiles = new List<TileCoord>();
        foreach (var tile in rect.Tiles())
        {
            switch (CheckPaintTile(sim, grid, tile, handle))
            {
                case null:
                    floorTiles.Add(tile);
                    break;
                case { Length: > 0 } problem:
                    return (BuildCheck.Fail(problem), null);
            }
        }

        var newWalls = new List<EdgeCoord>();
        foreach (var edge in EdgeCoord.Between(new TileCoord(rect.X, rect.Y), new TileCoord(rect.Right, rect.Bottom)))
        {
            switch (CheckEdge(sim, grid, edge, EdgeKind.Wall))
            {
                case null:
                    newWalls.Add(edge);
                    break;
                case { Length: > 0 } problem:
                    return (BuildCheck.Fail(problem), null);
            }
        }

        var door = RoomDoorEdge(rect, doorSide);
        bool newDoor = grid.GetEdge(door) != EdgeKind.Door;
        if (floorTiles.Count == 0 && newWalls.Count == 0 && !newDoor)
        {
            return (BuildCheck.Fail("That room is already built."), null);
        }

        var balance = sim.Content.Balance.Building;
        long cost = (long)floorTiles.Count * floorDef.Cost + (long)newWalls.Count * balance.WallCost + (newDoor ? balance.DoorCost : 0);
        var plan = new RoomPlan(rect, handle, floorDef.Name, floorTiles, newWalls, door, newDoor);
        return (Affordable(sim, new BuildCheck(true, cost, null, rect.Width * rect.Height)), plan);
    }

    /// <summary>
    /// The touched room (or rooms) and the box become one room. The new part takes the room's own floor, walls go
    /// round the new outline and the ones left inside come down. A door is added only if the way out was lost.
    /// </summary>
    private static (BuildCheck Check, RoomPlan? Plan) ExtendRoom(Simulation sim, int level, TileRect rect, List<Room> touched, Direction doorSide)
    {
        var grid = sim.World.Floors[level];
        var rooms = sim.RoomsOn(level);
        var balance = sim.Content.Balance.Building;
        var main = touched.OrderByDescending(room => room.Tiles.Count(rect.Contains)).ThenBy(room => room.Index).First();
        var handle = grid.GetFloor(main.Tiles.First(rect.Contains));
        string floorName = sim.Content.FloorType(handle)?.Name ?? "Floor";
        string name = main.TypeId is { } type && sim.Content.Rooms.TryGet(type, out var def) ? def.Name : "room";

        var whole = new HashSet<TileCoord>(rect.Tiles());
        foreach (var room in touched) whole.UnionWith(room.Tiles);

        var added = rect.Tiles().Where(tile => !rooms.IsIndoor(tile)).ToList();
        var floorTiles = new List<TileCoord>();
        foreach (var tile in added)
        {
            switch (CheckPaintTile(sim, grid, tile, handle))
            {
                case null:
                    floorTiles.Add(tile);
                    break;
                case { Length: > 0 } problem:
                    return (BuildCheck.Fail(problem), null);
            }

            if (grid.ObjectAt(tile) is { } placed && sim.Content.Objects.TryGet(placed.DefId, out var thing)
                && thing.Placement == PlacementArea.Outdoor)
            {
                return (BuildCheck.Fail($"{thing.Name} goes outdoors. Move it first."), null);
            }
        }

        var directions = new[] { Direction.North, Direction.South, Direction.East, Direction.West };
        var outline = new List<(TileCoord Tile, Direction Side, EdgeCoord Edge)>();
        var removed = new HashSet<EdgeCoord>();
        foreach (var tile in whole.OrderBy(t => t.Y).ThenBy(t => t.X))
        {
            foreach (var direction in directions)
            {
                var edge = EdgeCoord.Of(tile, direction);
                if (!whole.Contains(tile.Neighbor(direction))) outline.Add((tile, direction, edge));
                else if (grid.InBounds(edge) && grid.GetEdge(edge) != EdgeKind.None) removed.Add(edge);
            }
        }

        var newWalls = new List<EdgeCoord>();
        foreach (var (_, _, edge) in outline)
        {
            if (grid.GetEdge(edge) != EdgeKind.None) continue;
            switch (CheckEdge(sim, grid, edge, EdgeKind.Wall))
            {
                case null:
                    newWalls.Add(edge);
                    break;
                case { Length: > 0 } problem:
                    return (BuildCheck.Fail(problem), null);
            }
        }

        // Does a door still lead outside? Only add one if the room lost its way out.
        bool Outdoors(TileCoord tile) => !whole.Contains(tile) && !rooms.IsIndoor(tile);
        bool anyDoor = outline.Any(side => grid.GetEdge(side.Edge) == EdgeKind.Door);
        bool doorOutside = outline.Any(side => grid.GetEdge(side.Edge) == EdgeKind.Door && Outdoors(side.Tile.Neighbor(side.Side)));
        bool lostDoor = removed.Any(edge => grid.GetEdge(edge) == EdgeKind.Door);
        var door = RoomDoorEdge(rect, doorSide);
        bool newDoor = false;
        if (!anyDoor || (lostDoor && !doorOutside))
        {
            bool Clear(TileCoord tile) => !grid.InBounds(tile) || grid.ObjectIdAt(tile) == 0;
            var places = outline.Where(side => Outdoors(side.Tile.Neighbor(side.Side))
                    && Clear(side.Tile) && Clear(side.Tile.Neighbor(side.Side)))
                .ToList();
            if (places.Count == 0) return (BuildCheck.Fail("There'd be no way in. Clear a space by one of the new walls."), null);
            var wanted = RoomDoorEdge(rect, doorSide);
            door = places.OrderBy(side => side.Side == doorSide ? 0 : 1)
                .ThenBy(side => Math.Abs(side.Edge.X - wanted.X) + Math.Abs(side.Edge.Y - wanted.Y))
                .First().Edge;
            newDoor = true;
        }

        long refund = 0;
        foreach (var edge in removed)
        {
            var kind = grid.GetEdge(edge);
            long built = EdgeCost(balance, kind) + (kind == EdgeKind.Wall ? 0 : balance.WallCost);
            refund += (long)Math.Round(built * balance.DemolishRefundRate);
        }

        long cost = (long)floorTiles.Count * (sim.Content.FloorType(handle)?.Cost ?? 0) + (long)newWalls.Count * balance.WallCost
            + (newDoor ? balance.DoorCost : 0) - refund;
        var plan = new RoomPlan(rect, handle, floorName, floorTiles, newWalls, door, newDoor)
        {
            Extends = name,
            RemovedEdges = removed.OrderBy(e => e.Y).ThenBy(e => e.X).ThenBy(e => e.Axis).ToList(),
        };
        return (Affordable(sim, new BuildCheck(true, cost, null, whole.Count)), plan);
    }

    /// <summary>The door goes in the middle of the chosen side.</summary>
    public static EdgeCoord RoomDoorEdge(TileRect rect, Direction side) => side switch
    {
        Direction.North => EdgeCoord.Of(new TileCoord(rect.X + (rect.Width - 1) / 2, rect.Y), Direction.North),
        Direction.West => EdgeCoord.Of(new TileCoord(rect.X, rect.Y + (rect.Height - 1) / 2), Direction.West),
        Direction.East => EdgeCoord.Of(new TileCoord(rect.Right - 1, rect.Y + (rect.Height - 1) / 2), Direction.East),
        _ => EdgeCoord.Of(new TileCoord(rect.X + (rect.Width - 1) / 2, rect.Bottom - 1), Direction.South),
    };

    public static long EdgeCost(BuildingBalanceDef balance, EdgeKind kind) => kind switch
    {
        EdgeKind.Wall => balance.WallCost,
        EdgeKind.Door => balance.DoorCost,
        EdgeKind.Window => balance.WindowCost,
        _ => 0,
    };

    /// <param name="free">Moving something you already own: the same rules, but no cost.</param>
    /// <param name="ignoreObjectId">An object being moved: its own tiles don't count as in the way.</param>
    public static BuildCheck PlaceObject(Simulation sim, int level, string defId, TileCoord origin, GridRotation rotation, bool free = false, int ignoreObjectId = 0)
    {
        if (!sim.Content.Objects.TryGet(defId, out var def))
        {
            return BuildCheck.Fail($"Unknown object '{defId}'.");
        }

        var grid = sim.World.Floors[level];
        var footprint = ObjectFootprint(def, origin, rotation);
        if (CheckFootprint(sim, grid, footprint, needsPavement: false, ignoreObjectId) is { } problem)
        {
            return BuildCheck.Fail(problem);
        }

        var rooms = sim.RoomsOn(level);
        bool allIndoor = footprint.Tiles().All(rooms.IsIndoor);
        bool anyIndoor = footprint.Tiles().Any(rooms.IsIndoor);
        if (def.Placement == PlacementArea.Indoor && !allIndoor)
        {
            return BuildCheck.Fail($"{def.Name} goes indoors (inside a room closed off by walls).");
        }

        if (def.Placement == PlacementArea.Outdoor && anyIndoor)
        {
            return BuildCheck.Fail($"{def.Name} goes outdoors.");
        }

        if (anyIndoor && !allIndoor)
        {
            return BuildCheck.Fail("It can't straddle a wall.");
        }

        // An object on either side of a door seals the room: staff then say there's no break room or restroom.
        if (BlocksDoor(grid, footprint))
        {
            return BuildCheck.Fail("Keep the space in front of a door clear, or nobody can get through.");
        }

        return free ? new BuildCheck(true, 0, null, 1) : Affordable(sim, new BuildCheck(true, def.Cost, null, 1));
    }

    /// <summary>True when any tile of the footprint touches a door.</summary>
    public static bool BlocksDoor(FloorGrid grid, TileRect footprint) =>
        footprint.Tiles().Any(t => new[] { Direction.North, Direction.South, Direction.East, Direction.West }
            .Any(d => grid.EdgeBetween(t, d) == EdgeKind.Door));

    /// <param name="ignoreStallId">A stall being moved: its own tiles don't count as in the way.</param>
    public static BuildCheck PlaceStall(Simulation sim, int level, TileCoord origin, GridRotation rotation, bool free = false, int ignoreStallId = 0)
    {
        var grid = sim.World.Floors[level];
        var footprint = StallFootprint(origin, rotation);
        if (CheckFootprint(sim, grid, footprint, needsPavement: true, ignoreStallId: ignoreStallId) is { } problem)
        {
            return BuildCheck.Fail(problem);
        }

        var rooms = sim.RoomsOn(level);
        var roomIndexes = footprint.Tiles().Select(t => rooms.RoomAt(t)?.Index ?? -1).Distinct().Count();
        if (roomIndexes > 1)
        {
            return BuildCheck.Fail("A parking space can't straddle a wall.");
        }

        return free ? new BuildCheck(true, 0, null, 1) : Affordable(sim, new BuildCheck(true, sim.Content.Balance.Building.StallCost, null, 1));
    }

    /// <summary>
    /// Where the spaces of a row go: side by side from the first one toward <paramref name="end"/>, along the short
    /// side of a space so they touch like parked cars.
    /// </summary>
    public static IReadOnlyList<TileCoord> StallRow(TileCoord first, TileCoord end, GridRotation rotation)
    {
        var (width, depth) = rotation.RotateSize(StallWidth, StallLength);
        bool across = width < depth;
        int delta = across ? end.X - first.X : end.Y - first.Y;
        int count = Math.Min(MaxStallRow, 1 + (int)Math.Round(Math.Abs(delta) / (double)StallWidth, MidpointRounding.AwayFromZero));
        int step = Math.Sign(delta) * StallWidth;
        return Enumerable.Range(0, count)
            .Select(i => across ? new TileCoord(first.X + i * step, first.Y) : new TileCoord(first.X, first.Y + i * step))
            .ToArray();
    }

    private static string? CheckFootprint(Simulation sim, FloorGrid grid, TileRect footprint, bool needsPavement, int ignoreObjectId = 0, int ignoreStallId = 0)
    {
        if (!sim.World.LotBounds.Contains(footprint))
        {
            return "You can only build on your lot.";
        }

        foreach (var tile in footprint.Tiles())
        {
            if (grid.ObjectIdAt(tile) is var objectId and not 0 && objectId != ignoreObjectId)
            {
                return "Something is already there.";
            }

            if (grid.StallIdAt(tile) is var stallId and not 0 && stallId != ignoreStallId)
            {
                return "A parking space is already there.";
            }

            var floor = sim.Content.FloorType(grid.GetFloor(tile));
            if (floor is null || !floor.Buildable)
            {
                return "There's no floor there.";
            }

            if (needsPavement && floor.Layer == FloorLayer.Terrain)
            {
                return "Parking spaces need pavement: paint gravel, asphalt or concrete first.";
            }

            // Walls inside the footprint would cut it in two.
            if (tile.X + 1 < footprint.Right && grid.EdgeBetween(tile, Direction.East) != EdgeKind.None)
            {
                return "A wall is in the way.";
            }

            if (tile.Y + 1 < footprint.Bottom && grid.EdgeBetween(tile, Direction.South) != EdgeKind.None)
            {
                return "A wall is in the way.";
            }
        }

        return null;
    }

    /// <summary>What demolishing the thing on a tile would refund. Objects first, then stalls.</summary>
    public static BuildCheck DemolishAt(Simulation sim, int level, TileCoord tile)
    {
        var grid = sim.World.Floors[level];
        double rate = sim.Content.Balance.Building.DemolishRefundRate;
        if (grid.ObjectAt(tile) is { } placed)
        {
            long cost = sim.Content.Objects.TryGet(placed.DefId, out var def) ? def.Cost : 0;
            return new BuildCheck(true, -(long)Math.Round(cost * rate), null, 1);
        }

        if (grid.StallAt(tile) is { } stall)
        {
            if (stall.CarId != 0 || stall.ReservedForCarId != 0)
            {
                return BuildCheck.Fail("Move the car off this space first.");
            }

            return new BuildCheck(true, -(long)Math.Round(sim.Content.Balance.Building.StallCost * rate), null, 1);
        }

        // Nothing on the tile: take up a built floor, back to the ground the map started with.
        if (grid.InBounds(tile) && sim.World.LotBounds.Contains(tile)
            && sim.Content.FloorType(grid.GetFloor(tile)) is { Buildable: true } floor && floor.Layer != FloorLayer.Terrain
            && OriginalTerrain(sim, tile) is { } terrain && terrain != grid.GetFloor(tile))
        {
            return new BuildCheck(true, -(long)Math.Round(floor.Cost * rate), null, 1);
        }

        return BuildCheck.Fail("Nothing to demolish here.");
    }

    /// <summary>The natural ground (grass, dirt) a tile had before anything was built, from the scenario's terrain fills.</summary>
    internal static FloorTypeHandle? OriginalTerrain(Simulation sim, TileCoord tile)
    {
        FloorTypeHandle? found = null;
        foreach (var fill in sim.Content.Scenarios.Get(sim.State.ScenarioId).Map.Terrain)
        {
            if (sim.Content.FloorTypes.TryGet(fill.Floor, out var def) && def.Layer == FloorLayer.Terrain
                && fill.Rect.Contains(tile))
            {
                found = sim.Content.FloorHandle(fill.Floor);
            }
        }

        return found;
    }

    /// <summary>
    /// Clearing an area: every object and empty stall touching it, every wall, door and window on or inside
    /// its outline, and then the built floor on tiles left empty. Stalls with a car on them stay.
    /// </summary>
    public static (BuildCheck Check, DemolishPlan? Plan) DemolishArea(Simulation sim, int level, TileRect rect)
    {
        var grid = sim.World.Floors[level];
        var balance = sim.Content.Balance.Building;
        double rate = balance.DemolishRefundRate;
        long refund = 0;

        var objects = new HashSet<int>();
        var stalls = new HashSet<int>();
        int stallsKept = 0;
        foreach (var tile in rect.Tiles().Where(grid.InBounds))
        {
            if (grid.ObjectIdAt(tile) is var objectId and not 0 && objects.Add(objectId)
                && sim.Content.Objects.TryGet(grid.FindObject(objectId)!.DefId, out var def))
            {
                refund += (long)Math.Round(def.Cost * rate);
            }

            if (grid.StallAt(tile) is { } stall && !stalls.Contains(stall.Id))
            {
                if (stall.CarId != 0 || stall.ReservedForCarId != 0)
                {
                    stallsKept++;
                }
                else
                {
                    stalls.Add(stall.Id);
                    refund += (long)Math.Round(balance.StallCost * rate);
                }
            }
        }

        var edges = new List<EdgeCoord>();
        for (int y = rect.Y; y <= rect.Bottom; y++)
        {
            for (int x = rect.X; x <= rect.Right; x++)
            {
                if (x < rect.Right)
                {
                    edges.Add(new EdgeCoord(x, y, EdgeAxis.Horizontal));
                }

                if (y < rect.Bottom)
                {
                    edges.Add(new EdgeCoord(x, y, EdgeAxis.Vertical));
                }
            }
        }

        edges = edges.Where(e => grid.InBounds(e) && grid.GetEdge(e) != EdgeKind.None).ToList();
        foreach (var edge in edges)
        {
            var kind = grid.GetEdge(edge);
            long built = EdgeCost(balance, kind) + (kind == EdgeKind.Wall ? 0 : balance.WallCost);
            refund += (long)Math.Round(built * rate);
        }

        // Floors come up only where nothing will be left standing.
        var floors = new List<(TileCoord Tile, FloorTypeHandle Ground)>();
        foreach (var tile in rect.Tiles().Where(t => grid.InBounds(t) && sim.World.LotBounds.Contains(t)))
        {
            bool cleared = (grid.ObjectIdAt(tile) == 0 || objects.Contains(grid.ObjectIdAt(tile)))
                && (grid.StallIdAt(tile) == 0 || stalls.Contains(grid.StallIdAt(tile)));
            if (cleared && sim.Content.FloorType(grid.GetFloor(tile)) is { Buildable: true } floor && floor.Layer != FloorLayer.Terrain
                && OriginalTerrain(sim, tile) is { } ground && ground != grid.GetFloor(tile))
            {
                floors.Add((tile, ground));
                refund += (long)Math.Round(floor.Cost * rate);
            }
        }

        int count = objects.Count + stalls.Count + edges.Count + floors.Count;
        if (count == 0)
        {
            return (BuildCheck.Fail(stallsKept > 0 ? "Move the cars off these spaces first." : "Nothing to demolish here."), null);
        }

        var plan = new DemolishPlan(objects.ToList(), stalls.ToList(), edges, floors, stallsKept);
        return (new BuildCheck(true, -refund, null, count), plan);
    }

    public static BuildCheck DemolishEdges(Simulation sim, int level, IReadOnlyList<EdgeCoord> edges)
    {
        var grid = sim.World.Floors[level];
        var balance = sim.Content.Balance.Building;
        long refund = 0;
        int count = 0;
        foreach (var edge in edges.Distinct())
        {
            if (!grid.InBounds(edge))
            {
                continue;
            }

            var kind = grid.GetEdge(edge);
            if (kind == EdgeKind.None)
            {
                continue;
            }

            // Removing a door or window leaves the wall; removing a wall removes it all.
            refund += (long)Math.Round(EdgeCost(balance, kind) * balance.DemolishRefundRate);
            count++;
        }

        return count == 0 ? BuildCheck.Fail("No walls there.") : new BuildCheck(true, -refund, null, count);
    }

    /// <summary>How deep a strip of land is. The last one on a side may be shallower.</summary>
    public const int LandStripDepth = 8;

    /// <summary>
    /// The next strip of ground that can be bought on one side of the lot, and its price. The road is to the south,
    /// so the lot grows west, north and east until it reaches the edge of the map.
    /// </summary>
    public static (BuildCheck Check, TileRect? Strip) BuyLand(Simulation sim, LandSide side)
    {
        var lot = sim.World.LotBounds;
        int room = side switch
        {
            LandSide.West => lot.X,
            LandSide.North => lot.Y,
            _ => sim.World.Width - lot.Right,
        };
        int depth = Math.Min(LandStripDepth, room);
        if (depth <= 0)
        {
            return (BuildCheck.Fail($"There's no more land to the {side.ToString().ToLowerInvariant()}."), null);
        }

        var strip = side switch
        {
            LandSide.West => new TileRect(lot.X - depth, lot.Y, depth, lot.Height),
            LandSide.North => new TileRect(lot.X, lot.Y - depth, lot.Width, depth),
            _ => new TileRect(lot.Right, lot.Y, depth, lot.Height),
        };
        int tiles = strip.Width * strip.Height;
        long cost = (long)tiles * sim.Content.Balance.Building.LandCostPerTile;
        return (Affordable(sim, new BuildCheck(true, cost, null, tiles)), strip);
    }

    private static BuildCheck Affordable(Simulation sim, BuildCheck check) =>
        check.Ok && !sim.CanAfford(check.Cost)
            ? new BuildCheck(false, check.Cost, $"Not enough cash (${check.Cost:N0} needed).", check.Count)
            : check;
}
