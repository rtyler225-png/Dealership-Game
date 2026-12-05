namespace DealershipTycoon.Sim.Grid;

/// <summary>
/// The map of one store: a stack of floor grids of the same size. Stairs and elevators will link
/// floors later; the prototype allows one floor, but nothing here assumes there is only one.
/// </summary>
public sealed class World
{
    private readonly List<FloorGrid> _floors = [];

    public World(int width, int height, int maxFloors, TileRect lotBounds, TileCoord? vehicleEntry = null, TileCoord? vehicleExit = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFloors);
        Width = width;
        Height = height;
        MaxFloors = maxFloors;

        if (!Bounds.Contains(lotBounds))
        {
            throw new ArgumentOutOfRangeException(nameof(lotBounds), $"Lot {lotBounds} is outside the map {Bounds}.");
        }

        int defaultRoadY = Math.Min(height - 1, lotBounds.Bottom + 2);
        var entry = vehicleEntry ?? new TileCoord(0, defaultRoadY);
        var exit = vehicleExit ?? new TileCoord(width - 1, defaultRoadY);
        if (!Bounds.Contains(entry))
        {
            throw new ArgumentOutOfRangeException(nameof(vehicleEntry), $"Vehicle entry {entry} is outside the map {Bounds}.");
        }

        if (!Bounds.Contains(exit))
        {
            throw new ArgumentOutOfRangeException(nameof(vehicleExit), $"Vehicle exit {exit} is outside the map {Bounds}.");
        }

        LotBounds = lotBounds;
        VehicleEntry = entry;
        VehicleExit = exit;
        _floors.Add(new FloorGrid(0, width, height));
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>How many floors this map may have (set by the scenario).</summary>
    public int MaxFloors { get; }

    public TileRect Bounds => new(0, 0, Width, Height);

    /// <summary>The property the player owns and may build on. Everything outside is road, sidewalk or neighbors.</summary>
    public TileRect LotBounds { get; internal set; }

    /// <summary>Road node where vehicles enter the map.</summary>
    public TileCoord VehicleEntry { get; }

    /// <summary>Road node where sold/departing vehicles exit the map.</summary>
    public TileCoord VehicleExit { get; }

    public IReadOnlyList<FloorGrid> Floors => _floors;

    public FloorGrid Ground => _floors[0];

    public bool CanAddFloor => _floors.Count < MaxFloors;

    public ParkingStall? FindStall(int id)
    {
        foreach (var floor in _floors)
        {
            if (floor.FindStall(id) is { } stall)
            {
                return stall;
            }
        }

        return null;
    }

    public PlacedObject? FindObject(int id)
    {
        foreach (var floor in _floors)
        {
            if (floor.FindObject(id) is { } placed)
            {
                return placed;
            }
        }

        return null;
    }

    internal FloorGrid AddFloor()
    {
        if (!CanAddFloor)
        {
            throw new InvalidOperationException($"This map allows at most {MaxFloors} floor(s).");
        }

        var floor = new FloorGrid(_floors.Count, Width, Height);
        _floors.Add(floor);
        return floor;
    }
}
