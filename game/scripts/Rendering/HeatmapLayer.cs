using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// The visibility heatmap (V), ported from the Gemini Edition: every lot tile colored by how easily customers
/// would notice a car parked there (blue = hidden, amber = fair, green = best), rings showing how far each
/// light pole reaches, and each stall's score (drawn above the cars by <see cref="CarLayer"/>). Uses the sim's own <see cref="Simulation.VisibilityAt"/>, so
/// the map shows exactly what customers react to.
/// </summary>
public partial class HeatmapLayer : Node2D, ISessionView
{
    private static readonly Color Low = new(0.14f, 0.28f, 0.58f, 0.36f);
    private static readonly Color Mid = new(0.92f, 0.72f, 0.22f, 0.36f);
    private static readonly Color High = new(0.22f, 0.88f, 0.48f, 0.42f);
    private static readonly Color Ring = new(1f, 0.92f, 0.45f, 0.65f);
    private static readonly Color BadgeColor = new(0.08f, 0.11f, 0.16f, 0.82f);

    private GameSession? _session;
    private int _drawnRevision = -1;

    public void Bind(GameSession session)
    {
        _session = session;
        session.VisibilityMapToggled += QueueRedraw;
        session.FloorChanged += QueueRedraw;
        session.SimulationReplaced += QueueRedraw;
    }

    public override void _Process(double delta)
    {
        if (_session is { ShowVisibilityMap: true } && _session.CurrentFloorGrid.Revision != _drawnRevision)
        {
            QueueRedraw();
        }
    }

    public static Color HeatColor(double score)
    {
        float t = (float)Math.Clamp(score, 0, 1);
        return t < 0.5f ? Low.Lerp(Mid, t * 2) : Mid.Lerp(High, (t - 0.5f) * 2);
    }

    public override void _Draw()
    {
        if (_session is not { ShowVisibilityMap: true } session)
        {
            return;
        }

        var sim = session.Sim;
        var grid = session.CurrentFloorGrid;
        var projection = session.Projection;
        _drawnRevision = grid.Revision;

        // The formula's spread is 0.25 (back corner) to about 1 (lit showroom by the road); stretch it so the colors use the full range.
        foreach (var tile in sim.World.LotBounds.Tiles())
        {
            double score = sim.VisibilityAt(grid.Level, tile.Center, tile);
            DrawRect(projection.TileToCanvas(tile), HeatColor((score - 0.25) / 0.75));
        }

        float radius = (float)Simulation.LightPoleRadius * WorldProjection.PixelsPerMeter;
        foreach (var placed in grid.Objects)
        {
            if (placed.DefId == "light_pole")
            {
                var center = projection.ToCanvas(new WorldPos(placed.Footprint.X + 0.5, placed.Footprint.Y + 0.5));
                DrawArc(center, radius, 0, MathF.Tau, 64, Ring, 2f);
            }
        }
    }

    /// <summary>Each stall's score in a pill at its back line. Drawn by the car layer, so parked cars don't cover it.</summary>
    public static void DrawStallScores(CanvasItem canvas, GameSession session)
    {
        var font = ThemeDB.FallbackFont;
        foreach (var stall in session.CurrentFloorGrid.Stalls)
        {
            var rect = session.Projection.RectToCanvas(stall.Rect);
            var at = stall.Rotation switch
            {
                GridRotation.R180 => new Vector2(rect.GetCenter().X, rect.End.Y - 10),
                GridRotation.R90 => new Vector2(rect.End.X - 28, rect.GetCenter().Y),
                GridRotation.R270 => new Vector2(rect.Position.X + 28, rect.GetCenter().Y),
                _ => new Vector2(rect.GetCenter().X, rect.Position.Y + 10),
            };
            WorldView.DrawPill(canvas, font, at, $"Vis {session.Sim.StallVisibility(stall) * 100:0}", 10, BadgeColor, Colors.White);
        }
    }
}
