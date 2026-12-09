using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Core;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Road corridor traffic passing in front of the dealership. Both car density and passing fleet makeup
/// are driven live by <see cref="CitySystem.CurrentRoadTrafficPerHour"/> and local dealership market share.
/// Right-hand traffic: eastbound in the lane nearer the viewer (south), westbound in the far lane.
/// </summary>
public partial class TrafficLayer : Node2D, ISessionView
{
    private const int MaxPoolCars = 16;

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
        public bool Active = true;
    }

    private readonly List<PassingCar> _cars = [];
    private readonly Random _random = new(1985);
    private GameSession? _session;
    private float _mapWidth;
    private int _activeCount = 6;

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
        _activeCount = TargetActiveCars(session);
        // One speed per lane and even spacing across the full pool, so cars never drive through each other.
        float eastSpeed = 6.5f + (float)_random.NextDouble() * 3.5f;
        float westSpeed = 6.5f + (float)_random.NextDouble() * 3.5f;
        float spacing = (_mapWidth + 12) / (MaxPoolCars / 2f);
        for (int i = 0; i < MaxPoolCars; i++)
        {
            bool east = i % 2 == 0;
            var spec = PickVisualSpec(session);
            _cars.Add(new PassingCar
            {
                X = -6 + (i / 2) * spacing + (float)_random.NextDouble() * spacing * 0.4f,
                LaneY = east ? bottom - 1.05f : top + 1.05f,
                Speed = east ? eastSpeed : westSpeed,
                East = east,
                Paint = spec.Paint,
                Length = spec.Length,
                Width = spec.Width,
                Body = spec.Body,
                Active = i < _activeCount,
            });
        }
    }

    private (string Body, float Length, float Width, Color Paint) PickVisualSpec(GameSession session)
    {
        var paints = session.Content.PaintColors;
        var catalogModels = session.Sim.State.Catalog.Models;
        Color paint = Color.FromHtml(paints[_random.Next(paints.Count)].Hex);

        // Reflect local dealership fleet share on the road using recently sold models!
        double dealerShare = CitySystem.OverallDealershipFleetShare(session.Sim);
        var soldModels = session.Sim.Ledger.Disposals
            .Where(d => d.Kind == DealershipTycoon.Sim.Economy.DisposalKind.Retail && !string.IsNullOrEmpty(d.ModelId))
            .Select(d => d.ModelId)
            .ToList();
        if (soldModels.Count > 0 && _random.NextDouble() < dealerShare)
        {
            string soldModelId = soldModels[_random.Next(soldModels.Count)];
            if (session.Sim.State.Catalog.FindModel(soldModelId) is { } soldCatalog)
            {
                return (soldCatalog.BodyType, (float)soldCatalog.LengthM, (float)soldCatalog.WidthM, paint);
            }
            if (session.Content.CarModels.TryGet(soldModelId, out var soldFixed))
            {
                return (soldFixed.BodyType, (float)soldFixed.LengthM, (float)soldFixed.WidthM, paint);
            }
        }

        if (catalogModels.Count > 0)
        {
            var picked = catalogModels[_random.Next(catalogModels.Count)];
            return (picked.BodyType, (float)picked.LengthM, (float)picked.WidthM, paint);
        }

        var legacy = session.Content.CarModels[_random.Next(session.Content.CarModels.Count)];
        return (legacy.BodyType, (float)legacy.LengthM, (float)legacy.WidthM, paint);
    }

    private static int TargetActiveCars(GameSession session)
    {
        double vph = CitySystem.CurrentRoadTrafficPerHour(session.Sim);
        int target = (int)Math.Round(vph / 26.0);
        if (target % 2 != 0) target++;
        return Math.Clamp(target, 2, MaxPoolCars);
    }

    public override void _Process(double delta)
    {
        if (_session is null || _cars.Count == 0)
        {
            return;
        }

        _activeCount = TargetActiveCars(_session);

        // Faster game speeds hurry traffic along a little, without turning it into a blur.
        float pace = _session.Runner.Speed switch
        {
            GameSpeed.Paused => 0f,
            GameSpeed.Normal => 1f,
            GameSpeed.Fast => 1.4f,
            _ => 1.8f,
        };
        for (int i = 0; i < _cars.Count; i++)
        {
            var car = _cars[i];
            car.X += (car.East ? 1 : -1) * car.Speed * pace * (float)delta;
            // Wrap by the full loop length so spacing is kept.
            bool wrapped = false;
            if (car.East && car.X > _mapWidth + 6)
            {
                car.X -= _mapWidth + 12;
                wrapped = true;
            }
            else if (!car.East && car.X < -6)
            {
                car.X += _mapWidth + 12;
                wrapped = true;
            }

            if (wrapped)
            {
                car.Active = i < _activeCount;
                var spec = PickVisualSpec(_session);
                car.Body = spec.Body;
                car.Length = spec.Length;
                car.Width = spec.Width;
                car.Paint = spec.Paint;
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
            if (!car.Active)
            {
                continue;
            }

            var center = new Vector2(car.X * ppm, car.LaneY * ppm);
            CarArt.Draw(this, center, car.East ? MathF.PI / 2 : -MathF.PI / 2, car.Length * ppm, car.Width * ppm, car.Paint, car.Body, selected: false);
        }
    }
}
