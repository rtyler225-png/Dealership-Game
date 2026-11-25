using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.People;

public enum PersonKind
{
    Customer,
    Staff,
}

/// <summary>
/// Someone on the map: a customer or a staff member. Holds position and movement; what they want lives in
/// <see cref="Customer"/> or <see cref="Staff"/>. People are live sim objects: customers aren't saved
/// (a loaded game starts with an empty lot) and staff are saved as a roster, not as positions.
/// </summary>
public sealed class Person
{
    public Person(int id, PersonKind kind, WorldPos position)
    {
        Id = id;
        Kind = kind;
        Position = position;
    }

    public int Id { get; }

    public PersonKind Kind { get; }

    public WorldPos Position { get; set; }

    /// <summary>Radians, 0 = north, clockwise.</summary>
    public double Heading { get; set; }

    /// <summary>False while off the map (on a test drive, or not at work).</summary>
    public bool OnMap { get; set; } = true;

    /// <summary>Tiles still to walk through; empty when standing still.</summary>
    public List<TileCoord> Path { get; } = [];

    public int PathIndex { get; set; }

    public bool IsMoving => PathIndex < Path.Count;

    /// <summary>A short thought shown in a bubble until <see cref="ThoughtUntil"/>.</summary>
    public string? Thought { get; private set; }

    public long ThoughtUntil { get; private set; }

    /// <summary>Whether the thought is good news (shown green) or bad (red); null for neutral.</summary>
    public bool? ThoughtPositive { get; private set; }

    public CustomerMind? Customer { get; set; }

    public StaffMind? Staff { get; set; }

    public void Think(string thought, long untilTick, bool? positive = null)
    {
        Thought = thought;
        ThoughtUntil = untilTick;
        ThoughtPositive = positive;
    }

    public void SetPath(List<TileCoord> path)
    {
        Path.Clear();
        Path.AddRange(path);

        // Skip the tile we're already standing on.
        PathIndex = Path.Count > 0 && TileCoord.FromWorld(Position) == Path[0] ? 1 : 0;
    }

    public void StopMoving()
    {
        Path.Clear();
        PathIndex = 0;
    }

    /// <summary>Moves along the path by up to <paramref name="distance"/> meters. Returns true when the path is done.</summary>
    public bool Advance(double distance)
    {
        while (distance > 0 && PathIndex < Path.Count)
        {
            var target = Path[PathIndex].Center;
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

        return PathIndex >= Path.Count;
    }
}
