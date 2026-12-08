using Godot;

namespace DealershipTycoon.Game.Core;

/// <summary>
/// Input action names and their default bindings. Registered in code (not project.godot) so bindings
/// are easy to read and review, and a rebinding screen can replace them later.
/// Keys use physical positions, so WASD stays in place on AZERTY and other layouts.
/// </summary>
public static class InputActions
{
    public const string PanUp = "camera_pan_up";
    public const string PanDown = "camera_pan_down";
    public const string PanLeft = "camera_pan_left";
    public const string PanRight = "camera_pan_right";
    public const string ZoomIn = "camera_zoom_in";
    public const string ZoomOut = "camera_zoom_out";
    public const string DragPan = "camera_drag_pan";

    public const string TogglePause = "time_toggle_pause";
    public const string SpeedNormal = "time_speed_1";
    public const string SpeedFast = "time_speed_2";
    public const string SpeedFastest = "time_speed_4";
    public const string SpeedVeryFast = "time_speed_8";

    public const string FloorUp = "floor_up";
    public const string FloorDown = "floor_down";
    public const string ToggleBuildMode = "toggle_build_mode";
    public const string ToggleGrid = "toggle_grid";

    public const string Rotate = "build_rotate";
    public const string Cancel = "cancel";

    public const string OpenInventory = "open_inventory";
    public const string OpenDesk = "open_desk";
    public const string OpenAuction = "open_auction";
    public const string OpenStaff = "open_staff";
    public const string OpenRecon = "open_recon";
    public const string OpenFinances = "open_finances";
    public const string OpenAnalytics = "open_analytics";
    public const string OpenPolicies = "open_policies";
    public const string OpenCatalog = "open_catalog";
    public const string OpenMarket = "open_market";
    public const string OpenControls = "open_controls";

    public const string QuickSave = "quick_save";
    public const string QuickLoad = "quick_load";
    public const string ToggleDebug = "toggle_debug_overlay";

    public static void Register()
    {
        AddKeys(PanUp, Key.W, Key.Up);
        AddKeys(PanDown, Key.S, Key.Down);
        AddKeys(PanLeft, Key.A, Key.Left);
        AddKeys(PanRight, Key.D, Key.Right);
        AddMouse(ZoomIn, MouseButton.WheelUp);
        AddKeys(ZoomIn, Key.Equal, Key.KpAdd);
        AddMouse(ZoomOut, MouseButton.WheelDown);
        AddKeys(ZoomOut, Key.Minus, Key.KpSubtract);
        AddMouse(DragPan, MouseButton.Middle);

        AddKeys(TogglePause, Key.Space);
        AddKeys(SpeedNormal, Key.Key1);
        AddKeys(SpeedFast, Key.Key2);
        AddKeys(SpeedFastest, Key.Key3);
        AddKeys(SpeedVeryFast, Key.Key4);

        AddKeys(FloorUp, Key.Q, Key.Pageup);
        AddKeys(FloorDown, Key.E, Key.Pagedown);
        AddKeys(ToggleBuildMode, Key.Tab, Key.B);
        AddKeys(ToggleGrid, Key.G);
        AddKeys(Rotate, Key.R);
        AddKeys(Cancel, Key.Escape);
        AddKeys(OpenInventory, Key.I);
        AddKeys(OpenDesk, Key.O);
        AddKeys(OpenAuction, Key.U);
        AddKeys(OpenStaff, Key.H);
        AddKeys(OpenRecon, Key.K);
        AddKeys(OpenFinances, Key.F);
        AddKeys(OpenAnalytics, Key.Y);
        AddKeys(OpenPolicies, Key.P);
        AddKeys(OpenCatalog, Key.C);
        AddKeys(OpenMarket, Key.M);
        AddKeys(OpenControls, Key.F1);

        AddKeys(QuickSave, Key.F5);
        AddKeys(QuickLoad, Key.F9);
        AddKeys(ToggleDebug, Key.F3);
    }

    private static void EnsureAction(string action)
    {
        if (!InputMap.HasAction(action))
        {
            InputMap.AddAction(action);
        }
    }

    private static void AddKeys(string action, params Key[] keys)
    {
        EnsureAction(action);
        foreach (var key in keys)
        {
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        }
    }

    private static void AddMouse(string action, MouseButton button)
    {
        EnsureAction(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}
