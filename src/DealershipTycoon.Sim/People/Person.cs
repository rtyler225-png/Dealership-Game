using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.People;

public enum PersonKind
{
    Customer,
    Staff,
    PrivateSeller,
}

/// <summary>
/// Someone on the map: a customer or a staff member. Holds position and movement; what they want lives in
/// <see cref="Customer"/> or <see cref="Staff"/>. People are live sim objects: customers aren't saved
/// (a loaded game starts with an empty lot) and staff are saved as a roster, not as positions.
/// </summary>
public sealed class Person
{
    private readonly List<TileCoord> _path = [];

    public Person(int id, PersonKind kind, WorldPos position)
    {
        Id = id;
        Kind = kind;
        Position = position;
    }

    public int Id { get; }

    public PersonKind Kind { get; }

    public WorldPos Position { get; internal set; }

    /// <summary>Radians, 0 = north, clockwise.</summary>
    public double Heading { get; internal set; }

    /// <summary>False while off the map (on a test drive, or not at work).</summary>
    public bool OnMap { get; internal set; } = true;

    /// <summary>Tiles still to walk through; empty when standing still.</summary>
    public IReadOnlyList<TileCoord> Path => _path;

    public int PathIndex { get; internal set; }

    public bool IsMoving => PathIndex < _path.Count;

    /// <summary>A short thought shown in a bubble until <see cref="ThoughtUntil"/>.</summary>
    public string? Thought { get; private set; }

    public long ThoughtUntil { get; private set; }

    /// <summary>Whether the thought is good news (shown green) or bad (red); null for neutral.</summary>
    public bool? ThoughtPositive { get; private set; }

    public CustomerMind? Customer { get; internal set; }

    public StaffMind? Staff { get; internal set; }

    public PrivateSellerMind? PrivateSeller { get; internal set; }

    internal void Think(string thought, long untilTick, bool? positive = null)
    {
        Thought = thought;
        ThoughtUntil = untilTick;
        ThoughtPositive = positive;
    }

    internal void SetPath(List<TileCoord> path)
    {
        _path.Clear();
        _path.AddRange(path);

        // Skip the tile we're already standing on.
        PathIndex = _path.Count > 0 && TileCoord.FromWorld(Position) == _path[0] ? 1 : 0;
    }

    internal void StopMoving()
    {
        _path.Clear();
        PathIndex = 0;
    }

    /// <summary>Moves along the path by up to <paramref name="distance"/> meters. Returns true when the path is done.</summary>
    internal bool Advance(double distance)
    {
        while (distance > 0 && PathIndex < _path.Count)
        {
            var target = _path[PathIndex].Center;
            var delta = target - Position;
            double length = Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y);
            if (length > 1e-6)
            {
                Heading = Math.Atan2(delta.X, -delta.Y);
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
