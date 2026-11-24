using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Draws the floor tiles of the floor being viewed, plus the grid and the lot boundary. Read-only:
/// it looks at sim state and redraws only when the floor's revision changes.
/// Placeholder art: flat colors from each floor type's placeholderColor.
/// </summary>
public partial class WorldView : Node2D, ISessionView
{
    private static readonly Color GridColor = new(0, 0, 0, 0.12f);
    private static readonly Color LotBoundaryColor = new(1f, 0.85f, 0.35f, 0.9f);

    private GameSession? _session;
    private Color[] _colorByHandle = [];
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
        var floorTypes = _session!.Content.FloorTypes;
        _colorByHandle = new Color[floorTypes.Count + 1];
        _colorByHandle[0] = Colors.Transparent;
        for (int i = 0; i < floorTypes.Count; i++)
        {
            _colorByHandle[i + 1] = Color.FromHtml(floorTypes[i].PlaceholderColor);
        }
    }

    private void Invalidate()
    {
        _drawnRevision = -1;
        QueueRedraw();
    }
}
