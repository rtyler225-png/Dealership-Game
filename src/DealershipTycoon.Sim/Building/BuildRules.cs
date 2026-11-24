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

public static class BuildRules
{
    public const int StallWidth = 3;
    public const int StallLength = 6;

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
                return "A wall can't cut through an object or stall.";
            }
        }

        return null;
    }

    public static long EdgeCost(BuildingBalanceDef balance, EdgeKind kind) => kind switch
    {
        EdgeKind.Wall => balance.WallCost,
        EdgeKind.Door => balance.DoorCost,
        EdgeKind.Window => balance.WindowCost,
        _ => 0,
    };

    public static BuildCheck PlaceObject(Simulation sim, int level, string defId, TileCoord origin, GridRotation rotation)
    {
        if (!sim.Content.Objects.TryGet(defId, out var def))
        {
            return BuildCheck.Fail($"Unknown object '{defId}'.");
        }

        var grid = sim.World.Floors[level];
        var footprint = ObjectFootprint(def, origin, rotation);
        if (CheckFootprint(sim, grid, footprint, needsPavement: false) is { } problem)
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

        return Affordable(sim, new BuildCheck(true, def.Cost, null, 1));
    }

    public static BuildCheck PlaceStall(Simulation sim, int level, TileCoord origin, GridRotation rotation)
    {
        var grid = sim.World.Floors[level];
        var footprint = StallFootprint(origin, rotation);
        if (CheckFootprint(sim, grid, footprint, needsPavement: true) is { } problem)
        {
            return BuildCheck.Fail(problem);
        }

        var rooms = sim.RoomsOn(level);
        var roomIndexes = footprint.Tiles().Select(t => rooms.RoomAt(t)?.Index ?? -1).Distinct().Count();
        if (roomIndexes > 1)
        {
            return BuildCheck.Fail("A stall can't straddle a wall.");
        }

        return Affordable(sim, new BuildCheck(true, sim.Content.Balance.Building.StallCost, null, 1));
    }

    private static string? CheckFootprint(Simulation sim, FloorGrid grid, TileRect footprint, bool needsPavement)
    {
        if (!sim.World.LotBounds.Contains(footprint))
        {
            return "You can only build on your lot.";
        }

        foreach (var tile in footprint.Tiles())
        {
            if (grid.ObjectIdAt(tile) != 0)
            {
                return "Something is already there.";
            }

            if (grid.StallIdAt(tile) != 0)
            {
                return "A parking stall is already there.";
            }

            var floor = sim.Content.FloorType(grid.GetFloor(tile));
            if (floor is null || !floor.Buildable)
            {
                return "There's no floor there.";
            }

            if (needsPavement && floor.Layer == FloorLayer.Terrain)
            {
                return "Stalls need pavement: paint gravel, asphalt or concrete first.";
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
                return BuildCheck.Fail("Move the car off this stall first.");
            }

            return new BuildCheck(true, -(long)Math.Round(sim.Content.Balance.Building.StallCost * rate), null, 1);
        }

        return BuildCheck.Fail("Nothing to demolish here.");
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

    private static BuildCheck Affordable(Simulation sim, BuildCheck check) =>
        check.Ok && !sim.CanAfford(check.Cost)
            ? new BuildCheck(false, check.Cost, $"Not enough cash (${check.Cost:N0} needed).", check.Count)
            : check;
}
