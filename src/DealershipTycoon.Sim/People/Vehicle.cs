using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;

namespace DealershipTycoon.Sim.People;

/// <summary>
/// A car being driven on the map: a sold car leaving for the road, or a porter moving stock. Live only,
/// never saved. Follows a tile path at driving speed.
/// </summary>
public sealed class Vehicle
{
    public Vehicle(Car car, List<TileCoord> path)
    {
        Car = car;
        Path = path;
        Position = car.Position;
        Heading = car.Heading;
    }

    public Car Car { get; }

    public List<TileCoord> Path { get; }

    public int PathIndex { get; set; }

    public WorldPos Position { get; set; }

    public double Heading { get; set; }

    /// <summary>Called when the path is done. Null for cars that just drive away.</summary>
    public Action? OnArrive { get; init; }

    /// <summary>The person driving, hidden while they drive (0 for a customer driving away).</summary>
    public int DriverId { get; init; }

    public bool Done { get; set; }

    public bool Advance(double distance)
    {
        while (distance > 0 && PathIndex < Path.Count)
        {
            var target = Path[PathIndex].Center;
            var delta = target - Position;
            double length = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            if (length > 1e-6)
            {
                // Turn smoothly toward the next point.
                double wanted = Math.Atan2(delta.X, -delta.Y);
                double diff = Math.IEEERemainder(wanted - Heading, Math.PI * 2);
                Heading += Math.Clamp(diff, -0.35, 0.35);
            }

            if (length <= distance)
            {
                Position = target;
                distance -= length;
                PathIndex++;
            }
            else
            {
                Position += delta * (distance / length);
                distance = 0;
            }
        }

        return PathIndex >= Path.Count;
    }
}
