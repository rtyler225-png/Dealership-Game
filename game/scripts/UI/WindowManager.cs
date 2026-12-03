using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Owns the HUD's panels. One at a time opens above the dock on the left, RimWorld-style: a screen (inventory,
/// auction, staff, recon, finances, menu, controls, a deal) or the selected car's card. Opening one closes the
/// other. Handles their hotkeys and Esc.
/// </summary>
public partial class WindowManager : Control
{
    private readonly Dictionary<string, HudWindow> _windows = [];
    private GameSession _session = null!;
    private CarCard _carCard = null!;
    private HudWindow? _open;

    /// <summary>Fires when a screen opens or closes, so the dock can light the right tab.</summary>
    public event Action? OpenChanged;

    /// <summary>The name of the open screen, or null.</summary>
    public string? OpenName => _open is null ? null : _windows.FirstOrDefault(kv => kv.Value == _open).Key;

    private static void PlaceAboveDock(Control panel)
    {
        panel.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft, LayoutPresetMode.Minsize, 10);
        panel.OffsetBottom = -(Hud.DockHeight + 10);
        panel.GrowHorizontal = GrowDirection.End;
        panel.GrowVertical = GrowDirection.Begin;
    }

    public void Bind(GameSession session, IEnumerable<(string Name, HudWindow Window)> windows)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _carCard = new CarCard { Visible = false };
        AddChild(_carCard);
        _carCard.Bind(session);
        PlaceAboveDock(_carCard);

        foreach (var (name, window) in windows)
        {
            window.Visible = false;
            AddChild(window);
            PlaceAboveDock(window);
            window.Closed += () =>
            {
                if (_open == window)
                {
                    _open = null;
                    OpenChanged?.Invoke();
                }
            };
            _windows[name] = window;
        }

        session.SelectionChanged += OnSelectionChanged;
        session.WindowRequested += Toggle;
        session.DealRequested += OpenDeal;
        session.SimulationReplaced += CloseAll;
        session.ModeChanged += () =>
        {
            if (session.Mode == InteractionMode.Build)
            {
                CloseAll();
            }
        };
    }

    /// <summary>Opens the deal screen and takes over the deal.</summary>
    public void OpenDeal(int dealId)
    {
        if (_windows.TryGetValue("deal", out var window) && window is DealWindow dealWindow)
        {
            if (_open != dealWindow)
            {
                Toggle("deal");
            }

            dealWindow.Show(dealId);
        }
    }

    public bool AnyOpen => _open is not null || _carCard.Visible;

    /// <summary>The car card on the right, so notifications can step around it.</summary>
    public Control CarCard => _carCard;

    public void Toggle(string name)
    {
        if (!_windows.TryGetValue(name, out var window))
        {
            return;
        }

        if (_open == window)
        {
            window.Close();
            return;
        }

        _open?.Close();
        if (_session.Mode == InteractionMode.Build)
        {
            _session.SetMode(InteractionMode.Play);
        }

        // One panel at a time: the car card makes way for the screen.
        if (_carCard.Visible)
        {
            _session.SelectCar(0);
        }

        _open = window;
        window.Open();
        OpenChanged?.Invoke();
    }

    public void CloseAll()
    {
        _open?.Close();
        _open = null;
        if (_carCard.Visible)
        {
            _carCard.Close();
        }
    }

    /// <summary>Closes the topmost window. Returns false if nothing was open.</summary>
    public bool CloseTop()
    {
        if (_carCard.Visible)
        {
            _carCard.Close();
            return true;
        }

        if (_open is not null)
        {
            _open.Close();
            return true;
        }

        return false;
    }

    private void OnSelectionChanged()
    {
        if (_session.SelectedCarId != 0)
        {
            _open?.Close(); // the card takes the screen's place
            _carCard.Open();
        }
        else if (_carCard.Visible)
        {
            _carCard.Visible = false;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsEcho() || @event is not InputEventKey { Pressed: true })
        {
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
        (InputActions.OpenInventory, "inventory"),
        (InputActions.OpenAuction, "auction"),
        (InputActions.OpenRecon, "recon"),
        (InputActions.OpenStaff, "staff"),
        (InputActions.OpenFinances, "finances"),
        (InputActions.OpenControls, "controls"),
    ];
}
