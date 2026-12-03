using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Owns the HUD's windows: the car card on the right and one big window at a time in the middle
/// (inventory, auction, staff, finances). Handles their hotkeys and Esc.
/// </summary>
public partial class WindowManager : Control
{
    private readonly Dictionary<string, HudWindow> _windows = [];
    private GameSession _session = null!;
    private CarCard _carCard = null!;
    private HudWindow? _open;

    public void Bind(GameSession session, IEnumerable<(string Name, HudWindow Window)> windows)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _carCard = new CarCard { Visible = false };
        AddChild(_carCard);
        _carCard.Bind(session);
        _carCard.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight, LayoutPresetMode.Minsize, 10);
        _carCard.OffsetTop = Hud.TopBarHeight + 10;
        _carCard.GrowHorizontal = GrowDirection.Begin;
        _carCard.GrowVertical = GrowDirection.End;

        foreach (var (name, window) in windows)
        {
            window.Visible = false;
            AddChild(window);
            window.SetAnchorsAndOffsetsPreset(LayoutPreset.Center, LayoutPresetMode.Minsize);
            window.GrowHorizontal = GrowDirection.Both;
            window.GrowVertical = GrowDirection.Both;
            window.Closed += () =>
            {
                if (_open == window)
                {
                    _open = null;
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

        _open = window;
        window.Open();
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
