namespace DealershipTycoon.Sim.Grid;

/// <summary>
/// Rotation of a placed object, in 90° steps clockwise as seen from above (with Y growing south).
/// Object footprints are defined unrotated in data; these helpers map them onto the grid.
/// </summary>
public enum GridRotation
{
    R0 = 0,
    R90 = 1,
    R180 = 2,
    R270 = 3,
}

public static class GridRotationExtensions
{
    public static int Degrees(this GridRotation rotation) => (int)rotation * 90;

    public static GridRotation Clockwise(this GridRotation rotation) => (GridRotation)(((int)rotation + 1) % 4);

    public static GridRotation CounterClockwise(this GridRotation rotation) => (GridRotation)(((int)rotation + 3) % 4);

    /// <summary>The footprint size after rotation: 90° and 270° swap width and height.</summary>
    public static (int Width, int Height) RotateSize(this GridRotation rotation, int width, int height) =>
        rotation is GridRotation.R90 or GridRotation.R270 ? (height, width) : (width, height);

    /// <summary>
    /// Maps a cell of an unrotated <paramref name="width"/> x <paramref name="height"/> footprint to its cell in
    /// the rotated footprint. Both are relative to the footprint's top-left corner.
    /// </summary>
    public static TileCoord RotateCell(this GridRotation rotation, TileCoord local, int width, int height) => rotation switch
    {
        GridRotation.R0 => local,
        GridRotation.R90 => new TileCoord(height - 1 - local.Y, local.X),
        GridRotation.R180 => new TileCoord(width - 1 - local.X, height - 1 - local.Y),
        GridRotation.R270 => new TileCoord(local.Y, width - 1 - local.X),
        _ => throw new ArgumentOutOfRangeException(nameof(rotation)),
    };

    /// <summary>Which way a direction points after rotation.</summary>
    public static Direction Rotate(this GridRotation rotation, Direction direction) =>
        (Direction)(((int)direction + (int)rotation) % 4);
}
