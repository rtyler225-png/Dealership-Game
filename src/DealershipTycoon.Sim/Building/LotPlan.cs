using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Building;

/// <summary>
/// A premade lot written down in lot coordinates (meters from its north-west corner) and turned into ordinary build
/// commands, so it follows the same rules as anything the player builds. Floors, rooms and doors come first, then
/// everything that stands on them.
/// </summary>
internal sealed class LotPlan(TileRect lot)
{
    private readonly List<ISimCommand> _structure = [];
    private readonly List<ISimCommand> _contents = [];
    private readonly List<(TileCoord Origin, StallRole Role)> _marked = [];

    public int Width => lot.Width;

    public int Height => lot.Height;

    public IReadOnlyList<ISimCommand> Commands() => [.. _structure, .. _contents];

    /// <summary>Which of the spaces just built are for something other than sales.</summary>
    public IEnumerable<(StallRole Role, List<int> StallIds)> Marked(FloorGrid grid) =>
        _marked.GroupBy(m => m.Role).Select(g => (g.Key, g.Select(m => grid.StallAt(m.Origin)!.Id).ToList()));

    private TileCoord At(int x, int y) => new(lot.X + x, lot.Y + y);

    private TileRect Area(int x, int y, int width, int height) => new(lot.X + x, lot.Y + y, width, height);

    public void Paint(int x, int y, int width, int height, string floor) =>
        _structure.Add(new PaintFloorCommand(0, Area(x, y, width, height), floor));

    public void Object(string id, int x, int y) => _contents.Add(new PlaceObjectCommand(0, id, At(x, y), GridRotation.R0));

    private void Room(int x, int y, int width, int height, string floor, Direction door) =>
        _structure.Add(new BuildRoomCommand(0, Area(x, y, width, height), floor, door));

    /// <summary>One more door in a wall that's already up.</summary>
    public void Door(int x, int y, Direction side) =>
        _structure.Add(new BuildEdgesCommand(0, [EdgeCoord.Of(At(x, y), side)], EdgeKind.Door));

    private void Stall(int x, int y, GridRotation rotation, StallRole role = StallRole.Display)
    {
        _contents.Add(new PlaceStallCommand(0, At(x, y), rotation));
        if (role != StallRole.Display) _marked.Add((At(x, y), role));
    }

    /// <summary>
    /// Spaces shoulder to shoulder, west to east. The only gaps are for light poles: one in the middle of every six
    /// spaces, which is as far as it reaches. A short last group has it in its middle, or just past its end when
    /// three spaces or fewer are left.
    /// </summary>
    public void Row(int x, int y, int count, GridRotation rotation, StallRole role = StallRole.Display)
    {
        for (int i = 0; i < count; i++)
        {
            int group = Math.Min(6, count - i / 6 * 6);
            if (group > 3 && i % 6 == (group + 1) / 2) Object("light_pole", x++, y + BuildRules.StallLength / 2);
            Stall(x, y, rotation, role);
            x += BuildRules.StallWidth;
        }

        if (count % 6 is 1 or 2 or 3) Object("light_pole", x, y + BuildRules.StallLength / 2);
    }

    /// <summary>Spaces lying east to west, stacked north to south, open to the west.</summary>
    public void Column(int x, int y, int count, StallRole role)
    {
        for (int i = 0; i < count; i++) Stall(x, y + BuildRules.StallWidth * i, GridRotation.R90, role);
    }

    public void Showroom(int x, int y, int width, int height, int[] stallColumns, int[] stallRows)
    {
        Room(x, y, width, height, "showroom_tile", Direction.South);
        int door = x + (width - 1) / 2, south = y + height - 1;
        _structure.Add(new BuildEdgesCommand(0, EdgeCoord.Between(new(lot.X + x + 1, lot.Y + south + 1), new(lot.X + door - 1, lot.Y + south + 1)), EdgeKind.Window));
        _structure.Add(new BuildEdgesCommand(0, EdgeCoord.Between(new(lot.X + door + 2, lot.Y + south + 1), new(lot.X + x + width - 1, lot.Y + south + 1)), EdgeKind.Window));
        Object("reception_desk", x + 1, y + 1);
        Object("waiting_sofa", x + 5, y + 1);
        Object("potted_plant", x + width - 2, y + 1);
        Object("potted_plant", door - 2, south + 1);
        Object("potted_plant", door + 2, south + 1);
        for (int row = 0; row < stallRows.Length; row++)
        {
            foreach (int column in stallColumns) Stall(column, stallRows[row], row == 0 ? GridRotation.R0 : GridRotation.R180);
        }
    }

    /// <summary>A hall from the front of the building to the back, with the staff rooms off one side and the showroom off the other.</summary>
    public void Corridor(int x, int y, int width, int height, int showroomDoorRow)
    {
        Room(x, y, width, height, "linoleum", Direction.South);
        Door(x + (width - 1) / 2, y, Direction.North);
        Door(x, showroomDoorRow, Direction.West);
    }

    public void Office(int x, int y, int width, int height, Direction door)
    {
        Room(x, y, width, height, "carpet", door);
        Object("desk", x + 2, y + 1);
        Object("chair", x + 2, y + 3);
        Object("chair", x + 4, y + 3);
        Object("filing_cabinet", x + width - 2, y + 1);
    }

    public void Break(int x, int y, int width, int height, Direction door)
    {
        Room(x, y, width, height, "linoleum", door);
        Object("break_table", x + 2, y + 1);
        Object("coffee_machine", x + width - 2, y + 1);
    }

    /// <summary>
    /// A one-person restroom. Built into a corner of a bigger room, it leaves that room L-shaped around it.
    /// </summary>
    public void Restroom(int x, int y, Direction door)
    {
        Room(x, y, 3, 3, "linoleum", door);
        Object("toilet", x + 1, y);
        Object("sink", x + 2, y);
    }

    /// <summary>Shelves in two columns along the walls, away from the door in the east wall.</summary>
    public void Parts(int x, int y, int width, int height, Direction door, int shelves)
    {
        Room(x, y, width, height, "shop_floor", door);
        int perColumn = (shelves + 1) / 2;
        for (int i = 0; i < shelves; i++)
        {
            int column = i < perColumn ? 1 : width - 3, row = i % perColumn;
            Object("parts_shelf", x + column, y + 1 + 2 * row);
        }
    }

    public void Bay(int x, int y, int width, int height, Direction door, bool equipped, int specialty)
    {
        Room(x, y, width, height, "shop_floor", door);
        Object("vehicle_lift", x + 1, y + 2);
        Object("toolbox", x + 1, y + height - 3);
        if (!equipped) return;
        Object("compression_tester", x + 5, y + height - 3);
        Object("timing_light", x + 6, y + height - 3);
        Object("exhaust_analyzer", x + 7, y + height - 3);
        Object("obd_scanner", x + 8, y + height - 3);
        if (specialty == 0) Object("paint_booth", x + 5, y + 2);
        if (specialty == 1) Object("tire_machine", x + 6, y + 3);
        if (specialty == 2) Object("alignment_rack", x + 6, y + 2);
    }
}
