using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim;

public sealed partial class Simulation
{
    /// <summary>Adds a strip bought beside the lot. The strip shares a whole side with it, so the lot stays a rectangle.</summary>
    internal void GrowLot(TileRect strip)
    {
        var lot = World.LotBounds;
        int x = Math.Min(lot.X, strip.X), y = Math.Min(lot.Y, strip.Y);
        World.LotBounds = new TileRect(x, y, Math.Max(lot.Right, strip.Right) - x, Math.Max(lot.Bottom, strip.Bottom) - y);
        Publish(new LotGrown(Clock.Tick, strip));
    }
}
