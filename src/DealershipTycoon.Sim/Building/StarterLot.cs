using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Building;

/// <summary>
/// What a new career starts with, so the first screen isn't an empty field: a small office trailer on the
/// gravel (a working sales office) with a washroom, three spaces for sale facing the road, one off-sale space for a car
/// that isn't ready, and a light pole. Free: it comes with the lease.
/// Built through the normal commands, so it follows the same rules as anything the player builds.
/// </summary>
public static class StarterLot
{
    /// <summary>The trailer's floor area.</summary>
    public static readonly TileRect Trailer = new(12, 21, 6, 4);

    /// <summary>A small restroom built onto the trailer's east end.</summary>
    public static readonly TileRect Washroom = new(18, 21, 2, 3);

    /// <summary>The off-sale space, around the back of the washroom.</summary>
    public static readonly TileCoord OffSaleSpace = new(30, 21);

    public static void Build(Simulation sim)
    {
        var t = Trailer;
        sim.RunFree(
        [
            new BuildRoomCommand(0, t, "carpet", Direction.South),
            new BuildEdgesCommand(0, [EdgeCoord.Of(new TileCoord(t.X + 1, t.Bottom - 1), Direction.South), EdgeCoord.Of(new TileCoord(t.Right - 2, t.Bottom - 1), Direction.South)], EdgeKind.Window),
            new PlaceObjectCommand(0, "desk", new TileCoord(t.X + 1, t.Y + 1), GridRotation.R0),
            new PlaceObjectCommand(0, "chair", new TileCoord(t.X + 1, t.Y + 2), GridRotation.R0),
            new PlaceObjectCommand(0, "chair", new TileCoord(t.X + 2, t.Y + 2), GridRotation.R0),
            new PlaceObjectCommand(0, "filing_cabinet", new TileCoord(t.Right - 1, t.Y), GridRotation.R0),

            // A washroom on the trailer's end, so the first hire doesn't quit over it.
            new BuildRoomCommand(0, Washroom, "linoleum", Direction.West), // the door is inside, off the office
            new PlaceObjectCommand(0, "toilet", new TileCoord(Washroom.X, Washroom.Y), GridRotation.R0),
            new PlaceObjectCommand(0, "sink", new TileCoord(Washroom.X + 1, Washroom.Y), GridRotation.R0),
            new PlaceStallCommand(0, new TileCoord(20, 28), GridRotation.R180),
            new PlaceStallCommand(0, new TileCoord(23, 28), GridRotation.R180),
            new PlaceStallCommand(0, new TileCoord(26, 28), GridRotation.R180),
            new PlaceObjectCommand(0, "light_pole", new TileCoord(24, 26), GridRotation.R0),
            new PlaceStallCommand(0, OffSaleSpace, GridRotation.R0),
        ]);
        sim.RunFree([new SetStallRoleCommand([sim.World.Ground.StallAt(OffSaleSpace)!.Id], StallRole.OffSale)]);
    }
}
