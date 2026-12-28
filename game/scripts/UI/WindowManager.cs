using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Owns the HUD's panels, Software Inc / RollerCoaster Tycoon style: any number can be open at once. A new one opens
/// above the dock, to the right of the ones already there; the player can drag them anywhere and roll them up to
/// their title bars. Clicking a panel brings it to the front. A screen's hotkey or dock tab opens or unrolls it, or
/// closes it if it's already open. Esc closes the front panel (or opens the Menu when none is open); Ctrl+X
/// closes them all.
/// </summary>
public partial class WindowManager : Control
{
    private const int Gap = 10;

    private readonly Dictionary<string, HudWindow> _windows = [];
    private readonly Dictionary<HudWindow, string> _names = [];

    /// <summary>Open panels, back to front.</summary>
    private readonly List<HudWindow> _stack = [];
    private readonly Dictionary<HudWindow, ReturnStep> _returnLinks = [];
    private sealed record ReturnStep(HudWindow Source, string Label, Action Restore, ReturnStep? Previous, bool CloseDestination);

    private GameSession _session = null!;
    private CarCard _carCard = null!;
    private bool _rollUpOnStart = OS.GetCmdlineUserArgs().Contains("--rolled-up");
    private int _framesSinceStart;
    private Vector2 _lastViewportSize;

    /// <summary>Fires when a screen opens or closes, so the dock can light its tabs.</summary>
    public event Action? OpenChanged;

    public bool IsOpen(string name) => _windows.TryGetValue(name, out var window) && window.Visible;

    public bool AnyOpen => _stack.Count > 0;

    public void Bind(GameSession session, IEnumerable<(string Name, HudWindow Window)> windows)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _carCard = new CarCard { Visible = false };
        Register(_carCard, "car_card");
        _carCard.Bind(session);

        foreach (var (name, window) in windows)
        {
            Register(window, name);
            _windows[name] = window;
        }

        session.SelectionChanged += OnSelectionChanged;
        session.WindowRequested += Toggle;
        session.WindowShowRequested += name => { if (_windows.TryGetValue(name, out var window)) Show(window); };
        session.LinkedWindowRequested += FollowLink;
        session.MapFocusPoint = OpenMapPoint;
        session.DealRequested += OpenDeal;
        session.PrivateOfferRequested += OpenPrivateOffer;
        session.SimulationReplaced += () =>
        {
            CloseAll();
            Ui.ResetTableSelections(this);
        };
        session.ModeChanged += () =>
        {
            if (session.Mode == InteractionMode.Build)
            {
                CloseAll();
            }
        };
    }

    /// <summary>
    /// Where on screen to put something the player jumps to, so open windows don't have to close: the middle of the
    /// widest strip of map no window covers, or the screen's center when there's no useful strip.
    /// </summary>
    private Vector2 OpenMapPoint()
    {
        var screen = GetViewport().GetVisibleRect().Size;
        var covered = _stack.Where(w => w.Visible && !w.Minimized)
            .Select(w => w.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, w.Size))
            .ToList();
        if (!covered.Any(r => r.HasPoint(screen / 2)))
        {
            return screen / 2;
        }

        float left = 0, best = 0, middle = screen.X / 2;
        foreach (var rect in covered.OrderBy(r => r.Position.X).Append(new Rect2(screen.X, 0, 0, 0)))
        {
            if (rect.Position.X - left > best)
            {
                best = rect.Position.X - left;
                middle = left + best / 2;
            }

            left = Math.Max(left, rect.End.X);
        }

        return new Vector2(best >= 160 ? middle : screen.X / 2, screen.Y / 2);
    }

    private void Register(HudWindow window, string name)
    {
        window.Visible = false;
        window.IsFrontmost = () => _stack.LastOrDefault() == window;
        _names[window] = name;
        AddChild(window);
        window.Closed += () =>
        {
            _stack.Remove(window);
            SetReturn(window, null);
            SyncOpenWindows();
            _session.LogDiagnostic("ui", $"WindowClosed name={name}");
            OpenChanged?.Invoke();
        };
        window.Focused += () => BringToFront(window);
    }

    private void SyncOpenWindows()
    {
        _session.OpenWindowNames = _stack
            .Where(w => w.Visible)
            .Select(w => _names.GetValueOrDefault(w, w.Name))
            .ToArray();
    }

    private void LogWindowLayout(HudWindow window)
    {
        if (!IsInstanceValid(window) || !window.Visible) return;
        var viewport = GetViewportRect().Size;
        bool clipped = window.Position.X < -1 || window.Position.Y < -1
            || window.Position.X + window.Size.X > viewport.X + 2
            || window.Position.Y + window.Size.Y > viewport.Y + 2;
        string name = _names.GetValueOrDefault(window, window.Name);
        _session.LogDiagnostic("ui",
            $"WindowOpened name={name} pos={window.Position.X:0},{window.Position.Y:0} size={window.Size.X:0}x{window.Size.Y:0} viewport={viewport.X:0}x{viewport.Y:0} clipped={clipped}");
    }

    private void FollowLink(string sourceName, string destinationName, int? sourceRow, Action open)
    {
        var source = sourceName == "car"
            ? IsOpen("inventory") && !_windows["inventory"].Minimized ? _windows["inventory"] : _carCard
            : _windows.GetValueOrDefault(sourceName);
        if (source is null || !_windows.TryGetValue(destinationName, out var destination) || source == destination)
        {
            open();
            return;
        }

        string label = sourceName switch
        {
            "auction" => "Back to auction lot",
            "recon" => "Back to repair plan",
            "catalog" => "Back to Wiki",
            "desk" => "Back to Desk",
            "deal" => "Back to deal",
            "private_offer" => "Back to private offer",
            "finances" => "Back to Money",
            "inventory" => "Back to Cars",
            "market" => "Back to Market",
            "policies" => "Back to Policies",
            "factory" => "Back to Factory",
            "staff" => "Back to Staff",
            _ => "Back to car",
        };
        // A reverse link to the same panel keeps the earlier trail instead of pointing the two panels at each other.
        var previous = _returnLinks.GetValueOrDefault(source);
        if (previous?.Source == destination)
        {
            SetReturn(destination, previous.Previous);
            open();
            return;
        }

        SetReturn(destination, new(source, label, source.CaptureReturn(sourceRow), previous, !destination.Visible));
        open();
    }

    private void SetReturn(HudWindow window, ReturnStep? step)
    {
        if (step is null)
        {
            if (_returnLinks.Remove(window)) window.SetReturnLink(string.Empty, null);
            return;
        }

        _returnLinks[window] = step;
        window.SetReturnLink(step.Label, () =>
        {
            SetReturn(window, null);
            if (step.CloseDestination) window.Close();
            SetReturn(step.Source, step.Previous);
            step.Restore();
            // Selecting an owned car can hand its floating card off to the already-open Cars panel.
            var source = step.Source == _carCard && (_session.SelectedCarId == 0 || IsOpen("inventory") && !_windows["inventory"].Minimized)
                ? _windows["inventory"] : step.Source;
            Show(source);
        });
    }

    private void BringToFront(HudWindow window)
    {
        if (_stack.LastOrDefault() is { } previous && previous != window
            && GetViewport().GuiGetFocusOwner() is { } focus && previous.IsAncestorOf(focus))
            focus.ReleaseFocus();
        _stack.Remove(window);
        _stack.Add(window);
        window.MoveToFront();
    }

    /// <summary>Shows a panel: a closed one opens (at its own spot if the player moved it), an open one comes forward and unrolls.</summary>
    private void Show(HudWindow window)
    {
        if (window.Visible)
        {
            window.SetMinimized(false);
            BringToFront(window);
            return;
        }

        // Opening the Cars window takes over showing the selected car (before placing it, so it takes the card's spot).
        if (_windows.GetValueOrDefault("inventory") == window)
        {
            _carCard.HandOff();
        }

        if (!window.Detached)
        {
            PlaceAboveDock(window);
        }

        window.Open();
        window.FitAfterViewportChange();
        BringToFront(window);
        SyncOpenWindows();
        Callable.From(() =>
        {
            if (!IsInstanceValid(window) || !window.Visible) return;
            window.FitAfterViewportChange();
            LogWindowLayout(window);
        }).CallDeferred();
        OpenChanged?.Invoke();
    }

    /// <summary>
    /// The default spot: above the dock, to the right of the open panels still in their default spots, or stepped
    /// up and right of the first if there's no room left.
    /// </summary>
    private void PlaceAboveDock(HudWindow window)
    {
        float width = window.GetCombinedMinimumSize().X;
        float screen = GetViewportRect().Size.X;
        var docked = _stack.Where(w => w.Visible && !w.Detached).ToList();
        float x = docked.Count == 0 ? Gap : docked.Max(w => w.Position.X + w.Size.X) + Gap;
        float y = 0;
        if (x + width > screen - Gap)
        {
            x = Gap + 36 * docked.Count;
            y = 36 * docked.Count;
        }

        window.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, Gap);
        window.OffsetBottom = -(Hud.DockHeight + Gap + y);
        window.OffsetLeft = x;
        window.OffsetRight = x;
        window.GrowHorizontal = GrowDirection.End;
        window.GrowVertical = GrowDirection.Begin;
    }

    /// <summary>Opens the deal screen and takes over the deal.</summary>
    public void OpenDeal(int dealId)
    {
        if (_windows.TryGetValue("deal", out var window) && window is DealWindow dealWindow)
        {
            Show(dealWindow);
            dealWindow.Show(dealId);
        }
    }

    /// <summary>Opens the walk-in private seller screen for an offer.</summary>
    public void OpenPrivateOffer(int offerId)
    {
        if (_windows.TryGetValue("private_offer", out var window) && window is PrivateOfferWindow offerWindow)
        {
            Show(offerWindow);
            offerWindow.Show(offerId);
        }
    }

    public void Toggle(string name)
    {
        if (!_windows.TryGetValue(name, out var window))
        {
            return;
        }

        if (name == "market" && !IntroCards.MarketOpen(_session.Sim))
        {
            _session.Notify("The Market screen opens after your first month.");
            return;
        }

        // Already open and unrolled: the key or dock tab closes it even when another window is in front.
        if (window.Visible && !window.Minimized)
        {
            window.Close();
            return;
        }

        // The Desk is available as a reference while building, without resuming the clock.
        if (name != "desk" && _session.Mode == InteractionMode.Build)
        {
            _session.SetMode(InteractionMode.Play);
        }

        Show(window);
    }

    public void CloseAll()
    {
        foreach (var window in _stack.ToList())
        {
            window.Close();
        }

        _stack.Clear();
        SyncOpenWindows();
    }

    /// <summary>Closes the front panel. Returns false if nothing was open.</summary>
    public bool CloseTop()
    {
        if (_stack.LastOrDefault(w => w.Visible) is not { } top)
        {
            return false;
        }

        top.Close();
        return true;
    }

    private void OnSelectionChanged()
    {
        // With the Cars window open, it shows the selected car itself: no second copy in a floating card.
        bool carsOpen = _windows.TryGetValue("inventory", out var cars) && cars.Visible && !cars.Minimized;
        if (_session.SelectedCarId != 0 && carsOpen)
        {
            _carCard.HandOff();
        }
        else if (_session.SelectedCarId != 0)
        {
            Show(_carCard);
        }
        else if (_carCard.Visible)
        {
            _carCard.Close();
        }
    }

    /// <summary>
    /// Panels in their default spots are slid back on screen if their contents made them wider (or taller) than the
    /// room they were given. Ones the player moved stay where they put them.
    /// </summary>
    public override void _Process(double delta)
    {
        // Developer flag --rolled-up: roll up the windows a launch opened (after their first layout).
        if (_rollUpOnStart && _stack.Count > 0 && ++_framesSinceStart > 2)
        {
            _rollUpOnStart = false;
            foreach (var window in _stack)
            {
                window.SetMinimized(true);
            }
        }

        var screen = GetViewportRect().Size;
        if (screen != _lastViewportSize)
        {
            _lastViewportSize = screen;
            foreach (var window in _stack) window.FitAfterViewportChange();
        }
        foreach (var window in _stack)
        {
            if (!window.Visible) continue;
            if (!window.Minimized)
            {
                var limit = screen - new Vector2(16, Hud.DockHeight + 16);
                var minSize = window.GetCombinedMinimumSize();
                if (window.Size.X > limit.X + 1 || window.Size.Y > limit.Y + 1 || minSize.X > limit.X + 1 || minSize.Y > limit.Y + 1)
                {
                    window.FitAfterViewportChange();
                }
            }

            if (window.Detached)
            {
                continue;
            }

            float overRight = window.Position.X + window.Size.X - (screen.X - Gap);
            if (overRight > 0)
            {
                float shift = Math.Min(overRight, window.Position.X - Gap);
                window.OffsetLeft -= shift;
                window.OffsetRight -= shift;
            }

            if (window.Position.Y < Gap)
            {
                window.OffsetBottom += Gap - window.Position.Y;
            }
        }
    }

    /// <summary>A click anywhere on a panel brings it to the front (without taking the click).</summary>
    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey { Pressed: true } key && !key.IsEcho() && key.CtrlPressed && key.PhysicalKeycode == Key.X)
        {
            var focus = GetViewport().GuiGetFocusOwner();
            bool hasTextSelection = (focus is LineEdit le && le.HasSelection())
                || (focus is TextEdit te && te.HasSelection());
            if (!hasTextSelection && AnyOpen)
            {
                CloseAll();
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (@event is not InputEventMouseButton { Pressed: true } button)
        {
            return;
        }

        // Don't reorder windows when clicking outside the window layer (dock tabs, overlays, menus).
        if (button.Position.Y >= GetViewportRect().Size.Y - Hud.DockHeight)
        {
            return;
        }

        if (GetViewport().GuiGetHoveredControl() is { } hovered && !IsAncestorOf(hovered))
        {
            return;
        }

        for (int i = _stack.Count - 1; i >= 0; i--)
        {
            var window = _stack[i];
            if (window.Visible && window.GetGlobalRect().HasPoint(button.Position))
            {
                if (i != _stack.Count - 1)
                {
                    BringToFront(window);
                }

                return;
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsEcho() || @event is not InputEventKey { Pressed: true } key)
        {
            return;
        }

        if ((key.CtrlPressed || key.MetaPressed) && !key.AltPressed
            && (key.Keycode == Key.A || key.PhysicalKeycode == Key.A)
            && GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit)
            && _stack.LastOrDefault() is { Minimized: false } front && MultiPick.SelectOnlyTable(front))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key.CtrlPressed && key.PhysicalKeycode == Key.X)
        {
            CloseAll();
            GetViewport().SetInputAsHandled();
            return;
        }

        foreach (var (action, name) in Hotkeys)
        {
            if (@event.IsActionPressed(action))
            {
                Toggle(name);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (@event.IsActionPressed(InputActions.Cancel) && _session.Mode == InteractionMode.Play)
        {
            if (!CloseTop())
            {
                Toggle("menu");
            }

            GetViewport().SetInputAsHandled();
        }
    }

    public static readonly (string Action, string Window)[] Hotkeys =
    [
        (InputActions.OpenDesk, "desk"),
        (InputActions.OpenInventory, "inventory"),
        (InputActions.OpenAuction, "auction"),
        (InputActions.OpenRecon, "recon"),
        (InputActions.OpenStaff, "staff"),
        (InputActions.OpenFinances, "finances"),
        (InputActions.OpenAnalytics, "analytics"),
        (InputActions.OpenPolicies, "policies"),
        (InputActions.OpenCatalog, "catalog"),
        (InputActions.OpenMarket, "market"),
        (InputActions.OpenControls, "controls"),
    ];
}
