using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The floating card for the car you clicked on the lot: its <see cref="CarDetails"/> in a window titled with the
/// car's name. (With the Cars window open, a clicked car shows there instead.)
/// </summary>
public partial class CarCard : HudWindow
{
    private GameSession _session = null!;
    private CarDetails _details = null!;
    private ScrollContainer _scroll = null!;
    private bool _scrollToBottom;
    private bool _keepSelection;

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

        _scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(CarDetails.Width + 4, 500),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _scrollToBottom = OS.GetCmdlineUserArgs().Contains("--card-bottom");
        Body.AddChild(_scroll);

        _details = new CarDetails();
        _details.Bind(session, showName: false);
        _scroll.AddChild(_details);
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
        _details.CarId = _session.SelectedCarId;
        if (!_details.Refresh())
        {
            Close();
            return;
        }

        TitleLabel.Text = _details.Title;
        if (_scrollToBottom)
        {
            _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;
        }
    }
}
