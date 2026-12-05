using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Draws the floor being viewed: floor tiles, road markings, room tints and name pills, parking stalls,
/// objects, walls, doors and windows, the grid and the lot boundary. Read-only: it looks at sim state and
/// redraws only when the floor's revision changes. Colors come from <see cref="VisualTheme"/>; the drawing
/// style (pills, shaded objects, lamp and plant shapes, road lines) is ported from the Gemini Edition.
/// </summary>
public partial class WorldView : Node2D, ISessionView
{
    private static readonly Color PillColor = new(0.08f, 0.10f, 0.14f, 0.78f);
    private static readonly Color CurbLine = new(0.85f, 0.85f, 0.82f, 0.85f);
    private static readonly Color CenterLine = new(0.95f, 0.80f, 0.28f, 0.9f);
    private static readonly Color LampColor = new(0.95f, 0.90f, 0.55f, 0.95f);
    private static readonly Color ShowroomStallFill = new(0.95f, 0.82f, 0.35f, 0.14f);

    private GameSession? _session;
    private Color[] _colorByHandle = [];
    private int _drawnRevision = -1;
    private FloorGrid? _drawnFloor;
    private TileRect _drawnLot;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildPalette();
        session.FloorChanged += Invalidate;
        session.SimulationReplaced += Invalidate;
        session.GridToggled += Invalidate;
        session.ModeChanged += Invalidate; // the grid shows only in Build mode
        Invalidate();
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        var floor = _session.CurrentFloorGrid;
        if (floor != _drawnFloor || floor.Revision != _drawnRevision || _session.Sim.World.LotBounds != _drawnLot)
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
        _drawnLot = _session.Sim.World.LotBounds;

        DrawTiles(floor);
        DrawRoadMarkings(floor);
        if (_session.ShowGrid && _session.Mode == InteractionMode.Build)
        {
            DrawGrid(floor, projection);
        }

        DrawRoomTints(floor, projection);
        DrawStalls(floor, projection);
        DrawObjects(floor, projection);
        DrawEdges(floor, projection);
        DrawRoomLabels(floor, projection);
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

    /// <summary>A curb line along the top of the road and a dashed yellow center line between the lanes.</summary>
    private void DrawRoadMarkings(FloorGrid floor)
    {
        if (RoadBand(floor) is not var (top, bottom))
        {
            return;
        }

        float size = WorldProjection.PixelsPerMeter;
        float width = floor.Width * size;
        float roadTop = top * size;
        float center = (top + bottom) / 2f * size;
        DrawLine(new Vector2(0, roadTop), new Vector2(width, roadTop), CurbLine, 2.5f);
        for (float x = 8f; x < width; x += 48f)
        {
            DrawLine(new Vector2(x, center), new Vector2(MathF.Min(x + 24f, width), center), CenterLine, 2.5f);
        }
    }

    /// <summary>The rows (top inclusive, bottom exclusive) that are road all the way across, if any.</summary>
    public static (int Top, int Bottom)? RoadBand(FloorGrid floor, GameSession session)
    {
        if (!session.Content.FloorTypes.Contains("road"))
        {
            return null;
        }

        var road = session.Content.FloorHandle("road");
        int top = -1, bottom = -1;
        for (int y = 0; y < floor.Height; y++)
        {
            bool all = true;
            for (int x = 0; x < floor.Width && all; x++)
            {
                all = floor.GetFloor(new TileCoord(x, y)) == road;
            }

            if (all)
            {
                top = top < 0 ? y : top;
                bottom = y + 1;
            }
            else if (top >= 0)
            {
                break;
            }
        }

        return top < 0 ? null : (top, bottom);
    }

    private (int Top, int Bottom)? RoadBand(FloorGrid floor) => RoadBand(floor, _session!);

    private void DrawRoomTints(FloorGrid floor, WorldProjection projection)
    {
        foreach (var room in _session!.Sim.RoomsOn(floor.Level).Rooms)
        {
            var tint = _session.Theme.RoomTint(room.TypeId);
            foreach (var tile in room.Tiles)
            {
                DrawRect(projection.TileToCanvas(tile), tint);
            }
        }
    }

    /// <summary>Room names in a dark pill at the room's middle, drawn last so walls and objects don't cover them.</summary>
    private void DrawRoomLabels(FloorGrid floor, WorldProjection projection)
    {
        var font = ThemeDB.FallbackFont;
        foreach (var room in _session!.Sim.RoomsOn(floor.Level).Rooms)
        {
            if (room.TypeId is not { } typeId || !_session.Content.Rooms.TryGet(typeId, out var def))
            {
                continue;
            }

            double sx = 0;
            foreach (var tile in room.Tiles) sx += tile.X + 0.5;

            // Near the top, centred. A room that isn't a rectangle may not reach there, so take the first row that does.
            double middle = sx / room.Tiles.Count;
            var inside = room.Tiles.Where(t => t.X == (int)middle).Select(t => t.Y).DefaultIfEmpty(room.Bounds.Y);
            var center = projection.ToCanvas(new WorldPos(middle, inside.Min() + 0.75));
            DrawPill(font, center, def.Name, 12, PillColor, Colors.White);
        }
    }

    private void DrawStalls(FloorGrid floor, WorldProjection projection)
    {
        var rooms = _session!.Sim.RoomsOn(floor.Level);
        var theme = _session.Theme;
        foreach (var stall in floor.Stalls)
        {
            bool showroom = rooms.RoomAt(new TileCoord(stall.Rect.X, stall.Rect.Y))?.TypeId == "showroom";
            var r = projection.RectToCanvas(stall.Rect).Grow(-2);
            if (showroom)
            {
                DrawRect(r, ShowroomStallFill);
            }

            var use = UI.SpaceUse.Of(stall.Role);
            if (use is { } marked)
            {
                DrawRect(r, new Color(marked.Color, 0.30f));
                DrawPill(ThemeDB.FallbackFont, r.GetCenter(), marked.Tag, 11, new Color(marked.Color, 0.92f), Colors.White);
            }

            // Painted lines on the two long sides and the back; the open end faces the aisle.
            var color = use?.Color ?? (showroom ? theme.ShowroomStallLine : theme.StallLine);
            var (back, sideA, sideB) = StallLines(r, stall.Rotation);
            DrawLine(back.A, back.B, color, 2f);
            DrawLine(sideA.A, sideA.B, color, 2f);
            DrawLine(sideB.A, sideB.B, color, 2f);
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
        float tile = WorldProjection.PixelsPerMeter;
        foreach (var placed in floor.Objects)
        {
            if (!_session!.Content.Objects.TryGet(placed.DefId, out var def))
            {
                continue;
            }

            var rect = projection.RectToCanvas(placed.Footprint).Grow(-2);
            var fill = _session.Theme.Object(def);
            switch (def.Id)
            {
                case "light_pole":
                {
                    var c = rect.GetCenter();
                    DrawCircle(c + new Vector2(1.5f, 2f), tile * 0.35f, new Color(0, 0, 0, 0.28f));
                    DrawCircle(c, tile * 0.35f, LampColor);
                    DrawArc(c, tile * 0.35f, 0, MathF.Tau, 16, Colors.DimGray, 2f);
                    continue;
                }

                case "potted_plant":
                {
                    var c = rect.GetCenter();
                    DrawCircle(c, tile * 0.36f, new Color(0.24f, 0.58f, 0.30f));
                    DrawCircle(c, tile * 0.20f, new Color(0.36f, 0.72f, 0.38f));
                    continue;
                }

                case "vehicle_lift":
                {
                    // Two posts with the bay between them.
                    DrawRect(rect, new Color(0.75f, 0.35f, 0.18f, 0.25f));
                    bool alongY = rect.Size.Y >= rect.Size.X;
                    var postA = alongY
                        ? new Rect2(rect.Position.X + 4, rect.Position.Y + 6, 10, rect.Size.Y - 12)
                        : new Rect2(rect.Position.X + 6, rect.Position.Y + 4, rect.Size.X - 12, 10);
                    var postB = alongY
                        ? new Rect2(rect.End.X - 14, rect.Position.Y + 6, 10, rect.Size.Y - 12)
                        : new Rect2(rect.Position.X + 6, rect.End.Y - 14, rect.Size.X - 12, 10);
                    DrawRect(postA, fill);
                    DrawRect(postB, fill);
                    DrawRect(rect, fill.Darkened(0.3f), filled: false, width: 1.5f);
                    continue;
                }
            }

            DrawRect(rect, fill);
            DrawRect(rect, fill.Darkened(0.35f), filled: false, width: 1.5f);
            string tag = _session.Theme.ObjectTag(def);
            if (tag.Length > 0 && rect.Size.X >= 26f)
            {
                const int fontSize = 9;
                var textColor = fill.Luminance > 0.6f ? new Color(0.1f, 0.12f, 0.16f) : Colors.White;
                var size = font.GetStringSize(tag, HorizontalAlignment.Left, -1, fontSize);
                var at = new Vector2(rect.GetCenter().X - MathF.Min(size.X, rect.Size.X - 4) / 2, rect.GetCenter().Y + 3.5f);
                DrawString(font, at, tag, HorizontalAlignment.Left, (int)rect.Size.X - 4, fontSize, textColor);
            }
        }
    }

    private void DrawEdges(FloorGrid floor, WorldProjection projection)
    {
        var theme = _session!.Theme;
        foreach (var (edge, kind) in floor.BuiltEdges())
        {
            var a = projection.ToCanvas(new WorldPos(edge.X, edge.Y));
            var b = edge.Axis == EdgeAxis.Horizontal
                ? projection.ToCanvas(new WorldPos(edge.X + 1, edge.Y))
                : projection.ToCanvas(new WorldPos(edge.X, edge.Y + 1));

            // Extend a little so wall corners join cleanly.
            var along = (b - a).Normalized() * 2.75f;
            DrawLine(a - along, b + along, theme.Wall, 5.5f);
            switch (kind)
            {
                case EdgeKind.Door:
                    DrawLine(a.Lerp(b, 0.16f), a.Lerp(b, 0.84f), theme.Door, 6.5f);
                    break;
                case EdgeKind.Window:
                    DrawLine(a.Lerp(b, 0.12f), a.Lerp(b, 0.88f), theme.Window, 3.5f);
                    break;
            }
        }
    }

    private void DrawGrid(FloorGrid floor, WorldProjection projection)
    {
        var mapSize = projection.MapSize(_session!.Sim.World);
        float size = WorldProjection.PixelsPerMeter;
        var color = _session.Theme.GridLine;
        for (int x = 0; x <= floor.Width; x++)
        {
            DrawLine(new Vector2(x * size, 0), new Vector2(x * size, mapSize.Y), color, -1);
        }

        for (int y = 0; y <= floor.Height; y++)
        {
            DrawLine(new Vector2(0, y * size), new Vector2(mapSize.X, y * size), color, -1);
        }
    }

    private void DrawLotBoundary(Rect2 lot)
    {
        var color = _session!.Theme.LotBoundary;
        var a = lot.Position;
        var b = new Vector2(lot.End.X, lot.Position.Y);
        var c = lot.End;
        var d = new Vector2(lot.Position.X, lot.End.Y);
        const float width = 2f;
        const float dash = 8f;
        DrawDashedLine(a, b, color, width, dash);
        DrawDashedLine(b, c, color, width, dash);
        DrawDashedLine(c, d, color, width, dash);
        DrawDashedLine(d, a, color, width, dash);
    }

    /// <summary>Text in a rounded dark pill centered on a point. Shared look for labels and price tags.</summary>
    public static void DrawPill(CanvasItem canvas, Font font, Vector2 center, string text, int fontSize, Color background, Color textColor)
    {
        var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize);
        var rect = new Rect2(center.X - size.X / 2 - 6, center.Y - fontSize * 0.5f - 4, size.X + 12, fontSize + 8);
        var box = new StyleBoxFlat { BgColor = background };
        box.SetCornerRadiusAll((int)(rect.Size.Y / 2));
        canvas.DrawStyleBox(box, rect);
        canvas.DrawString(font, new Vector2(center.X - size.X / 2, center.Y + fontSize * 0.36f), text, HorizontalAlignment.Left, -1, fontSize, textColor);
    }

    private void DrawPill(Font font, Vector2 center, string text, int fontSize, Color background, Color textColor) =>
        DrawPill(this, font, center, text, fontSize, background, textColor);

    private void BuildPalette()
    {
        var content = _session!.Content;
        _colorByHandle = new Color[content.FloorTypes.Count + 1];
        _colorByHandle[0] = Colors.Transparent;
        for (int i = 0; i < content.FloorTypes.Count; i++)
        {
            _colorByHandle[i + 1] = _session.Theme.Floor(content.FloorTypes[i]);
        }
    }

    private void Invalidate()
    {
        _drawnRevision = -1;
        QueueRedraw();
    }
}
