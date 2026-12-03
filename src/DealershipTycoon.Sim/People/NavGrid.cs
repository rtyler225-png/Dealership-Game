using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.People;

/// <summary>What a path is for: people walk almost anywhere; cars need pavement and no walls.</summary>
public enum NavMode
{
    Walk,
    Drive,
}

/// <summary>
/// Walkable and drivable tiles of one floor, with A* pathfinding. Derived from the floor grid and rebuilt
/// when it changes. People can't cross walls or windows (doors are fine) or walk through objects; cars
/// also need a paved or indoor floor.
/// </summary>
public sealed class NavGrid
{
    private const double Diagonal = 1.41421356;
    private readonly FloorGrid _grid;
    private readonly bool[] _walkable;
    private readonly bool[] _drivable;

    private NavGrid(FloorGrid grid)
    {
        _grid = grid;
        Revision = grid.Revision;
        _walkable = new bool[grid.Width * grid.Height];
        _drivable = new bool[grid.Width * grid.Height];
    }

    public int Revision { get; }

    public static NavGrid Build(FloorGrid grid, ContentDatabase content)
    {
        var nav = new NavGrid(grid);
        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                var tile = new TileCoord(x, y);
                var floor = content.FloorType(grid.GetFloor(tile));
                bool open = floor is not null && grid.ObjectIdAt(tile) == 0;
                nav._walkable[y * grid.Width + x] = open;
                nav._drivable[y * grid.Width + x] = open && floor!.Layer != FloorLayer.Terrain;
            }
        }

        return nav;
    }

    public bool IsWalkable(TileCoord tile) => _grid.InBounds(tile) && _walkable[tile.Y * _grid.Width + tile.X];

    public bool IsDrivable(TileCoord tile) => _grid.InBounds(tile) && _drivable[tile.Y * _grid.Width + tile.X];

    public bool IsOpen(TileCoord tile, NavMode mode) => mode == NavMode.Walk ? IsWalkable(tile) : IsDrivable(tile);

    /// <summary>True if one step from <paramref name="from"/> in <paramref name="dir"/> is allowed.</summary>
    public bool CanStep(TileCoord from, Direction dir, NavMode mode) =>
        CanStepCore(from, dir, mode, avoidOccupiedStalls: false, startStallId: 0, goalStallId: 0);

    private bool CanStepCore(TileCoord from, Direction dir, NavMode mode, bool avoidOccupiedStalls, int startStallId, int goalStallId)
    {
        var to = from.Neighbor(dir);
        if (!IsOpen(to, mode))
        {
            return false;
        }

        if (avoidOccupiedStalls && mode == NavMode.Drive)
        {
            int stallId = _grid.StallIdAt(to);
            if (stallId != 0 && stallId != startStallId && stallId != goalStallId
                && _grid.FindStall(stallId) is { IsFree: false })
            {
                return false;
            }
        }

        var edge = _grid.EdgeBetween(from, dir);
        return edge is EdgeKind.None or EdgeKind.Door;
    }

    private static readonly (int Dx, int Dy, Direction A, Direction B)[] Diagonals =
    [
        (1, -1, Direction.North, Direction.East),
        (1, 1, Direction.South, Direction.East),
        (-1, 1, Direction.South, Direction.West),
        (-1, -1, Direction.North, Direction.West),
    ];

    /// <summary>
    /// The shortest path of tiles from <paramref name="start"/> to <paramref name="goal"/> (both included),
    /// or null if there is none. The start tile itself doesn't need to be open, so someone standing in a
    /// doorway or on a just-built object can always walk out. For <see cref="NavMode.Drive"/>, occupied or
    /// reserved stalls are avoided unless no open aisle exists.
    /// </summary>
    public List<TileCoord>? FindPath(TileCoord start, TileCoord goal, NavMode mode, int maxExpanded = 20_000)
    {
        if (mode == NavMode.Drive)
        {
            return FindPathCore(start, goal, mode, maxExpanded, avoidOccupiedStalls: true)
                   ?? FindPathCore(start, goal, mode, maxExpanded, avoidOccupiedStalls: false);
        }

        return FindPathCore(start, goal, mode, maxExpanded, avoidOccupiedStalls: false);
    }

    private List<TileCoord>? FindPathCore(TileCoord start, TileCoord goal, NavMode mode, int maxExpanded, bool avoidOccupiedStalls)
    {
        if (!_grid.InBounds(start) || !IsOpen(goal, mode))
        {
            return null;
        }

        if (start == goal)
        {
            return [start];
        }

        int startStallId = _grid.StallIdAt(start);
        int goalStallId = _grid.StallIdAt(goal);
        int width = _grid.Width;
        var cost = new Dictionary<int, double> { [Key(start)] = 0 };
        var cameFrom = new Dictionary<int, int>();
        var open = new PriorityQueue<TileCoord, double>();
        open.Enqueue(start, Heuristic(start, goal));
        int expanded = 0;

        while (open.TryDequeue(out var current, out _))
        {
            if (current == goal)
            {
                return Rebuild(cameFrom, current, width);
            }

            if (++expanded > maxExpanded)
            {
                return null;
            }

            double baseCost = cost[Key(current)];
            for (int d = 0; d < 4; d++)
            {
                var dir = (Direction)d;
                if (CanStepCore(current, dir, mode, avoidOccupiedStalls, startStallId, goalStallId))
                {
                    Relax(current, current.Neighbor(dir), baseCost + 1);
                }
            }

            foreach (var (dx, dy, a, b) in Diagonals)
            {
                // Only cut a corner when both straight moves around it are open.
                if (CanStepCore(current, a, mode, avoidOccupiedStalls, startStallId, goalStallId)
                    && CanStepCore(current, b, mode, avoidOccupiedStalls, startStallId, goalStallId)
                    && CanStepCore(current.Neighbor(a), b, mode, avoidOccupiedStalls, startStallId, goalStallId)
                    && CanStepCore(current.Neighbor(b), a, mode, avoidOccupiedStalls, startStallId, goalStallId))
                {
                    Relax(current, current.Offset(dx, dy), baseCost + Diagonal);
                }
            }
        }

        return null;

        void Relax(TileCoord from, TileCoord to, double newCost)
        {
            int key = Key(to);
            if (cost.TryGetValue(key, out double old) && old <= newCost)
            {
                return;
            }

            cost[key] = newCost;
            cameFrom[key] = Key(from);
            open.Enqueue(to, newCost + Heuristic(to, goal));
        }

        int Key(TileCoord t) => t.Y * width + t.X;
    }

    /// <summary>The open tile nearest to <paramref name="near"/> among <paramref name="candidates"/>, by straight-line distance.</summary>
    public TileCoord? NearestOpen(IEnumerable<TileCoord> candidates, WorldPos near, NavMode mode) =>
        candidates.Where(t => IsOpen(t, mode))
            .Select(t => (TileCoord?)t)
            .OrderBy(t => t!.Value.Center.DistanceSquaredTo(near))
            .FirstOrDefault();

    private static double Heuristic(TileCoord a, TileCoord b)
    {
        int dx = Math.Abs(a.X - b.X), dy = Math.Abs(a.Y - b.Y);
        return Math.Max(dx, dy) + (Diagonal - 1) * Math.Min(dx, dy);
    }

    private static List<TileCoord> Rebuild(Dictionary<int, int> cameFrom, TileCoord end, int width)
    {
        var path = new List<TileCoord> { end };
        int key = end.Y * width + end.X;
        while (cameFrom.TryGetValue(key, out int previous))
        {
            key = previous;
            path.Add(new TileCoord(key % width, key / width));
        }

        path.Reverse();
        return path;
    }
}
