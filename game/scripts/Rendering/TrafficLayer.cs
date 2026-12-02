using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Core;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Cars driving past on the road, for life (ported from the Gemini Edition's ambient traffic). Purely
/// decoration: the sim doesn't know they exist. They move with the game speed and stop when it's paused.
/// Right-hand traffic: eastbound in the lane nearer the viewer (south), westbound in the far lane.
/// </summary>
public partial class TrafficLayer : Node2D, ISessionView
{
    private const int CarCount = 6;

    private sealed class PassingCar
    {
        public float X;
        public float LaneY;
        public float Speed;
        public bool East;
        public Color Paint;
        public float Length;
        public float Width;
        public string Body = "sedan";
    }

    private readonly List<PassingCar> _cars = [];
    private readonly Random _random = new(1985);
    private GameSession? _session;
    private float _mapWidth;

    public void Bind(GameSession session)
    {
        _session = session;
        session.SimulationReplaced += Spawn;
        Spawn();
    }

    private void Spawn()
    {
        _cars.Clear();
        var session = _session!;
        var ground = session.Sim.World.Ground;
        if (WorldView.RoadBand(ground, session) is not var (top, bottom) || bottom - top < 2)
        {
            return;
        }

        _mapWidth = ground.Width;
        var paints = session.Content.PaintColors;
        var models = session.Content.CarModels;
        for (int i = 0; i < CarCount; i++)
        {
            bool east = i % 2 == 0;
            var model = models[_random.Next(models.Count)];
            _cars.Add(new PassingCar
            {
                X = (float)_random.NextDouble() * _mapWidth,
                LaneY = east ? bottom - 1.05f : top + 1.05f,
                Speed = 6.5f + (float)_random.NextDouble() * 3.5f,
                East = east,
                Paint = Color.FromHtml(paints[_random.Next(paints.Count)].Hex),
                Length = (float)model.LengthM,
                Width = (float)model.WidthM,
                Body = model.BodyType,
            });
        }
    }

    public override void _Process(double delta)
    {
        if (_session is null || _cars.Count == 0)
        {
            return;
        }

        // Faster game speeds hurry traffic along a little, without turning it into a blur.
        float pace = _session.Runner.Speed switch
        {
            GameSpeed.Paused => 0f,
            GameSpeed.Normal => 1f,
            GameSpeed.Fast => 1.4f,
            _ => 1.8f,
        };
        foreach (var car in _cars)
        {
            car.X += (car.East ? 1 : -1) * car.Speed * pace * (float)delta;
            if (car.East && car.X > _mapWidth + 6)
            {
                car.X = -6;
            }
            else if (!car.East && car.X < -6)
            {
                car.X = _mapWidth + 6;
            }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_session is null || _session.CurrentFloor != 0)
        {
            return;
        }

        float ppm = WorldProjection.PixelsPerMeter;
        foreach (var car in _cars)
        {
            var center = new Vector2(car.X * ppm, car.LaneY * ppm);
            CarArt.Draw(this, center, car.East ? MathF.PI / 2 : -MathF.PI / 2, car.Length * ppm, car.Width * ppm, car.Paint, car.Body, selected: false);
        }
    }
}
