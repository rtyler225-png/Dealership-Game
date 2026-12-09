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
/// Cars are drawn by <see cref="CarArt"/>; price tags are pills that turn amber when a car is aged and red
/// once its floorplan curtailment is due (style from the Gemini Edition).
/// </summary>
public partial class CarLayer : Node2D, ISessionView
{
    private static readonly Color SelectedOutline = new(1f, 0.85f, 0.3f);
    private static readonly Color HoverOutline = new(1f, 1f, 1f, 0.72f);
    private static readonly Color OffSaleTagColor = new(0.25f, 0.36f, 0.55f, 0.94f);
    private static readonly Color TagColor = new(0.08f, 0.11f, 0.15f, 0.82f);
    private static readonly Color AgedTagColor = new(0.82f, 0.62f, 0.12f, 0.92f);
    private static readonly Color DealTagColor = new(0.84f, 0.50f, 0.12f, 0.95f);
    private static readonly Color CurtailedTagColor = new(0.82f, 0.18f, 0.18f, 0.92f);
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

        if (_session.ParkingMoveCars.Count > 0 && @event is InputEventMouseButton parkingClick
            && parkingClick.ButtonIndex is MouseButton.Left or MouseButton.Right)
        {
            if (parkingClick.Pressed) HandleParkingClick(parkingClick);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } rightClick && !_dragging)
        {
            var canvas = GetCanvasTransform().AffineInverse() * rightClick.Position;
            if (CarAt(canvas) is { } car)
                UI.CarActions.OpenMenu(_session, rightClick.Position, car.Id, [car.Id]);
            else if (_session.SelectedCarId != 0)
                _session.SelectCar(0);
            else
                return;

            GetViewport().SetInputAsHandled();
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

    private void HandleParkingClick(InputEventMouseButton click)
    {
        var session = _session!;
        _pressedCarId = 0;
        _dragging = false;
        if (click.ButtonIndex == MouseButton.Right)
        {
            session.CancelParkingMove();
            session.Notify("Parking move canceled.");
        }
        else if (StallAt(GetCanvasTransform().AffineInverse() * click.Position) is { IsFree: true } first)
        {
            session.Issue(new MoveCarsCommand(session.ParkingMoveCars, first.Id));
            session.CancelParkingMove();
        }
        else
        {
            session.Notify("Choose an empty parking space.");
        }
    }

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
        int curtailDays = content.Balance.Floorplan.CurtailmentDays;

        foreach (var car in sim.Cars.Values)
        {
            // Cars waiting off-site, out on a test drive, at a sublet shop or at the auction aren't on the map.
            if (car.Status is CarStatus.AwaitingStall or CarStatus.OnTestDrive or CarStatus.Sublet or CarStatus.Consigned
                || CarFloor(sim, car) != _session.CurrentFloor)
            {
                continue;
            }

            DrawCar(car, content, car.Id == _session.SelectedCarId);
        }

        // Sold cars driving off the lot are no longer in stock.
        foreach (var vehicle in sim.Vehicles)
        {
            if (sim.FindCar(vehicle.CarId) is null && (sim.World.FindStall(vehicle.TargetStallId)?.Level ?? 0) == _session.CurrentFloor)
            {
                DrawCarVisual(vehicle.Visual.ModelId, vehicle.Visual.PaintId, vehicle.Position, vehicle.Heading, content, selected: false);
            }
        }

        if (_session.Mode == InteractionMode.Play && _session.ParkingMoveCars.Count == 0
            && !_dragging && GetViewport().GuiGetHoveredControl() is null
            && StallAt(GetGlobalMousePosition()) is { CarId: not 0 } hoveredStall
            && hoveredStall.CarId != _session.SelectedCarId)
        {
            DrawRect(_session.Projection.RectToCanvas(hoveredStall.Rect), HoverOutline, filled: false, width: 2f);
        }

        // Price tags (and flat-battery alerts) only when zoomed in enough to read them.
        if (zoom >= 0.75f)
        {
            var font = ThemeDB.FallbackFont;
            var dealCarIds = sim.OpenDeals.Select(d => d.CarId).ToHashSet();
            foreach (var car in sim.Cars.Values)
            {
                if (car.Status != CarStatus.OnStall || CarFloor(sim, car) != _session.CurrentFloor)
                {
                    continue;
                }

                if (car.IsServiceVehicle)
                {
                    bool ready = sim.CanDispatchTowTruck(out _);
                    var towColor = ready ? new Color(0.68f, 0.45f, 0.08f, 0.94f) : new Color(0.68f, 0.22f, 0.16f, 0.94f);
                    WorldView.DrawPill(this, font, _session.Projection.ToCanvas(car.Position),
                        ready ? "TOW · READY" : "TOW · DOWN", 11, towColor, Colors.White);
                    continue;
                }

                if (!sim.IsForSale(car))
                {
                    bool inQueue = sim.State.ReconQueue.Contains(car.Id);
                    WorldView.DrawPill(this, font, _session.Projection.ToCanvas(car.Position),
                        inQueue ? "Shop line" : "Off sale", 11,
                        inQueue ? new Color(0.22f, 0.36f, 0.52f, 0.92f) : OffSaleTagColor, Colors.White);
                    continue;
                }

                int days = car.DaysInStock(sim.Today);
                bool inDeal = dealCarIds.Contains(car.Id);
                var color = car.BatteryFlat
                    ? new Color(0.68f, 0.22f, 0.16f, 0.94f)
                    : inDeal ? DealTagColor
                    : days >= curtailDays ? CurtailedTagColor : days >= agedDays ? AgedTagColor : TagColor;
                string tag = car.BatteryFlat
                    ? $"{UI.Ui.Money(car.StickerPrice)} · DEAD"
                    : inDeal ? $"{UI.Ui.Money(car.StickerPrice)} · DEAL"
                    : !car.IsFactoryNew && car.BuyersGuide == BuyersGuide.Warranty30
                        ? $"{UI.Ui.Money(car.StickerPrice)} · 30d"
                        : UI.Ui.Money(car.StickerPrice);
                WorldView.DrawPill(this, font, _session.Projection.ToCanvas(car.Position), tag, 11, color, Colors.White);
            }
        }

        if (_session.ParkingMoveCars.Count > 0) DrawParkingPreview();
        else DrawDragPreview();
    }

    private static int CarFloor(DealershipTycoon.Sim.Simulation sim, Car car) =>
        car.Status == CarStatus.InRecon ? 0
        : sim.Vehicles.FirstOrDefault(v => v.CarId == car.Id) is { } vehicle
            ? sim.World.FindStall(vehicle.TargetStallId)?.Level ?? sim.World.FindStall(car.StallId)?.Level ?? 0
        : sim.World.FindStall(car.StallId)?.Level ?? 0;

    private void DrawParkingPreview()
    {
        var session = _session!;
        if (StallAt(GetGlobalMousePosition()) is not { } first) return;

        int count = MoveCarsCommand.CountMovable(session.Sim, session.ParkingMoveCars);
        if (!first.IsFree || count == 0)
        {
            DrawRect(session.Projection.RectToCanvas(first.Rect), DropBad);
            return;
        }

        foreach (var stall in MoveCarsCommand.ParkingTargets(session.Sim, first, count))
            DrawRect(session.Projection.RectToCanvas(stall.Rect), DropOk);
    }

    private void DrawCar(Car car, ContentDatabase content, bool selected)
    {
        if (car.Status == CarStatus.OnStall && !string.IsNullOrEmpty(car.LotPuddleType))
        {
            var info = _session!.Sim.GetModelInfo(car.ModelId);
            float ppm = WorldProjection.PixelsPerMeter;
            var center = _session.Projection.ToCanvas(car.Position);
            var puddleColor = car.LotPuddleType switch
            {
                "coolant" => new Color(0.22f, 0.80f, 0.34f, 0.65f),
                "atf" => new Color(0.66f, 0.14f, 0.20f, 0.65f),
                _ => new Color(0.11f, 0.09f, 0.08f, 0.72f),
            };
            DrawSetTransform(center, (float)car.Heading);
            DrawCircle(new Vector2((float)info.LengthM * ppm * 0.22f, 4f), 6.5f, puddleColor);
            DrawSetTransform(Vector2.Zero, 0);
        }

        DrawCarVisual(car.ModelId, car.PaintId, car.Position, car.Heading, content, selected, car.IsServiceVehicle);
    }

    private void DrawCarVisual(string modelId, string paintId, WorldPos position, double heading, ContentDatabase content, bool selected, bool isTowTruck = false)
    {
        var info = _session!.Sim.GetModelInfo(modelId);
        float ppm = WorldProjection.PixelsPerMeter;
        float length = (float)info.LengthM * ppm;
        float width = (float)info.WidthM * ppm;
        var center = _session.Projection.ToCanvas(position);
        var paint = _paint.GetValueOrDefault(paintId, Colors.Gray);
        CarArt.Draw(this, center, (float)heading, length, width, paint, info.BodyType, selected, isTowTruck);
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
