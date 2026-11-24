using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Building;

/// <summary>An enclosed area. <see cref="TypeId"/> is the recognized room type, or null for a plain room.</summary>
public sealed record Room(int Index, string? TypeId, IReadOnlyList<TileCoord> Tiles, TileRect Bounds)
{
    public WorldPos Center => new(Bounds.X + Bounds.Width / 2.0, Bounds.Y + Bounds.Height / 2.0);
}

/// <summary>
/// Which tiles are indoors and what each room is. A room is any area fully closed off by walls, doors
/// and windows (an area that reaches the map edge is outdoors). Its type comes from the objects inside,
/// following rooms.json. Derived from the grid, never saved; rebuilt whenever the floor changes.
/// </summary>
public sealed class RoomMap
{
    private readonly int[] _roomAt;
    private readonly int _width;

    private RoomMap(int width, int height, int revision)
    {
        _width = width;
        _roomAt = new int[width * height];
        Array.Fill(_roomAt, -1);
        Revision = revision;
    }

    /// <summary>The floor revision this map was built from.</summary>
    public int Revision { get; }

    public IReadOnlyList<Room> Rooms { get; private set; } = [];

    public bool IsIndoor(TileCoord tile) => RoomIndexAt(tile) >= 0;

    public Room? RoomAt(TileCoord tile)
    {
        int index = RoomIndexAt(tile);
        return index >= 0 ? Rooms[index] : null;
    }

    public IEnumerable<Room> RoomsOfType(string typeId) => Rooms.Where(r => r.TypeId == typeId);

    private int RoomIndexAt(TileCoord tile)
    {
        if (tile.X < 0 || tile.Y < 0 || tile.X >= _width || tile.Y * _width + tile.X >= _roomAt.Length)
        {
            return -1;
        }

        return _roomAt[tile.Y * _width + tile.X];
    }

    public static RoomMap Build(FloorGrid grid, ContentDatabase content)
    {
        var map = new RoomMap(grid.Width, grid.Height, grid.Revision);
        var visited = new bool[grid.Width * grid.Height];
        var rooms = new List<Room>();
        var queue = new Queue<TileCoord>();
        var region = new List<TileCoord>();

        for (int y = 0; y < grid.Height; y++)
        {
            for (int x = 0; x < grid.Width; x++)
            {
                if (visited[y * grid.Width + x])
                {
                    continue;
                }

                region.Clear();
                bool touchesEdge = false;
                queue.Enqueue(new TileCoord(x, y));
                visited[y * grid.Width + x] = true;
                while (queue.Count > 0)
                {
                    var tile = queue.Dequeue();
                    region.Add(tile);
                    if (tile.X == 0 || tile.Y == 0 || tile.X == grid.Width - 1 || tile.Y == grid.Height - 1)
                    {
                        touchesEdge = true;
                    }

                    for (int d = 0; d < 4; d++)
                    {
                        var dir = (Direction)d;
                        var next = tile.Neighbor(dir);
                        if (!grid.InBounds(next) || visited[next.Y * grid.Width + next.X] || grid.EdgeBetween(tile, dir) != EdgeKind.None)
                        {
                            continue;
                        }

                        visited[next.Y * grid.Width + next.X] = true;
                        queue.Enqueue(next);
                    }
                }

                if (touchesEdge)
                {
                    continue;
                }

                int index = rooms.Count;
                foreach (var tile in region)
                {
                    map._roomAt[tile.Y * grid.Width + tile.X] = index;
                }

                int minX = region.Min(t => t.X), minY = region.Min(t => t.Y);
                int maxX = region.Max(t => t.X), maxY = region.Max(t => t.Y);
                var bounds = new TileRect(minX, minY, maxX - minX + 1, maxY - minY + 1);
                rooms.Add(new Room(index, null, region.ToList(), bounds));
            }
        }

        // Classify each room by the tags of the objects inside it.
        var tagCounts = new Dictionary<string, int>[rooms.Count];
        for (int i = 0; i < rooms.Count; i++)
        {
            tagCounts[i] = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        foreach (var placed in grid.Objects)
        {
            var origin = new TileCoord(placed.Footprint.X, placed.Footprint.Y);
            int roomIndex = map._roomAt[origin.Y * grid.Width + origin.X];
            if (roomIndex < 0 || !content.Objects.TryGet(placed.DefId, out var def))
            {
                continue;
            }

            foreach (string tag in def.Tags)
            {
                tagCounts[roomIndex][tag] = tagCounts[roomIndex].GetValueOrDefault(tag) + 1;
            }
        }

        var byPriority = content.Rooms.OrderByDescending(r => r.Priority).ToList();
        for (int i = 0; i < rooms.Count; i++)
        {
            var counts = tagCounts[i];
            var match = byPriority.FirstOrDefault(def => def.Requires.All(req => counts.GetValueOrDefault(req.Tag) >= req.Count));
            if (match is not null)
            {
                rooms[i] = rooms[i] with { TypeId = match.Id };
            }
        }

        map.Rooms = rooms;
        return map;
    }
}
