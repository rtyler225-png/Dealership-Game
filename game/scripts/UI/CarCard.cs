using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The car card: everything about the selected car, its sticker price with quick adjust buttons, and
/// the wholesale button, with a side-view picture in its paint color. Shown on the right while a car is selected.
/// </summary>
public partial class CarCard : HudWindow
{
    private GameSession _session = null!;
    private Label _subtitle = null!;
    private CarSideView _picture = null!;
    private Dictionary<string, Label> _facts = null!;
    private Dictionary<string, Label> _money = null!;
    private Label _issues = null!;
    private Label _sticker = null!;
    private Label _margin = null!;
    private Button _wholesale = null!;
    private Button _recon = null!;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Car", new Vector2(330, 0));
        Closed += () => _session.SelectCar(0);

        _subtitle = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(_subtitle);
        _picture = new CarSideView();
        Body.AddChild(_picture);
        Body.AddChild(Ui.Facts(out _facts, "Mileage", "Condition", "In stock", "Where"));
        Body.AddChild(new HSeparator());
        Body.AddChild(Ui.Facts(out _money, "Paid", "Interest so far", "Recon", "Total invested", "Floorplan owed", "Guide (retail)", "Wholesale offer"));
        Body.AddChild(new HSeparator());
        Body.AddChild(Ui.Label("Known issues", UiTheme.Muted));
        _issues = Ui.Label();
        _issues.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _issues.CustomMinimumSize = new Vector2(300, 0);
        Body.AddChild(_issues);
        Body.AddChild(new HSeparator());

        _sticker = Ui.Label(string.Empty, Colors.White, 22);
        _margin = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(Ui.Row(10, Ui.Label("Sticker", UiTheme.Muted), _sticker));
        Body.AddChild(Ui.Row(4,
            Ui.Button("-500", () => Nudge(-500)),
            Ui.Button("-100", () => Nudge(-100)),
            Ui.Button("+100", () => Nudge(100)),
            Ui.Button("+500", () => Nudge(500)),
            Ui.Button("At guide", SetToGuide, "Price at guide value")));
        Body.AddChild(_margin);
        Body.AddChild(Ui.Spacer());

        _recon = Ui.Button("Send to recon", () => _session.Issue(new SendToReconCommand(_session.SelectedCarId)),
            "A recon tech inspects the car, fixes known problems and details it");
        _wholesale = Ui.Button("Wholesale", () => _session.Issue(new WholesaleCarCommand(_session.SelectedCarId)),
            "Sell to a wholesaler right now for cash");
        Body.AddChild(Ui.Row(6, _recon, _wholesale));
    }

    private Car? SelectedCar => _session.Sim.FindCar(_session.SelectedCarId);

    private void Nudge(long amount)
    {
        if (SelectedCar is { } car)
        {
            _session.Issue(new SetStickerPriceCommand(car.Id, Math.Max(100, car.StickerPrice + amount)));
        }
    }

    private void SetToGuide()
    {
        if (SelectedCar is { } car)
        {
            _session.Issue(new SetStickerPriceCommand(car.Id, MarketGuide.StickerFor(_session.Sim.Guide.Retail(car), 0)));
        }
    }

    protected override void Refresh()
    {
        if (SelectedCar is not { } car)
        {
            Close();
            return;
        }

        var sim = _session.Sim;
        var content = _session.Content;
        var model = content.CarModels.Get(car.ModelId);
        string paint = content.PaintColors.TryGet(car.PaintId, out var p) ? p.Name : car.PaintId;
        string body = content.BodyTypes.TryGet(model.BodyType, out var b) ? b.Name : model.BodyType;

        TitleLabel.Text = sim.Describe(car);
        _subtitle.Text = $"{paint} {body.ToLowerInvariant()}";
        _picture.Show(model.BodyType, p is not null ? Color.FromHtml(p.Hex) : Colors.Gray);

        int days = car.DaysInStock(sim.Today);
        bool aged = days >= content.Balance.Inventory.AgedCarDays;
        _facts["Mileage"].Text = Ui.Miles(car.Mileage);
        _facts["Condition"].Text = $"{car.Condition}/100  ({ConditionWord(car.Condition)})";
        _facts["In stock"].Text = days == 1 ? "1 day" : $"{days} days";
        _facts["In stock"].Modulate = aged ? UiTheme.Negative : Colors.White;
        _facts["Where"].Text = car.Status switch
        {
            CarStatus.OnStall => "On the lot",
            CarStatus.AwaitingStall => "Off-site: needs a free stall",
            CarStatus.Moving => "Being moved",
            CarStatus.InRecon => "In recon",
            CarStatus.OnTestDrive => "Out on a test drive",
            _ => car.Status.ToString(),
        };

        long guide = sim.Guide.Retail(car);
        long wholesale = sim.Guide.Wholesale(car);
        _money["Paid"].Text = Ui.Money(car.PurchaseCost);
        _money["Interest so far"].Text = Ui.Money(car.InterestPaid);
        _money["Recon"].Text = Ui.Money(car.ReconSpent);
        _money["Total invested"].Text = Ui.Money(car.TotalInvested);
        _money["Floorplan owed"].Text = Ui.Money(car.FloorplanOwed);
        _money["Guide (retail)"].Text = Ui.Money(guide);
        _money["Wholesale offer"].Text = Ui.Money(wholesale);

        var known = car.KnownDefects.Select(d => content.Defects.TryGet(d.DefectId, out var def) ? $"{def.Name} (fix ~{Ui.Money(def.RepairCost)})" : d.DefectId).ToList();
        _issues.Text = known.Count == 0 ? "None found" : string.Join("\n", known);

        _sticker.Text = Ui.Money(car.StickerPrice);
        long margin = car.StickerPrice - car.TotalInvested;
        double vsGuide = guide > 0 ? (car.StickerPrice - guide) * 100.0 / guide : 0;
        _margin.Text = $"{Ui.SignedMoney(margin)} over invested  ·  {vsGuide:+0;-0;0}% vs guide";
        _margin.Modulate = margin >= 0 ? UiTheme.Positive : UiTheme.Negative;

        _wholesale.Text = $"Wholesale for {Ui.Money(wholesale)}";
        _wholesale.Disabled = car.Status is CarStatus.OnTestDrive or CarStatus.Moving;
        _recon.Disabled = car.Status is not (CarStatus.OnStall or CarStatus.AwaitingStall);
    }

    private static string ConditionWord(int condition) => condition switch
    {
        >= 85 => "excellent",
        >= 70 => "good",
        >= 50 => "fair",
        >= 30 => "rough",
        _ => "poor",
    };
}
