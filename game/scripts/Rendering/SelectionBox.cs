using DealershipTycoon.Game.Core;
using DealershipTycoon.Game.UI;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Drag a box over the lot in Live mode to select the parking spaces and cars in it, then right-click inside it for
/// what can be done with them. The box starts on empty ground, or anywhere with Shift held (a plain drag on a car
/// moves that car). The menu can narrow the selection to only the spaces or only the cars.
/// </summary>
public partial class SelectionBox : Node2D, ISessionView
{
    private enum Pick { Both, Spaces, Cars }

    private static readonly Color Line = new(1f, 0.85f, 0.3f);
    private static readonly Color BoxFill = new(1f, 0.85f, 0.3f, 0.12f);
    private static readonly Color SpaceFill = new(1f, 0.85f, 0.3f, 0.22f);

    private GameSession? _session;
    private Vector2? _pressedAt; // on screen, while the left button is down on a possible box
    private Vector2 _pointer;
    private Vector2 _from;
    private bool _dragging;
    private Rect2 _box;
    private List<int> _stallIds = [];
    private Pick _pick;

    public void Bind(GameSession session)
    {
        _session = session;
        session.SimulationReplaced += Clear;
        session.ModeChanged += Clear;
        session.FloorChanged += Clear;
    }

    public override void _Process(double delta) => QueueRedraw();

    /// <summary>A drag keeps going over windows, and Esc drops the selection before it closes anything.</summary>
    public override void _Input(InputEvent @event)
    {
        if (_stallIds.Count > 0 && @event.IsActionPressed(InputActions.Cancel) && !@event.IsEcho())
        {
            Clear();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_pressedAt is not { } start) return;

        if (@event is InputEventMouseMotion motion)
        {
            // The button can be released outside the game window, where no release arrives.
            if ((motion.ButtonMask & MouseButtonMask.Left) == 0)
            {
                Finish();
                return;
            }

            _pointer = motion.Position;
            _dragging |= motion.Position.DistanceTo(start) > 8;
        }
        else if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false })
        {
            if (_dragging) GetViewport().SetInputAsHandled();
            Finish();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_session is not { Mode: InteractionMode.Play } session || session.ParkingMoveCars.Count > 0
            || @event is not InputEventMouseButton { Pressed: true } click) return;

        if (click.ButtonIndex == MouseButton.Left)
        {
            Clear();
            var canvas = ToCanvas(click.Position);
            bool onCar = session.CurrentFloorGrid.StallAt(session.Projection.ToTile(canvas)) is { CarId: not 0 };
            if (onCar && !click.ShiftPressed) return;

            _pressedAt = _pointer = click.Position;
            _from = canvas;
            // A plain press still reaches the car layer, which lets go of the selected car.
            if (click.ShiftPressed) GetViewport().SetInputAsHandled();
        }
        else if (click.ButtonIndex == MouseButton.Right && _stallIds.Count > 0)
        {
            if (!_box.HasPoint(ToCanvas(click.Position)))
            {
                Clear();
                return;
            }

            OpenMenu(click.Position);
            GetViewport().SetInputAsHandled();
        }
    }

    private Vector2 ToCanvas(Vector2 screen) => GetCanvasTransform().AffineInverse() * screen;

    /// <summary>The box being dragged, in map coordinates. Follows the pointer while the camera moves.</summary>
    private Rect2 Dragged() => new Rect2(_from, ToCanvas(_pointer) - _from).Abs();

    private void Finish()
    {
        bool dragged = _dragging;
        _pressedAt = null;
        _dragging = false;
        if (!dragged || _session is not { } session) return;

        _box = Dragged();
        _stallIds = session.CurrentFloorGrid.Stalls
            .Where(s => session.Projection.RectToCanvas(s.Rect).Intersects(_box))
            .Select(s => s.Id).ToList();
        _pick = Pick.Both;
        if (_stallIds.Count == 0) return;

        session.SelectCar(0);
        int cars = Cars(Spaces()).Count;
        session.Notify($"Selected {Count(_stallIds.Count, "parking space")} and {Count(cars, "car")}. Right-click inside the box to act on them.");
    }

    private void Clear()
    {
        _pressedAt = null;
        _dragging = false;
        _stallIds = [];
    }

    private List<ParkingStall> Spaces() => _stallIds.Select(_session!.Sim.World.FindStall).OfType<ParkingStall>().ToList();

    private List<Car> Cars(IEnumerable<ParkingStall> spaces) =>
        spaces.Where(s => s.CarId != 0).Select(s => _session!.Sim.FindCar(s.CarId)).OfType<Car>().ToList();

    private static string Count(int count, string what) => $"{count} {what}{(count == 1 ? string.Empty : "s")}";

    private void OpenMenu(Vector2 at)
    {
        var session = _session!;
        var sim = session.Sim;
        var spaces = Spaces();
        var cars = Cars(spaces);
        var options = new List<ContextOption>();

        if (_pick == Pick.Both && cars.Count > 0)
        {
            options.Add(new($"Select only parking spaces ({spaces.Count})", () => Narrow(Pick.Spaces, at)));
            options.Add(new($"Select only cars ({cars.Count})", () => Narrow(Pick.Cars, at)));
            options.Add(ContextOption.Separator);
        }

        if (_pick != Pick.Cars)
        {
            foreach (var (role, use) in SpaceUse.All)
            {
                var ids = spaces.Where(s => s.Role != role).Select(s => s.Id).ToList();
                if (ids.Count > 0)
                {
                    options.Add(new($"Mark {Count(ids.Count, "space")} \"{use}\"",
                        () => session.Issue(new SetStallRoleCommand(ids, role))));
                }
            }
        }

        if (_pick == Pick.Cars && cars.Count > 0)
        {
            options.AddRange(CarActions.Options(session, cars[0].Id, cars.Select(c => c.Id).ToArray(),
                showDetailsLink: false));
        }
        else if (_pick == Pick.Both)
        {
            int[] takeOff = cars.Where(sim.CanTakeOffSale).Select(c => c.Id).ToArray();
            int[] putOn = cars.Where(sim.CanPutOnSale).Select(c => c.Id).ToArray();
            if (takeOff.Length > 0)
                options.Add(new($"Take {Count(takeOff.Length, "car")} off sale", () => session.Issue(new TakeCarsOffSaleCommand(takeOff))));
            if (putOn.Length > 0)
                options.Add(new($"Put {Count(putOn.Length, "car")} on sale", () => session.Issue(new PutCarsOnSaleCommand(putOn))));
        }

        options.Add(ContextOption.Separator);
        if (_pick != Pick.Both)
            options.Add(new("Select everything in the box", () => Narrow(Pick.Both, at)));
        options.Add(new("Clear selection", Clear));
        session.ShowContextMenu(at, options);
    }

    /// <summary>Narrows (or widens) what's selected and shows the actions for it straight away.</summary>
    private void Narrow(Pick pick, Vector2 at)
    {
        _pick = pick;
        Callable.From(() =>
        {
            if (_stallIds.Count > 0) OpenMenu(at);
        }).CallDeferred();
    }

    public override void _Draw()
    {
        if (_session is not { } session) return;
        float zoom = GetViewport().GetCamera2D()?.Zoom.X ?? 1f;
        float width = 2f / zoom;

        if (_dragging)
        {
            var box = Dragged();
            DrawRect(box, BoxFill);
            DrawRect(box, Line, filled: false, width);
            return;
        }

        if (_stallIds.Count == 0) return;
        DrawRect(_box, Line with { A = 0.45f }, filled: false, width / 2);
        foreach (var space in Spaces())
        {
            var rect = session.Projection.RectToCanvas(space.Rect).Grow(-2);
            if (_pick != Pick.Cars)
            {
                DrawRect(rect, SpaceFill);
                DrawRect(rect, Line, filled: false, width);
            }

            if (_pick != Pick.Spaces && space.CarId != 0)
            {
                DrawRect(rect.Grow(-5), Line, filled: false, width * 1.5f);
            }
        }
    }
}
