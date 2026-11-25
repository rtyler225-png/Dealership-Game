using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Draws the cars on the map and handles Play mode clicks on them: click a car to open its card, drag it
/// onto another stall to move it. Picking goes tile → stall → car, never "which sprite was clicked".
/// Placeholder art: a tinted body with a dark windshield at the front; pickups show their bed.
/// </summary>
public partial class CarLayer : Node2D, ISessionView
{
    private static readonly Color Windshield = new(0.12f, 0.15f, 0.2f, 0.9f);
    private static readonly Color Outline = new(0, 0, 0, 0.55f);
    private static readonly Color SelectedOutline = new(1f, 0.85f, 0.3f);
    private static readonly Color TagColor = new(1f, 1f, 0.95f);
    private static readonly Color AgedTagColor = new(1f, 0.55f, 0.45f);
    private static readonly Color DropOk = new(0.35f, 0.9f, 0.45f, 0.35f);
    private static readonly Color DropBad = new(0.95f, 0.3f, 0.25f, 0.35f);

    private GameSession? _session;
    private readonly Dictionary<string, Color> _paint = [];
    private int _pressedCarId;
    private Vector2 _pressedAt;
    private bool _dragging;

    public void Bind(GameSession session)
    {
        _session = session;
        foreach (var paint in session.Content.PaintColors)
        {
            _paint[paint.Id] = Color.FromHtml(paint.Hex);
        }
    }

    public override void _Process(double delta)
    {
        // Cars move and prices change every tick; redrawing a few dozen rectangles is cheap.
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_session is null || _session.Mode != InteractionMode.Play)
        {
            return;
        }

        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            var canvas = GetCanvasTransform().AffineInverse() * button.Position;
            if (button.Pressed)
            {
                _pressedCarId = CarAt(canvas)?.Id ?? 0;
                _pressedAt = button.Position;
                _dragging = false;
                if (_pressedCarId == 0)
                {
                    _session.SelectCar(0);
                    return;
                }

                GetViewport().SetInputAsHandled();
            }
            else if (_pressedCarId != 0)
            {
                if (_dragging && StallAt(canvas) is { } stall)
                {
                    _session.Issue(new MoveCarCommand(_pressedCarId, stall.Id));
                }
                else if (!_dragging)
                {
                    _session.SelectCar(_pressedCarId);
                }

                _pressedCarId = 0;
                _dragging = false;
                GetViewport().SetInputAsHandled();
            }
        }
        else if (@event is InputEventMouseMotion motion && _pressedCarId != 0 && !_dragging)
        {
            _dragging = motion.Position.DistanceTo(_pressedAt) > 8;
        }
    }

    private Car? CarAt(Vector2 canvas)
    {
        var tile = _session!.Projection.ToTile(canvas);
        var grid = _session.CurrentFloorGrid;
        var stall = grid.StallAt(tile);
        return stall is { CarId: not 0 } ? _session.Sim.FindCar(stall.CarId) : null;
    }

    private ParkingStall? StallAt(Vector2 canvas) => _session!.CurrentFloorGrid.StallAt(_session.Projection.ToTile(canvas));

    public override void _Draw()
    {
        if (_session is null)
        {
            return;
        }

        var sim = _session.Sim;
        var content = _session.Content;
        float zoom = GetViewport().GetCamera2D()?.Zoom.X ?? 1f;
        int agedDays = content.Balance.Inventory.AgedCarDays;

        foreach (var car in sim.Cars.Values)
        {
            // Cars waiting off-site or out on a test drive aren't on the map.
            if (car.Status is CarStatus.AwaitingStall or CarStatus.OnTestDrive)
            {
                continue;
            }

            DrawCar(car, content, car.Id == _session.SelectedCarId);
        }

        // Sold cars driving off the lot are no longer in stock.
        foreach (var vehicle in sim.Vehicles)
        {
            if (sim.FindCar(vehicle.Car.Id) is null)
            {
                DrawCar(vehicle.Car, content, selected: false);
            }
        }

        // Price tags only when zoomed in enough to read them.
        if (zoom >= 1f)
        {
            var font = ThemeDB.FallbackFont;
            foreach (var car in sim.Cars.Values)
            {
                if (car.Status != CarStatus.OnStall)
                {
                    continue;
                }

                string text = UI.Ui.Money(car.StickerPrice);
                var pos = _session.Projection.ToCanvas(car.Position);
                const int size = 13;
                var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, size);
                var at = pos + new Vector2(-textSize.X / 2, textSize.Y / 3);
                var color = car.DaysInStock(sim.Today) >= agedDays ? AgedTagColor : TagColor;
                DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, size, 4, Colors.Black);
                DrawString(font, at, text, HorizontalAlignment.Left, -1, size, color);
            }
        }

        DrawDragPreview();
    }

    private void DrawCar(Car car, ContentDatabase content, bool selected)
    {
        var model = content.CarModels.Get(car.ModelId);
        float ppm = WorldProjection.PixelsPerMeter;
        float length = (float)model.LengthM * ppm;
        float width = (float)model.WidthM * ppm;
        var center = _session!.Projection.ToCanvas(car.Position);

        DrawSetTransform(center, (float)car.Heading, Vector2.One);

        // Local space: nose points to -Y.
        var body = new Rect2(-width / 2, -length / 2, width, length);
        var paint = _paint.GetValueOrDefault(car.PaintId, Colors.Gray);
        DrawRect(body, paint);

        // Windshield and rear window.
        DrawRect(new Rect2(-width / 2 + 3, -length / 2 + length * 0.2f, width - 6, length * 0.1f), Windshield);
        if (model.BodyType == "pickup")
        {
            // Open bed at the back.
            DrawRect(new Rect2(-width / 2 + 3, length * 0.08f, width - 6, length * 0.4f), paint.Darkened(0.35f));
        }
        else
        {
            float rearStart = model.BodyType == "hatchback" ? 0.28f : 0.2f;
            DrawRect(new Rect2(-width / 2 + 3, length * rearStart, width - 6, length * 0.08f), Windshield);
        }

        DrawRect(body, selected ? SelectedOutline : Outline, filled: false, width: selected ? 3f : 1.5f);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private void DrawDragPreview()
    {
        if (!_dragging || _pressedCarId == 0)
        {
            return;
        }

        var mouse = GetGlobalMousePosition();
        var stall = StallAt(mouse);
        if (stall is not null)
        {
            bool ok = stall.IsFree || stall.CarId == _pressedCarId;
            DrawRect(_session!.Projection.RectToCanvas(stall.Rect), ok ? DropOk : DropBad);
        }

        if (_session!.Sim.FindCar(_pressedCarId) is { } car)
        {
            DrawLine(_session.Projection.ToCanvas(car.Position), mouse, SelectedOutline, 2f);
        }
    }
}
