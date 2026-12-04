using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.Camera;

/// <summary>
/// Top-down camera: pan with WASD/arrows, the screen edge or a middle-mouse drag; four fixed zoom
/// levels that zoom toward the cursor. Stays over the map.
/// </summary>
public partial class CameraController : Camera2D, ISessionView
{
    /// <summary>Zoom factors from farthest to closest. 1 = 32 px per meter.</summary>
    private static readonly float[] ZoomLevels = [0.25f, 0.4f, 0.5f, 0.75f, 1.25f, 2f];

    private GameSession? _session;
    private int _zoomIndex = 3; // close enough to read prices, with most of the lot in view
    private bool _dragging;
    private bool _mouseInWindow = true;

    /// <summary>Keyboard and edge pan speed, in screen pixels per second (so it feels the same at every zoom).</summary>
    [Export]
    public float PanSpeed { get; set; } = 900f;

    [Export]
    public bool EdgePanEnabled { get; set; } = true;

    /// <summary>How close to the window edge, in pixels, the mouse must be to pan.</summary>
    [Export]
    public float EdgePanMargin { get; set; } = 6f;

    public void Bind(GameSession session)
    {
        _session = session;
        session.SimulationReplaced += CenterOnLot;
        session.MapFocusRequested += spot =>
        {
            _dragging = false;
            _zoomIndex = Math.Max(_zoomIndex, 4);
            Zoom = Vector2.One * ZoomLevels[_zoomIndex];
            var viewport = GetViewportRect().Size;
            var aim = session.MapFocusPoint?.Invoke() ?? viewport / 2;
            Position = session.Projection.ToCanvas(spot.Position) - (aim - viewport / 2) / Zoom.X;
            Clamp();
            ResetSmoothing();
        };
        if (OS.GetCmdlineUserArgs().Contains("--no-edge-pan"))
        {
            EdgePanEnabled = false;
        }
        Zoom = Vector2.One * ZoomLevels[_zoomIndex];
        CenterOnLot();
    }

    public void CenterOnLot()
    {
        if (_session is null)
        {
            return;
        }

        var lot = _session.Projection.RectToCanvas(_session.Sim.World.LotBounds);
        float fit = Math.Min((GetViewportRect().Size.X - 100) / lot.Size.X, (GetViewportRect().Size.Y - 180) / lot.Size.Y);
        _zoomIndex = 0;
        for (int i=0;i<ZoomLevels.Length;i++) if (ZoomLevels[i] <= Math.Min(.75f,fit)) _zoomIndex=i;
        Zoom = Vector2.One * ZoomLevels[_zoomIndex];
        Position = lot.GetCenter();
        Clamp();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMMouseExit)
        {
            _mouseInWindow = false;
        }
        else if (what == NotificationWMMouseEnter)
        {
            _mouseInWindow = true;
        }
    }

    public override void _Process(double delta)
    {
        if (_session is null)
        {
            return;
        }

        // The button can be released over the UI, which never reaches _UnhandledInput.
        if (_dragging && !Input.IsMouseButtonPressed(MouseButton.Middle))
        {
            _dragging = false;
        }

        var direction = Vector2.Zero;
        // Ctrl chords (Ctrl+A picks every row) aren't panning.
        if (!IsTyping() && !Input.IsKeyPressed(Key.Ctrl))
        {
            direction = Input.GetVector(InputActions.PanLeft, InputActions.PanRight, InputActions.PanUp, InputActions.PanDown);
        }

        if (direction == Vector2.Zero && EdgePanEnabled && GameSettings.EdgePan && !_session.SpotlightActive && !_dragging && !OverUi())
        {
            direction = EdgePanDirection();
        }

        if (direction != Vector2.Zero)
        {
            Position += direction * PanSpeed * (float)delta / Zoom.X;
            Clamp();
        }
    }

    /// <summary>No edge pan while the mouse is over a HUD panel that sits at the window edge (the top bar, the buttons).</summary>
    private bool OverUi() => GetViewport().GuiGetHoveredControl() is { } control && control.MouseFilter != Control.MouseFilterEnum.Ignore;

    /// <summary>
    /// A drag that started on the map stays with the camera: seen before the UI, so a window under the mouse can
    /// neither stall it nor swallow the button release.
    /// </summary>
    public override void _Input(InputEvent @event)
    {
        if (!_dragging)
        {
            return;
        }

        if (@event is InputEventMouseMotion motion)
        {
            // The button can be released outside the game window, where no release arrives.
            if ((motion.ButtonMask & MouseButtonMask.Middle) == 0)
            {
                _dragging = false;
                return;
            }

            Position -= motion.Relative / Zoom.X;
            Clamp();
            GetViewport().SetInputAsHandled();
        }
        else if (@event.IsActionReleased(InputActions.DragPan))
        {
            _dragging = false;
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_session is null)
        {
            return;
        }

        switch (@event)
        {
            case InputEventMouseButton button when button.IsActionPressed(InputActions.DragPan):
                _dragging = true;
                GetViewport().SetInputAsHandled();
                break;

            // A list or page at the end of its scroll passes the wheel on; over any panel it must not zoom the map.
            case InputEventMouseButton button when (button.IsActionPressed(InputActions.ZoomIn) || button.IsActionPressed(InputActions.ZoomOut))
                && GetViewport().GuiGetHoveredControl() is not null:
                break;

            case InputEventMouseButton button when button.IsActionPressed(InputActions.ZoomIn):
                StepZoom(+1, button.Position);
                GetViewport().SetInputAsHandled();
                break;

            case InputEventMouseButton button when button.IsActionPressed(InputActions.ZoomOut):
                StepZoom(-1, button.Position);
                GetViewport().SetInputAsHandled();
                break;

            case InputEventKey key when key.IsActionPressed(InputActions.ZoomIn) && !key.IsEcho():
                StepZoom(+1, GetViewportRect().Size / 2);
                GetViewport().SetInputAsHandled();
                break;

            case InputEventKey key when key.IsActionPressed(InputActions.ZoomOut) && !key.IsEcho():
                StepZoom(-1, GetViewportRect().Size / 2);
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    /// <summary>Zooms one level in or out, keeping the world point under <paramref name="screenPoint"/> still.</summary>
    private void StepZoom(int step, Vector2 screenPoint)
    {
        int next = Math.Clamp(_zoomIndex + step, 0, ZoomLevels.Length - 1);
        if (next == _zoomIndex)
        {
            return;
        }

        // The camera is centered on Position, so a screen point sits (point - center) / zoom away from it.
        var fromCenter = screenPoint - GetViewportRect().Size / 2;
        var worldUnderPoint = Position + fromCenter / Zoom.X;

        _zoomIndex = next;
        Zoom = Vector2.One * ZoomLevels[_zoomIndex];
        Position = worldUnderPoint - fromCenter / Zoom.X;
        Clamp();
    }

    private Vector2 EdgePanDirection()
    {
        if (!_mouseInWindow || !GetWindow().HasFocus())
        {
            return Vector2.Zero;
        }

        var size = GetViewportRect().Size;
        var mouse = GetViewport().GetMousePosition();
        if (mouse.X < 0 || mouse.Y < 0 || mouse.X > size.X || mouse.Y > size.Y)
        {
            return Vector2.Zero;
        }

        var direction = Vector2.Zero;
        if (mouse.X <= EdgePanMargin)
        {
            direction.X = -1;
        }
        else if (mouse.X >= size.X - EdgePanMargin)
        {
            direction.X = 1;
        }

        if (mouse.Y <= EdgePanMargin)
        {
            direction.Y = -1;
        }
        else if (mouse.Y >= size.Y - EdgePanMargin)
        {
            direction.Y = 1;
        }

        return direction.Normalized();
    }

    /// <summary>Keeps the camera center over the map.</summary>
    private void Clamp()
    {
        if (_session is null)
        {
            return;
        }

        var map = _session.Projection.MapSize(_session.Sim.World);
        Position = new Vector2(Math.Clamp(Position.X, 0, map.X), Math.Clamp(Position.Y, 0, map.Y));
    }

    private bool IsTyping() => GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit;
}
