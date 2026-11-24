using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Draws the floor being viewed: floor tiles, room tints and names, parking stalls, objects, walls,
/// doors and windows, the grid and the lot boundary. Read-only: it looks at sim state and redraws only
/// when the floor's revision changes. Placeholder art: flat colors from the data files.
/// </summary>
public partial class WorldView : Node2D, ISessionView
{
    private static readonly Color GridColor = new(0, 0, 0, 0.10f);
    private static readonly Color LotBoundaryColor = new(1f, 0.85f, 0.35f, 0.9f);
    private static readonly Color RoomTint = new(1f, 1f, 1f, 0.06f);
    private static readonly Color RoomLabel = new(1f, 1f, 1f, 0.9f);
    private static readonly Color RoomLabelOutline = new(0f, 0f, 0f, 0.6f);
    private static readonly Color StallLine = new(0.97f, 0.97f, 0.92f, 0.9f);
    private static readonly Color WallColor = new(0.16f, 0.15f, 0.14f);
    private static readonly Color DoorColor = new(0.62f, 0.42f, 0.22f);
    private static readonly Color WindowColor = new(0.62f, 0.82f, 0.95f);
    private static readonly Color ObjectOutline = new(0, 0, 0, 0.45f);

    private GameSession? _session;
    private Color[] _colorByHandle = [];
    private readonly Dictionary<string, Color> _objectColors = [];
    private int _drawnRevision = -1;
    private FloorGrid? _drawnFloor;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildPalette();
        session.FloorChanged += Invalidate;
        session.SimulationReplaced += Invalidate;
        session.GridToggled += Invalidate;
        Invalidate();
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        var floor = _session.CurrentFloorGrid;
        if (floor != _drawnFloor || floor.Revision != _drawnRevision)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (_session is null)
        {
            return;
        }

        var floor = _session.CurrentFloorGrid;
        var projection = _session.Projection;
        _drawnFloor = floor;
        _drawnRevision = floor.Revision;

        DrawTiles(floor);
        DrawRooms(floor, projection);
        DrawStalls(floor, projection);
        DrawObjects(floor, projection);
        DrawEdges(floor, projection);

        if (_session.ShowGrid)
        {
            DrawGrid(floor, projection);
        }

        DrawLotBoundary(projection.RectToCanvas(_session.Sim.World.LotBounds));
    }

    /// <summary>Draws each row as runs of same-colored tiles, so a uniform area costs one rectangle.</summary>
    private void DrawTiles(FloorGrid floor)
    {
        var tiles = floor.Tiles;
        float size = WorldProjection.PixelsPerMeter;
        for (int y = 0; y < floor.Height; y++)
        {
            int rowStart = y * floor.Width;
            int runStart = 0;
            for (int x = 1; x <= floor.Width; x++)
            {
                bool runEnds = x == floor.Width || tiles[rowStart + x] != tiles[rowStart + runStart];
                if (!runEnds)
                {
                    continue;
                }

                var handle = tiles[rowStart + runStart];
                if (!handle.IsNone)
                {
                    DrawRect(new Rect2(runStart * size, y * size, (x - runStart) * size, size), _colorByHandle[handle.Value]);
                }

                runStart = x;
            }
        }
    }

    private void DrawRooms(FloorGrid floor, WorldProjection projection)
    {
        var rooms = _session!.Sim.RoomsOn(floor.Level);
        var font = ThemeDB.FallbackFont;
        foreach (var room in rooms.Rooms)
        {
            foreach (var tile in room.Tiles)
            {
                DrawRect(projection.TileToCanvas(tile), RoomTint);
            }

            string name = room.TypeId is { } typeId && _session.Content.Rooms.TryGet(typeId, out var def) ? def.Name : "Room";
            var center = projection.ToCanvas(new WorldPos(room.Bounds.X + room.Bounds.Width / 2.0, room.Bounds.Y + 0.9));
            const int fontSize = 18;
            float width = font.GetStringSize(name, HorizontalAlignment.Left, -1, fontSize).X;
            var at = center - new Vector2(width / 2, 0);
            DrawStringOutline(font, at, name, HorizontalAlignment.Left, -1, fontSize, 4, RoomLabelOutline);
            DrawString(font, at, name, HorizontalAlignment.Left, -1, fontSize, RoomLabel);
        }
    }

    private void DrawStalls(FloorGrid floor, WorldProjection projection)
    {
        foreach (var stall in floor.Stalls)
        {
            var r = projection.RectToCanvas(stall.Rect).Grow(-2);
            // Painted lines on the two long sides and the back; the open end faces the aisle.
            var (back, sideA, sideB) = StallLines(r, stall.Rotation);
            DrawLine(back.A, back.B, StallLine, 2f);
            DrawLine(sideA.A, sideA.B, StallLine, 2f);
            DrawLine(sideB.A, sideB.B, StallLine, 2f);
        }
    }

    /// <summary>The car faces the back line (north at R0); the aisle side is left open.</summary>
    private static ((Vector2 A, Vector2 B) Back, (Vector2 A, Vector2 B) SideA, (Vector2 A, Vector2 B) SideB) StallLines(Rect2 r, GridRotation rotation)
    {
        var tl = r.Position;
        var tr = new Vector2(r.End.X, r.Position.Y);
        var bl = new Vector2(r.Position.X, r.End.Y);
        var br = r.End;
        return rotation switch
        {
            GridRotation.R0 => ((tl, tr), (tl, bl), (tr, br)),
            GridRotation.R90 => ((tr, br), (tl, tr), (bl, br)),
            GridRotation.R180 => ((bl, br), (tl, bl), (tr, br)),
            _ => ((tl, bl), (tl, tr), (bl, br)),
        };
    }

    private void DrawObjects(FloorGrid floor, WorldProjection projection)
    {
        var font = ThemeDB.FallbackFont;
        foreach (var placed in floor.Objects)
        {
            var rect = projection.RectToCanvas(placed.Footprint).Grow(-3);
            var color = _objectColors.GetValueOrDefault(placed.DefId, Colors.Magenta);
            DrawRect(rect, color);
            DrawRect(rect, ObjectOutline, filled: false, width: 1.5f);

            if (_session!.Content.Objects.TryGet(placed.DefId, out var def))
            {
                string label = Abbreviate(def.Name, placed.Footprint.Width);
                const int fontSize = 11;
                var size = font.GetStringSize(label, HorizontalAlignment.Left, -1, fontSize);
                var textColor = color.Luminance > 0.5f ? Colors.Black : Colors.White;
                DrawString(font, rect.GetCenter() + new Vector2(-size.X / 2, size.Y / 3), label, HorizontalAlignment.Left, -1, fontSize, textColor);
            }
        }
    }

    private static string Abbreviate(string name, int widthTiles)
    {
        if (widthTiles >= 3 || name.Length <= 5)
        {
            return name.Length <= widthTiles * 6 ? name : name[..(widthTiles * 6)];
        }

        var words = name.Split(' ');
        return words.Length > 1 ? string.Concat(words.Select(w => w[0])) : name[..Math.Min(name.Length, widthTiles * 4)];
    }

    private void DrawEdges(FloorGrid floor, WorldProjection projection)
    {
        foreach (var (edge, kind) in floor.BuiltEdges())
        {
            var a = projection.ToCanvas(new WorldPos(edge.X, edge.Y));
            var b = edge.Axis == EdgeAxis.Horizontal
                ? projection.ToCanvas(new WorldPos(edge.X + 1, edge.Y))
                : projection.ToCanvas(new WorldPos(edge.X, edge.Y + 1));

            // Extend a little so wall corners join cleanly.
            var along = (b - a).Normalized() * 3f;
            DrawLine(a - along, b + along, WallColor, 6f);
            switch (kind)
            {
                case EdgeKind.Door:
                    DrawLine(a + along * 1.5f, b - along * 1.5f, DoorColor, 6f);
                    break;
                case EdgeKind.Window:
                    DrawLine(a + along, b - along, WindowColor, 3f);
                    break;
            }
        }
    }

    private void DrawGrid(FloorGrid floor, WorldProjection projection)
    {
        var mapSize = projection.MapSize(_session!.Sim.World);
        float size = WorldProjection.PixelsPerMeter;
        for (int x = 0; x <= floor.Width; x++)
        {
            DrawLine(new Vector2(x * size, 0), new Vector2(x * size, mapSize.Y), GridColor, -1);
        }

        for (int y = 0; y <= floor.Height; y++)
        {
            DrawLine(new Vector2(0, y * size), new Vector2(mapSize.X, y * size), GridColor, -1);
        }
    }

    private void DrawLotBoundary(Rect2 lot)
    {
        var a = lot.Position;
        var b = new Vector2(lot.End.X, lot.Position.Y);
        var c = lot.End;
        var d = new Vector2(lot.Position.X, lot.End.Y);
        const float width = 2f;
        const float dash = 8f;
        DrawDashedLine(a, b, LotBoundaryColor, width, dash);
        DrawDashedLine(b, c, LotBoundaryColor, width, dash);
        DrawDashedLine(c, d, LotBoundaryColor, width, dash);
        DrawDashedLine(d, a, LotBoundaryColor, width, dash);
    }

    private void BuildPalette()
    {
        var content = _session!.Content;
        _colorByHandle = new Color[content.FloorTypes.Count + 1];
        _colorByHandle[0] = Colors.Transparent;
        for (int i = 0; i < content.FloorTypes.Count; i++)
        {
            _colorByHandle[i + 1] = Color.FromHtml(content.FloorTypes[i].PlaceholderColor);
        }

        _objectColors.Clear();
        foreach (var def in content.Objects)
        {
            _objectColors[def.Id] = Color.FromHtml(def.PlaceholderColor);
        }
    }

    private void Invalidate()
    {
        _drawnRevision = -1;
        QueueRedraw();
    }
}
