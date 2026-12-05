using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Commands;

// Build mode commands. Each checks with BuildRules (the same check the preview uses), then applies
// the change and pays for it. Tiles or edges that don't fit are skipped, so a drag can cross the road.

public sealed record PaintFloorCommand(int Level, TileRect Rect, string FloorTypeId) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var check = BuildRules.PaintFloor(sim, Level, Rect, FloorTypeId);
        if (!check.Ok)
        {
            return CommandResult.Fail(check.Reason!);
        }

        var grid = sim.World.Floors[Level];
        var handle = sim.Content.FloorHandle(FloorTypeId);
        foreach (var tile in Rect.Tiles())
        {
            if (BuildRules.CheckPaintTile(sim, grid, tile, handle) is null)
            {
                grid.SetFloor(tile, handle);
            }
        }

        sim.Pay(LedgerCategory.Construction, check.Cost, $"{check.Count} tiles of {sim.Content.FloorTypes.Get(FloorTypeId).Name}");
        return CommandResult.Ok;
    }
}

public sealed record BuildEdgesCommand(int Level, IReadOnlyList<EdgeCoord> Edges, EdgeKind Kind) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var check = BuildRules.BuildEdges(sim, Level, Edges, Kind);
        if (!check.Ok)
        {
            return CommandResult.Fail(check.Reason!);
        }

        var grid = sim.World.Floors[Level];
        foreach (var edge in Edges.Distinct())
        {
            if (BuildRules.CheckEdge(sim, grid, edge, Kind) is null)
            {
                grid.SetEdge(edge, Kind);
            }
        }

        string what = Kind switch
        {
            EdgeKind.Door => "doors",
            EdgeKind.Window => "windows",
            _ => "wall sections",
        };
        sim.Pay(LedgerCategory.Construction, check.Cost, $"{check.Count} {what}");
        return CommandResult.Ok;
    }
}

public sealed record PlaceObjectCommand(int Level, string ObjectId, TileCoord Origin, GridRotation Rotation) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var check = BuildRules.PlaceObject(sim, Level, ObjectId, Origin, Rotation);
        if (!check.Ok)
        {
            return CommandResult.Fail(check.Reason!);
        }

        var def = sim.Content.Objects.Get(ObjectId);
        var footprint = BuildRules.ObjectFootprint(def, Origin, Rotation);
        sim.World.Floors[Level].AddObject(new PlacedObject(sim.State.NewId(), ObjectId, Level, footprint, Rotation));
        sim.Pay(LedgerCategory.Construction, check.Cost, def.Name);
        return CommandResult.Ok;
    }
}

public sealed record BuyLandCommand(LandSide Side) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var (check, strip) = BuildRules.BuyLand(sim, Side);
        if (!check.Ok || strip is not { } land)
        {
            return CommandResult.Fail(check.Reason!);
        }

        sim.GrowLot(land);
        sim.Pay(LedgerCategory.Construction, check.Cost, $"{check.Count} m² of land to the {Side.ToString().ToLowerInvariant()}");
        return CommandResult.Ok;
    }
}

public sealed record PlaceStallCommand(int Level, TileCoord Origin, GridRotation Rotation) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var check = BuildRules.PlaceStall(sim, Level, Origin, Rotation);
        if (!check.Ok)
        {
            return CommandResult.Fail(check.Reason!);
        }

        var footprint = BuildRules.StallFootprint(Origin, Rotation);
        sim.World.Floors[Level].AddStall(new ParkingStall(sim.State.NewId(), Level, footprint, Rotation));
        sim.Pay(LedgerCategory.Construction, check.Cost, "Parking stall");
        return CommandResult.Ok;
    }
}

/// <summary>
/// A row of parking spaces laid out in one drag. Each is bought on its own: those that can't go where they are, or
/// that the cash no longer covers, are left out.
/// </summary>
public sealed record PlaceStallsCommand(int Level, IReadOnlyList<TileCoord> Origins, GridRotation Rotation) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        string? why = null;
        int placed = 0;
        foreach (var origin in Origins)
        {
            var result = new PlaceStallCommand(Level, origin, Rotation).Execute(sim);
            if (result.Succeeded) placed++;
            else why ??= result.Error;
        }

        return placed > 0 ? CommandResult.Ok : CommandResult.Fail(why ?? "Drag to lay out a row of spaces.");
    }
}

/// <summary>
/// Picks up an object and puts it down somewhere else, possibly turned. Free; the same placement rules as buying it
/// (indoors or outdoors, nothing in the way). If it can't go there, it stays where it was.
/// </summary>
public sealed record MoveObjectCommand(int Level, int ObjectId, TileCoord Origin, GridRotation Rotation) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var grid = sim.World.Floors[Level];
        if (grid.FindObject(ObjectId) is not { } placed)
        {
            return CommandResult.Fail("That's not there anymore.");
        }

        if (sim.CarOnLift.ContainsKey(ObjectId))
        {
            return CommandResult.Fail("There's a car up on that lift.");
        }

        var check = BuildRules.PlaceObject(sim, Level, placed.DefId, Origin, Rotation, free: true, ignoreObjectId: placed.Id);
        if (!check.Ok)
        {
            return CommandResult.Fail(check.Reason!);
        }

        grid.RemoveObject(placed.Id);
        var def = sim.Content.Objects.Get(placed.DefId);
        grid.AddObject(placed with { Footprint = BuildRules.ObjectFootprint(def, Origin, Rotation), Rotation = Rotation });
        return CommandResult.Ok;
    }
}

/// <summary>Picks up a parking stall and puts it down somewhere else. A car parked on it comes along. Free.</summary>
public sealed record MoveStallCommand(int Level, int StallId, TileCoord Origin, GridRotation Rotation) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var grid = sim.World.Floors[Level];
        if (grid.FindStall(StallId) is not { } stall)
        {
            return CommandResult.Fail("That stall's not there anymore.");
        }

        if (stall.ReservedForCarId != 0)
        {
            return CommandResult.Fail("A car is on its way to that stall.");
        }

        var car = sim.FindCar(stall.CarId);
        if (car is not null && car.Status != Inventory.CarStatus.OnStall)
        {
            return CommandResult.Fail("Wait until its car is back and parked.");
        }

        var check = BuildRules.PlaceStall(sim, Level, Origin, Rotation, free: true, ignoreStallId: stall.Id);
        if (!check.Ok)
        {
            return CommandResult.Fail(check.Reason!);
        }

        grid.RemoveStall(stall.Id);
        var moved = new ParkingStall(stall.Id, Level, BuildRules.StallFootprint(Origin, Rotation), Rotation, stall.Role) { CarId = stall.CarId };
        grid.AddStall(moved);
        if (car is not null)
        {
            car.Position = moved.Center;
            car.Heading = Rotation.Degrees() * Math.PI / 180.0;
        }

        return CommandResult.Ok;
    }
}

/// <summary>A room shell in one go: floor, walls all around and a door on <paramref name="DoorSide"/>. All or nothing.</summary>
public sealed record BuildRoomCommand(int Level, TileRect Rect, string FloorTypeId, Direction DoorSide) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var (check, plan) = BuildRules.BuildRoom(sim, Level, Rect, FloorTypeId, DoorSide);
        if (!check.Ok || plan is null)
        {
            return CommandResult.Fail(check.Reason!);
        }

        var grid = sim.World.Floors[Level];
        foreach (var tile in plan.FloorTiles)
        {
            grid.SetFloor(tile, plan.Floor);
        }

        foreach (var edge in plan.RemovedEdges)
        {
            grid.SetEdge(edge, EdgeKind.None);
        }

        foreach (var edge in plan.NewWalls)
        {
            grid.SetEdge(edge, EdgeKind.Wall);
        }

        if (plan.NewDoor)
        {
            grid.SetEdge(plan.Door, EdgeKind.Door);
        }

        sim.Pay(LedgerCategory.Construction, check.Cost,
            plan.Extends is { } room ? $"Made the {room.ToLowerInvariant()} bigger" : $"{plan.FloorName} room, {Rect.Width}×{Rect.Height}");
        return CommandResult.Ok;
    }
}

/// <summary>Removes the object or stall on a tile (or, if there's none, the built floor) and refunds part of its cost.</summary>
public sealed record DemolishAtCommand(int Level, TileCoord Tile) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var check = BuildRules.DemolishAt(sim, Level, Tile);
        if (!check.Ok)
        {
            return CommandResult.Fail(check.Reason!);
        }

        var grid = sim.World.Floors[Level];
        string memo;
        if (grid.ObjectAt(Tile) is { } placed)
        {
            grid.RemoveObject(placed.Id);
            memo = sim.Content.Objects.TryGet(placed.DefId, out var def) ? def.Name : placed.DefId;
        }
        else if (grid.StallIdAt(Tile) != 0)
        {
            grid.RemoveStall(grid.StallIdAt(Tile));
            memo = "Parking stall";
        }
        else
        {
            memo = (sim.Content.FloorType(grid.GetFloor(Tile))?.Name ?? "Floor") + " taken up";
            grid.SetFloor(Tile, BuildRules.OriginalTerrain(sim, Tile)!.Value);
        }

        sim.Pay(LedgerCategory.DemolitionRefund, check.Cost, memo);
        return CommandResult.Ok;
    }
}

/// <summary>Clears an area in one go: objects, empty stalls, walls, doors, windows and floors. Refunds part of their cost.</summary>
public sealed record DemolishAreaCommand(int Level, TileRect Rect) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var (check, plan) = BuildRules.DemolishArea(sim, Level, Rect);
        if (!check.Ok || plan is null)
        {
            return CommandResult.Fail(check.Reason!);
        }

        var grid = sim.World.Floors[Level];
        foreach (int id in plan.ObjectIds)
        {
            grid.RemoveObject(id);
        }

        foreach (int id in plan.StallIds)
        {
            grid.RemoveStall(id);
        }

        foreach (var edge in plan.Edges)
        {
            grid.SetEdge(edge, EdgeKind.None);
        }

        foreach (var (tile, ground) in plan.Floors)
        {
            grid.SetFloor(tile, ground);
        }

        sim.Pay(LedgerCategory.DemolitionRefund, check.Cost, $"Cleared {Rect.Width}×{Rect.Height} area");
        return CommandResult.Ok;
    }
}

/// <summary>Removes doors and windows (leaving the wall) or walls, refunding part of their cost.</summary>
public sealed record DemolishEdgesCommand(int Level, IReadOnlyList<EdgeCoord> Edges) : ISimCommand
{
    public CommandResult Execute(Simulation sim)
    {
        var check = BuildRules.DemolishEdges(sim, Level, Edges);
        if (!check.Ok)
        {
            return CommandResult.Fail(check.Reason!);
        }

        var grid = sim.World.Floors[Level];
        foreach (var edge in Edges.Distinct())
        {
            if (!grid.InBounds(edge))
            {
                continue;
            }

            var kind = grid.GetEdge(edge);
            grid.SetEdge(edge, kind is EdgeKind.Door or EdgeKind.Window ? EdgeKind.Wall : EdgeKind.None);
        }

        sim.Pay(LedgerCategory.DemolitionRefund, check.Cost, $"{check.Count} wall pieces");
        return CommandResult.Ok;
    }
}
