using System.Text.Json.Serialization;

namespace DealershipTycoon.Sim.Grid;

// Coordinate conventions (see docs/architecture.md):
// - 1 tile = 1 meter. X grows east, Y grows south. Tile (x, y) covers world [x, x+1) x [y, y+1).
// - The road runs along the south edge of a map, so "toward the road" is +Y on the default scenario.
// - These are sim coordinates. How they map to the screen (top-down now, isometric later) is the
//   renderer's job and never leaks in here.

/// <summary>Compass direction on the grid. North is -Y.</summary>
public enum Direction
{
    North,
    East,
    South,
    West,
}

/// <summary>A continuous position in world meters.</summary>
public readonly record struct WorldPos(double X, double Y)
{
    public static WorldPos operator +(WorldPos a, WorldPos b) => new(a.X + b.X, a.Y + b.Y);

    public static WorldPos operator -(WorldPos a, WorldPos b) => new(a.X - b.X, a.Y - b.Y);

    public static WorldPos operator *(WorldPos a, double s) => new(a.X * s, a.Y * s);

    public double DistanceTo(WorldPos other) => Math.Sqrt(DistanceSquaredTo(other));

    public double DistanceSquaredTo(WorldPos other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return dx * dx + dy * dy;
    }

    public override string ToString() => $"({X:0.##}, {Y:0.##})";
}

/// <summary>A whole tile on one floor grid.</summary>
public readonly record struct TileCoord(int X, int Y)
{
    public TileCoord Offset(int dx, int dy) => new(X + dx, Y + dy);

    public TileCoord Neighbor(Direction direction) => direction switch
    {
        Direction.North => new(X, Y - 1),
        Direction.East => new(X + 1, Y),
        Direction.South => new(X, Y + 1),
        Direction.West => new(X - 1, Y),
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };

    /// <summary>The world position of the tile's center.</summary>
    [JsonIgnore]
    public WorldPos Center => new(X + 0.5, Y + 0.5);

    /// <summary>The tile that contains a world position.</summary>
    public static TileCoord FromWorld(WorldPos pos) => new((int)Math.Floor(pos.X), (int)Math.Floor(pos.Y));

    public override string ToString() => $"({X}, {Y})";
}

/// <summary>Which way a tile edge runs.</summary>
public enum EdgeAxis
{
    /// <summary>An edge along X: the north side of tile (X, Y).</summary>
    Horizontal,

    /// <summary>An edge along Y: the west side of tile (X, Y).</summary>
    Vertical,
}

/// <summary>
/// A tile edge, where walls, doors and windows sit. Stored in one canonical form so the shared edge
/// between two tiles has exactly one coordinate: the north or west side of tile (X, Y).
/// </summary>
public readonly record struct EdgeCoord(int X, int Y, EdgeAxis Axis)
{
    /// <summary>The edge on one side of a tile.</summary>
    public static EdgeCoord Of(TileCoord tile, Direction side) => side switch
    {
        Direction.North => new(tile.X, tile.Y, EdgeAxis.Horizontal),
        Direction.South => new(tile.X, tile.Y + 1, EdgeAxis.Horizontal),
        Direction.West => new(tile.X, tile.Y, EdgeAxis.Vertical),
        Direction.East => new(tile.X + 1, tile.Y, EdgeAxis.Vertical),
        _ => throw new ArgumentOutOfRangeException(nameof(side)),
    };

    /// <summary>The edge of the tile under <paramref name="pos"/> that is closest to it, and how far away it is in meters.</summary>
    public static (EdgeCoord Edge, double Distance) Nearest(WorldPos pos)
    {
        var tile = TileCoord.FromWorld(pos);
        double fx = pos.X - tile.X;
        double fy = pos.Y - tile.Y;
        (Direction dir, double dist) best = (Direction.North, fy);
        if (1 - fy < best.dist)
        {
            best = (Direction.South, 1 - fy);
        }

        if (fx < best.dist)
        {
            best = (Direction.West, fx);
        }

        if (1 - fx < best.dist)
        {
            best = (Direction.East, 1 - fx);
        }

        return (Of(tile, best.dir), best.dist);
    }

    /// <summary>
    /// The edges along the grid lines between two grid corners. If the corners share a row or column the
    /// result is a straight line; otherwise it is the outline of the rectangle they span (a room).
    /// </summary>
    public static List<EdgeCoord> Between(TileCoord cornerA, TileCoord cornerB)
    {
        var edges = new List<EdgeCoord>();
        int x0 = Math.Min(cornerA.X, cornerB.X), x1 = Math.Max(cornerA.X, cornerB.X);
        int y0 = Math.Min(cornerA.Y, cornerB.Y), y1 = Math.Max(cornerA.Y, cornerB.Y);

        void Horizontal(int y)
        {
            for (int x = x0; x < x1; x++)
            {
                edges.Add(new EdgeCoord(x, y, EdgeAxis.Horizontal));
            }
        }

        void Vertical(int x)
        {
            for (int y = y0; y < y1; y++)
            {
                edges.Add(new EdgeCoord(x, y, EdgeAxis.Vertical));
            }
        }

        if (y0 == y1)
        {
            Horizontal(y0);
        }
        else if (x0 == x1)
        {
            Vertical(x0);
        }
        else
        {
            Horizontal(y0);
            Horizontal(y1);
            Vertical(x0);
            Vertical(x1);
        }

        return edges;
    }

    /// <summary>The nearest grid corner (where four tiles meet) to a world position.</summary>
    public static TileCoord NearestCorner(WorldPos pos) => new((int)Math.Round(pos.X), (int)Math.Round(pos.Y));

    /// <summary>The two tiles this edge separates (north then south, or west then east). Either may be off the map.</summary>
    public (TileCoord First, TileCoord Second) AdjacentTiles => Axis == EdgeAxis.Horizontal
        ? (new TileCoord(X, Y - 1), new TileCoord(X, Y))
        : (new TileCoord(X - 1, Y), new TileCoord(X, Y));

    public override string ToString() => $"{Axis}({X}, {Y})";
}

/// <summary>An axis-aligned rectangle of tiles. <see cref="X"/>/<see cref="Y"/> is the top-left (north-west) tile.</summary>
public readonly record struct TileRect(int X, int Y, int Width, int Height)
{
    [JsonIgnore]
    public int Right => X + Width;

    [JsonIgnore]
    public int Bottom => Y + Height;

    [JsonIgnore]
    public int Area => Width * Height;

    [JsonIgnore]
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(TileCoord tile) => tile.X >= X && tile.X < Right && tile.Y >= Y && tile.Y < Bottom;

    public bool Contains(TileRect other) =>
        !other.IsEmpty && other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;

    public IEnumerable<TileCoord> Tiles()
    {
        for (int y = Y; y < Bottom; y++)
        {
            for (int x = X; x < Right; x++)
            {
                yield return new TileCoord(x, y);
            }
        }
    }

    public override string ToString() => $"[{X}, {Y} {Width}x{Height}]";
}
