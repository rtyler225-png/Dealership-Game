using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.Core;

/// <summary>
/// The one place that knows how sim coordinates (meters) map to canvas pixels. Every view and every
/// click goes through it: screen point → canvas → world → tile. Moving to an isometric view later
/// means changing this class, not the sim.
/// </summary>
public sealed class WorldProjection
{
    /// <summary>Canvas pixels per meter (and per tile) at zoom 1.</summary>
    public const float PixelsPerMeter = 32f;

    public Vector2 ToCanvas(WorldPos pos) => new((float)pos.X * PixelsPerMeter, (float)pos.Y * PixelsPerMeter);

    public WorldPos ToWorld(Vector2 canvas) => new(canvas.X / PixelsPerMeter, canvas.Y / PixelsPerMeter);

    public TileCoord ToTile(Vector2 canvas) => TileCoord.FromWorld(ToWorld(canvas));

    /// <summary>The canvas rectangle a tile covers.</summary>
    public Rect2 TileToCanvas(TileCoord tile) =>
        new(tile.X * PixelsPerMeter, tile.Y * PixelsPerMeter, PixelsPerMeter, PixelsPerMeter);

    /// <summary>The canvas rectangle a block of tiles covers.</summary>
    public Rect2 RectToCanvas(TileRect rect) =>
        new(rect.X * PixelsPerMeter, rect.Y * PixelsPerMeter, rect.Width * PixelsPerMeter, rect.Height * PixelsPerMeter);

    /// <summary>The canvas size of a whole map.</summary>
    public Vector2 MapSize(World world) => new(world.Width * PixelsPerMeter, world.Height * PixelsPerMeter);
}
