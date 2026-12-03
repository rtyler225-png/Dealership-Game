using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.People;

public enum VehicleTripKind
{
    ExitRoad,
    PorterMove,
}

/// <summary>Immutable visual appearance for a moving vehicle so exited cars can render without a live Car reference.</summary>
public sealed record VehicleVisual(string ModelId, string PaintId);

/// <summary>
/// A car being driven on the map: a sold car leaving for the road, or a porter moving stock. Live only,
/// never saved. Follows a tile path at driving speed and references its car and destination by ID.
/// </summary>
public sealed class Vehicle
{
    private readonly List<TileCoord> _path;

    public Vehicle(int carId, VehicleVisual visual, VehicleTripKind tripKind, List<TileCoord> path)
    {
        CarId = carId;
        Visual = visual;
        TripKind = tripKind;
        _path = path;
    }

    public int CarId { get; }

    public VehicleVisual Visual { get; }

    public VehicleTripKind TripKind { get; }

    public IReadOnlyList<TileCoord> Path => _path;

    public int PathIndex { get; internal set; }

    public WorldPos Position { get; internal set; }

    public double Heading { get; internal set; }

    /// <summary>The person driving, hidden while they drive (0 for a customer driving away).</summary>
    public int DriverId { get; init; }

    /// <summary>Destination stall id for <see cref="VehicleTripKind.PorterMove"/>, or 0.</summary>
    public int TargetStallId { get; init; }

    public bool Done { get; internal set; }

    internal bool Advance(double distance)
    {
        while (distance > 0 && PathIndex < _path.Count)
        {
            var target = _path[PathIndex].Center;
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

        return PathIndex >= _path.Count;
    }
}
