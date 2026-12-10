using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The floating card for the car you clicked on the lot: switches cleanly between its interactive
/// management controls (<see cref="CarDetails"/>) and its printable-look Window Sheet &amp; original Monroney sticker.
/// </summary>
public partial class CarCard : HudWindow
{
    private GameSession _session = null!;
    private CarDetails _details = null!;
    private WindowSheetView _windowSheet = null!;
    private Button _manageTab = null!;
    private Button _sheetTab = null!;
    private ScrollContainer _scroll = null!;
    private bool _scrollToBottom;
    private bool _keepSelection;
    private bool _showSheet;
    private int _lastCarId;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Car", new Vector2(CarDetails.Width + 24, 0));
        Closed += () =>
        {
            if (!_keepSelection)
            {
                _session.SelectCar(0);
            }
        };

        var tabGroup = new ButtonGroup();
        _manageTab = UiTheme.Tab(new Button { Text = "Manage car", ButtonGroup = tabGroup }, 12);
        _sheetTab = UiTheme.Tab(new Button { Text = "Window Sheet", ButtonGroup = tabGroup }, 12);
        _manageTab.Pressed += () => SetViewMode(showSheet: false);
        _sheetTab.Pressed += () => SetViewMode(showSheet: true);
        _manageTab.SetPressedNoSignal(true);
        Body.AddChild(Ui.Row(6, _manageTab, _sheetTab));

        _scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(CarDetails.Width + 4, 500),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _scrollToBottom = OS.GetCmdlineUserArgs().Contains("--card-bottom");
        Body.AddChild(_scroll);

        var content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _scroll.AddChild(content);

        _details = new CarDetails();
        _details.Bind(session, showName: false);
        _details.OpenWindowSheetRequested = _ => SetViewMode(showSheet: true);
        content.AddChild(_details);

        _windowSheet = new WindowSheetView { Visible = false };
        _windowSheet.Build();
        content.AddChild(_windowSheet);
    }

    public void SetViewMode(bool showSheet)
    {
        _showSheet = showSheet;
        _manageTab.SetPressedNoSignal(!showSheet);
        _sheetTab.SetPressedNoSignal(showSheet);
        _details.Visible = !showSheet;
        _windowSheet.Visible = showSheet;
        _scroll.ScrollVertical = 0;
        if (showSheet && _session.Sim.FindCar(_session.SelectedCarId) is { } car)
        {
            _windowSheet.ShowSheet(WindowSheetBuilder.Build(_session.Sim, car), preferOriginal: false, resetMode: false);
        }
    }

    /// <summary>Closes the card but keeps the car selected (the Cars window is taking over showing it).</summary>
    public void HandOff()
    {
        if (!Visible)
        {
            return;
        }

        _keepSelection = true;
        Close();
        _keepSelection = false;
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        int carId = sourceRow ?? _session.SelectedCarId;
        int scroll = _scroll.ScrollVertical;
        return () =>
        {
            _session.SelectCar(_session.Sim.FindCar(carId) is not null ? carId : 0);
            Ui.RestoreDetailScroll(_scroll, scroll);
        };
    }

    protected override void Refresh()
    {
        int carId = _session.SelectedCarId;
        bool carChanged = carId != _lastCarId;
        _lastCarId = carId;

        _details.CarId = carId;
        if (!_details.Refresh())
        {
            Close();
            return;
        }

        if (carChanged && _showSheet && _session.Sim.FindCar(carId) is { } nextCar)
        {
            _windowSheet.ShowSheet(WindowSheetBuilder.Build(_session.Sim, nextCar), preferOriginal: false, resetMode: true);
        }
        else if (_showSheet && _session.Sim.FindCar(carId) is { } car)
        {
            _windowSheet.ShowSheet(WindowSheetBuilder.Build(_session.Sim, car), preferOriginal: false, resetMode: false);
        }

        TitleLabel.Text = _details.Title;
        if (_scrollToBottom && !_showSheet)
        {
            _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;
        }
    }
}
