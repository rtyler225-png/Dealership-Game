namespace DealershipTycoon.Sim.Grid;

/// <summary>
/// A compact reference to a floor type in the <see cref="Content.ContentDatabase"/>.
/// Value 0 means "no floor" (open air on an upper level); otherwise it is the floor type's index + 1.
/// Handles are only meaningful for the content database that made them; saves store ids instead.
/// </summary>
public readonly record struct FloorTypeHandle(ushort Value)
{
    public static readonly FloorTypeHandle None = default;

    public bool IsNone => Value == 0;
}

/// <summary>What sits on a tile edge. Walls, doors and windows all separate rooms; only doors let people through.</summary>
public enum EdgeKind : byte
{
    None = 0,
    Wall = 1,
    Door = 2,
    Window = 3,
}

/// <summary>
/// One level of the building: per-tile floor types, per-edge walls/doors/windows, and which object or
/// parking stall occupies each tile. Every change bumps <see cref="Revision"/> so views, paths and room
/// detection know to refresh.
/// </summary>
public sealed class FloorGrid
{
    private readonly FloorTypeHandle[] _floors;
    private readonly EdgeKind[] _horizontalEdges; // Width x (Height + 1): north side of (x, y)
    private readonly EdgeKind[] _verticalEdges; // (Width + 1) x Height: west side of (x, y)
    private readonly int[] _objectAt;
    private readonly int[] _stallAt;
    private readonly Dictionary<int, PlacedObject> _objects = [];
    private readonly Dictionary<int, ParkingStall> _stalls = [];

    public FloorGrid(int level, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Level = level;
        Width = width;
        Height = height;
        _floors = new FloorTypeHandle[width * height];
        _horizontalEdges = new EdgeKind[width * (height + 1)];
        _verticalEdges = new EdgeKind[(width + 1) * height];
        _objectAt = new int[width * height];
        _stallAt = new int[width * height];
    }

    /// <summary>0 is the ground floor.</summary>
    public int Level { get; }

    public int Width { get; }

    public int Height { get; }

    public TileRect Bounds => new(0, 0, Width, Height);

    /// <summary>Goes up by one on every change, so the renderer and caches know when to refresh.</summary>
    public int Revision { get; private set; }

    public IReadOnlyCollection<PlacedObject> Objects => _objects.Values;

    public IReadOnlyCollection<ParkingStall> Stalls => _stalls.Values;

    public bool InBounds(TileCoord tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < Width && tile.Y < Height;

    // ------------------------------------------------------------------ floors

    public FloorTypeHandle GetFloor(TileCoord tile) => _floors[IndexOf(tile)];

    internal void SetFloor(TileCoord tile, FloorTypeHandle floor)
    {
        int index = IndexOf(tile);
        if (_floors[index] == floor)
        {
            return;
        }

        _floors[index] = floor;
        Revision++;
    }

    internal void Fill(TileRect rect, FloorTypeHandle floor)
    {
        if (!Bounds.Contains(rect))
        {
            throw new ArgumentOutOfRangeException(nameof(rect), $"{rect} is outside floor bounds {Bounds}.");
        }

        for (int y = rect.Y; y < rect.Bottom; y++)
        {
            Array.Fill(_floors, floor, y * Width + rect.X, rect.Width);
        }

        Revision++;
    }

    /// <summary>All tiles in row-major order (row 0 first). For saving and fast rendering.</summary>
    public ReadOnlySpan<FloorTypeHandle> Tiles => _floors;

    // ------------------------------------------------------------------ edges

    public bool InBounds(EdgeCoord edge) => edge.Axis == EdgeAxis.Horizontal
        ? edge.X >= 0 && edge.X < Width && edge.Y >= 0 && edge.Y <= Height
        : edge.X >= 0 && edge.X <= Width && edge.Y >= 0 && edge.Y < Height;

    public EdgeKind GetEdge(EdgeCoord edge) => edge.Axis == EdgeAxis.Horizontal
        ? _horizontalEdges[HorizontalIndex(edge)]
        : _verticalEdges[VerticalIndex(edge)];

    internal void SetEdge(EdgeCoord edge, EdgeKind kind)
    {
        ref var slot = ref edge.Axis == EdgeAxis.Horizontal
            ? ref _horizontalEdges[HorizontalIndex(edge)]
            : ref _verticalEdges[VerticalIndex(edge)];
        if (slot == kind)
        {
            return;
        }

        slot = kind;
        Revision++;
    }

    /// <summary>The edge between a tile and its neighbor in <paramref name="direction"/>.</summary>
    public EdgeKind EdgeBetween(TileCoord tile, Direction direction)
    {
        var edge = EdgeCoord.Of(tile, direction);
        return InBounds(edge) ? GetEdge(edge) : EdgeKind.None;
    }

    /// <summary>Every edge that has something on it.</summary>
    public IEnumerable<(EdgeCoord Edge, EdgeKind Kind)> BuiltEdges()
    {
        for (int y = 0; y <= Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                var kind = _horizontalEdges[y * Width + x];
                if (kind != EdgeKind.None)
                {
                    yield return (new EdgeCoord(x, y, EdgeAxis.Horizontal), kind);
                }
            }
        }

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x <= Width; x++)
            {
                var kind = _verticalEdges[y * (Width + 1) + x];
                if (kind != EdgeKind.None)
                {
                    yield return (new EdgeCoord(x, y, EdgeAxis.Vertical), kind);
                }
            }
        }
    }

    // ------------------------------------------------------------------ objects and stalls

    /// <summary>Id of the object covering a tile, or 0.</summary>
    public int ObjectIdAt(TileCoord tile) => InBounds(tile) ? _objectAt[IndexOf(tile)] : 0;

    /// <summary>Id of the parking stall covering a tile, or 0.</summary>
    public int StallIdAt(TileCoord tile) => InBounds(tile) ? _stallAt[IndexOf(tile)] : 0;

    public PlacedObject? ObjectAt(TileCoord tile) => _objects.GetValueOrDefault(ObjectIdAt(tile));

    public ParkingStall? StallAt(TileCoord tile) => _stalls.GetValueOrDefault(StallIdAt(tile));

    public PlacedObject? FindObject(int id) => _objects.GetValueOrDefault(id);

    public ParkingStall? FindStall(int id) => _stalls.GetValueOrDefault(id);

    public bool IsOccupied(TileCoord tile) => ObjectIdAt(tile) != 0 || StallIdAt(tile) != 0;

    internal void AddObject(PlacedObject placed)
    {
        foreach (var tile in placed.Footprint.Tiles())
        {
            if (IsOccupied(tile))
            {
                throw new InvalidOperationException($"Tile {tile} is already occupied.");
            }
        }

        _objects.Add(placed.Id, placed);
        foreach (var tile in placed.Footprint.Tiles())
        {
            _objectAt[IndexOf(tile)] = placed.Id;
        }

        Revision++;
    }

    internal bool RemoveObject(int id)
    {
        if (!_objects.Remove(id, out var placed))
        {
            return false;
        }

        foreach (var tile in placed.Footprint.Tiles())
        {
            _objectAt[IndexOf(tile)] = 0;
        }

        Revision++;
        return true;
    }

    internal void AddStall(ParkingStall stall)
    {
        foreach (var tile in stall.Rect.Tiles())
        {
            if (IsOccupied(tile))
            {
                throw new InvalidOperationException($"Tile {tile} is already occupied.");
            }
        }

        _stalls.Add(stall.Id, stall);
        foreach (var tile in stall.Rect.Tiles())
        {
            _stallAt[IndexOf(tile)] = stall.Id;
        }

        Revision++;
    }

    /// <summary>Changes what a space is for, and tells the views to redraw it.</summary>
    internal void SetStallRole(ParkingStall stall, StallRole role)
    {
        if (stall.Role != role)
        {
            stall.Role = role;
            Revision++;
        }
    }

    internal bool RemoveStall(int id)
    {
        if (!_stalls.Remove(id, out var stall))
        {
            return false;
        }

        foreach (var tile in stall.Rect.Tiles())
        {
            _stallAt[IndexOf(tile)] = 0;
        }

        Revision++;
        return true;
    }

    private int IndexOf(TileCoord tile)
    {
        if (!InBounds(tile))
        {
            throw new ArgumentOutOfRangeException(nameof(tile), $"Tile {tile} is outside floor {Level} ({Width}x{Height}).");
        }

        return tile.Y * Width + tile.X;
    }

    private int HorizontalIndex(EdgeCoord edge)
    {
        if (!InBounds(edge))
        {
            throw new ArgumentOutOfRangeException(nameof(edge), $"Edge {edge} is outside floor {Level}.");
        }

        return edge.Y * Width + edge.X;
    }

    private int VerticalIndex(EdgeCoord edge)
    {
        if (!InBounds(edge))
        {
            throw new ArgumentOutOfRangeException(nameof(edge), $"Edge {edge} is outside floor {Level}.");
        }

        return edge.Y * (Width + 1) + edge.X;
    }
}

/// <summary>An object placed on the grid. <see cref="Footprint"/> is already rotated.</summary>
public sealed record PlacedObject(int Id, string DefId, int Level, TileRect Footprint, GridRotation Rotation);

/// <summary>How a parking stall slot is used in the dealership layout.</summary>
public enum StallRole
{
    /// <summary>For sale. Shoppers only look at cars parked in these.</summary>
    Display = 0,

    /// <summary>Waiting for repair: where a car taken off sale waits for a mechanic.</summary>
    ServiceQueue = 1,

    /// <summary>Not used. Kept so the numbers don't move.</summary>
    DeliveryDropoff = 2,

    /// <summary>Held back from sale.</summary>
    OffSale = 3,
}

/// <summary>A painted parking stall for one car. <see cref="CarId"/> is 0 when empty.</summary>
public sealed class ParkingStall
{
    public ParkingStall(int id, int level, TileRect rect, GridRotation rotation, StallRole role = StallRole.Display)
    {
        Id = id;
        Level = level;
        Rect = rect;
        Rotation = rotation;
        Role = role;
    }

    public int Id { get; }

    public int Level { get; }

    public TileRect Rect { get; }

    /// <summary>R0: the stall runs north-south and the car faces north. Each step turns it 90° clockwise.</summary>
    public GridRotation Rotation { get; }

    public StallRole Role { get; internal set; }

    public int CarId { get; internal set; }

    /// <summary>Also counts a car on its way to this stall.</summary>
    public int ReservedForCarId { get; internal set; }

    public bool IsFree => CarId == 0 && ReservedForCarId == 0;

    public WorldPos Center => new(Rect.X + Rect.Width / 2.0, Rect.Y + Rect.Height / 2.0);
}
