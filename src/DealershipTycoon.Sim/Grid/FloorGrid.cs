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

/// <summary>
/// One level of the building. Holds per-tile floor types for now; walls (on edges) and objects
/// (with footprints) are added in later builds.
/// </summary>
public sealed class FloorGrid
{
    private readonly FloorTypeHandle[] _floors;

    public FloorGrid(int level, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Level = level;
        Width = width;
        Height = height;
        _floors = new FloorTypeHandle[width * height];
    }

    /// <summary>0 is the ground floor.</summary>
    public int Level { get; }

    public int Width { get; }

    public int Height { get; }

    public TileRect Bounds => new(0, 0, Width, Height);

    /// <summary>Goes up by one on every change, so the renderer knows when to redraw.</summary>
    public int Revision { get; private set; }

    public bool InBounds(TileCoord tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < Width && tile.Y < Height;

    public FloorTypeHandle GetFloor(TileCoord tile) => _floors[IndexOf(tile)];

    public void SetFloor(TileCoord tile, FloorTypeHandle floor)
    {
        int index = IndexOf(tile);
        if (_floors[index] == floor)
        {
            return;
        }

        _floors[index] = floor;
        Revision++;
    }

    public void Fill(TileRect rect, FloorTypeHandle floor)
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

    private int IndexOf(TileCoord tile)
    {
        if (!InBounds(tile))
        {
            throw new ArgumentOutOfRangeException(nameof(tile), $"Tile {tile} is outside floor {Level} ({Width}x{Height}).");
        }

        return tile.Y * Width + tile.X;
    }
}
