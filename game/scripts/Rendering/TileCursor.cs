using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Works out which tile is under the mouse (screen point â†’ canvas â†’ world â†’ tile, never "which sprite
/// was clicked") and outlines it. Stores the result in <see cref="GameSession.HoveredTile"/> for other views.
/// </summary>
public partial class TileCursor : Node2D, ISessionView
{
    private static readonly Color PlayColor = new(1f, 1f, 1f, 0.8f);
    private static readonly Color BuildColor = new(1f, 0.6f, 0.15f, 0.95f);

    private GameSession? _session;
    private TileCoord? _drawn;

    public void Bind(GameSession session)
    {
        _session = session;
        session.ModeChanged += QueueRedraw;
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        TileCoord? hovered = null;
        if (GetViewport().GuiGetHoveredControl() is null)
        {
            var tile = _session.Projection.ToTile(GetGlobalMousePosition());
            if (_session.CurrentFloorGrid.InBounds(tile))
            {
                hovered = tile;
            }
        }

        _session.HoveredTile = hovered;
        if (hovered != _drawn)
        {
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        _drawn = _session?.HoveredTile;
        if (_drawn is not { } tile || _session is null)
        {
            return;
        }

        var color = _session.Mode == InteractionMode.Build ? BuildColor : PlayColor;
        DrawRect(_session.Projection.TileToCanvas(tile), color, filled: false, width: 2f);
    }
}
