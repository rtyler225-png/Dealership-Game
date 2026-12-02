using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Dusk, night and dawn (from the Gemini Edition): a blue tint over the map after 6:30 pm until 8 am, with a
/// warm glow under each light pole. It sits above the cars and below the people, so thought bubbles stay
/// readable. The glow matches <see cref="Simulation.LightPoleRadius"/>, the reach the sim uses for theft and visibility.
/// </summary>
public partial class NightLayer : Node2D, ISessionView
{
    private const float MaxDarkness = 0.34f;
    private static readonly Color Night = new(0.04f, 0.08f, 0.18f);
    private static readonly Color Glow = new(1f, 0.90f, 0.55f);
    private static readonly Color GlowCore = new(1f, 0.95f, 0.70f);

    private GameSession? _session;
    private float _drawnDarkness = -1;

    public void Bind(GameSession session) => _session = session;

    /// <summary>0 by day, up to <see cref="MaxDarkness"/> at night, fading over dusk and dawn.</summary>
    public static float Darkness(double hour) => hour switch
    {
        < 6.5 => MaxDarkness,
        < 8.0 => (float)((8.0 - hour) / 1.5) * MaxDarkness,
        < 18.5 => 0f,
        < 20.5 => (float)((hour - 18.5) / 2.0) * MaxDarkness,
        _ => MaxDarkness,
    };

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        float darkness = Darkness(_session.Sim.Clock.MinuteOfDay / 60.0);
        if (Math.Abs(darkness - _drawnDarkness) > 0.002f || darkness > 0)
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

        float darkness = Darkness(_session.Sim.Clock.MinuteOfDay / 60.0);
        _drawnDarkness = darkness;
        if (darkness <= 0.01f)
        {
            return;
        }

        var projection = _session.Projection;
        DrawRect(new Rect2(Vector2.Zero, projection.MapSize(_session.Sim.World)), Night with { A = darkness });

        float radius = (float)Simulation.LightPoleRadius * WorldProjection.PixelsPerMeter * 0.55f;
        foreach (var placed in _session.CurrentFloorGrid.Objects)
        {
            if (placed.DefId != "light_pole")
            {
                continue;
            }

            var center = projection.ToCanvas(new Sim.Grid.WorldPos(placed.Footprint.X + 0.5, placed.Footprint.Y + 0.5));
            DrawCircle(center, radius, Glow with { A = darkness * 0.45f });
            DrawCircle(center, radius * 0.5f, GlowCore with { A = darkness * 0.40f });
        }
    }
}
