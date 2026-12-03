using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Your cars: a short list on the left (name, asking price, profit, and the next thing each car needs), and the
/// picked car's full details and buttons on the right. Cars that need you sort to the top. Clicking a car on the lot
/// while this is open shows it here.
/// </summary>
public partial class InventoryWindow : HudWindow
{
    private static readonly string[] Columns = ["Car", "Asking", "Profit", "Next step"];

    private GameSession _session = null!;
    private Tree _tree = null!;
    private Label _summary = null!;
    private Button _factory = null!;
    private CarDetails _details = null!;
    private Label _empty = null!;
    private SpinBox _markup = null!;
    private int _sortColumn = 3;
    private bool _sortDescending;
    private bool _suppressSelect;
    private string _signature = string.Empty;

    /// <summary>The car shown when nothing on the lot is selected: the top of the list.</summary>
    private int _fallbackId;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Your cars", new Vector2(940, 0));

        _summary = Ui.Label(string.Empty, UiTheme.Muted);
        _factory = Ui.Button("Order factory-new cars", () => _session.ShowWindow("factory"));
        Body.AddChild(Ui.Row(12, _summary, _factory));

        _tree = Ui.List(Columns, [215, 72, 72, 120], new Vector2(520, 380));
        _tree.ColumnTitleClicked += (column, _) => SortBy((int)column);
        _tree.ItemSelected += OnItemSelected;

        _markup = new SpinBox { MinValue = -20, MaxValue = 50, Step = 1, Value = 8, Suffix = "%", CustomMinimumSize = new Vector2(90, 0) };
        var pricing = Ui.Section("Price all your cars at once", false, out var pricingBody,
            "Set every asking price to the guide price plus a markup");
        pricingBody.AddChild(Ui.Row(8,
            Ui.Label("Guide price +"),
            _markup,
            Ui.Button("Apply to every car", () => _session.Issue(new PriceAllAtGuideCommand(_markup.Value / 100.0)),
                "Set every asking price to the guide price plus this much. Around +8% leaves room for haggling.")));
        var left = Ui.Column(6, _tree, pricing);

        _details = new CarDetails();
        _details.Bind(session, showName: true);
        _empty = Ui.Text(string.Empty, CarDetails.Width, UiTheme.Muted);
        var right = Ui.Column(0, _empty, _details);

        Body.AddChild(Ui.ListAndDetails(left, right, CarDetails.Width + 22, 540));
        session.SelectionChanged += () => _signature = string.Empty;
    }

    private void SortBy(int column)
    {
        _sortDescending = column == _sortColumn ? !_sortDescending : column is 1 or 2;
        _sortColumn = column;
        _signature = string.Empty;
        Refresh();
    }

    private void OnItemSelected()
    {
        if (!_suppressSelect && _tree.GetSelected() is { } item)
        {
            int id = (int)item.GetMetadata(0).AsInt64();
            _fallbackId = id;
            _session.SelectCar(id);
        }
    }

    /// <summary>The car on the right: the one selected on the lot or in the list, else the top of the list.</summary>
    private int ShownCarId => _session.Sim.FindCar(_session.SelectedCarId) is not null ? _session.SelectedCarId : _fallbackId;

    /// <summary>Cars that need the player first, then ones that are waiting, then ready ones.</summary>
    private static int Urgency(Color color) =>
        color == UiTheme.Negative ? 0 : color == UiTheme.Accent ? 1 : color == UiTheme.Positive ? 2 : 3;

    protected override void Refresh()
    {
        var sim = _session.Sim;
        _factory.Visible = sim.CanOrderNewCars;
        var content = _session.Content;
        var cars = sim.Cars.Values
            .Select(c => (Car: c, Advice: CarDetails.Advise(sim, content, c)))
            .ToList();

        int needYou = cars.Count(c => Urgency(c.Advice.Color) <= 1);
        _summary.Text = cars.Count == 0
            ? "No cars yet. Click Auction at the bottom to buy some."
            : $"{cars.Count} car{(cars.Count == 1 ? string.Empty : "s")}. "
              + (needYou == 0 ? "None need you right now. " : $"{needYou} need{(needYou == 1 ? "s" : string.Empty)} something from you. ")
              + $"You owe {Ui.Money(sim.Ledger.FloorplanBalance)} on the car loan.";

        if (_fallbackId == 0 || sim.FindCar(_fallbackId) is null)
        {
            _fallbackId = 0;
        }

        // Rebuilding the list resets its scroll position, so only do it when something shown has changed.
        string signature = string.Join(';', cars.Select(c => $"{c.Car.Id},{c.Car.StickerPrice},{c.Car.TotalInvested},{c.Advice.Tag}"))
            + $"|{_sortColumn}{_sortDescending}{ShownCarId}";
        if (signature != _signature)
        {
            _signature = signature;
            RebuildList(cars);
        }

        _details.CarId = ShownCarId;
        bool shown = _details.Refresh();
        _details.Visible = shown;
        _empty.Visible = !shown;
        _empty.Text = cars.Count == 0
            ? "Your cars show up here once you buy them. Each one tells you what it needs next."
            : "Pick a car from the list.";
    }

    private void RebuildList(List<(Car Car, (string Tag, string Text, Color Color) Advice)> cars)
    {
        var sim = _session.Sim;
        IEnumerable<(Car Car, (string Tag, string Text, Color Color) Advice)> sorted = _sortColumn switch
        {
            0 => cars.OrderBy(c => sim.Describe(c.Car)),
            1 => cars.OrderBy(c => c.Car.StickerPrice),
            2 => cars.OrderBy(c => c.Car.StickerPrice - c.Car.TotalInvested),
            _ => cars.OrderBy(c => Urgency(c.Advice.Color)).ThenByDescending(c => c.Car.DaysInStock(sim.Today)),
        };
        if (_sortDescending)
        {
            sorted = sorted.Reverse();
        }

        var list = sorted.ToList();
        if (_fallbackId == 0 && list.Count > 0)
        {
            _fallbackId = list[0].Car.Id;
        }

        int shownId = ShownCarId;
        _suppressSelect = true;
        _tree.Clear();
        var root = _tree.CreateItem();
        foreach (var (car, advice) in list)
        {
            var item = _tree.CreateItem(root);
            long margin = car.StickerPrice - car.TotalInvested;
            item.SetText(0, (car.IsFactoryNew ? "NEW " : "") + sim.Describe(car));
            item.SetMetadata(0, car.Id);
            item.SetText(1, Ui.Money(car.StickerPrice));
            item.SetText(2, Ui.SignedMoney(margin));
            item.SetCustomColor(2, margin >= 0 ? UiTheme.Positive : UiTheme.Negative);
            item.SetText(3, advice.Tag);
            item.SetCustomColor(3, advice.Color);
            item.SetTooltipText(3, advice.Text);
            if (car.Id == shownId)
            {
                item.Select(0);
            }
        }

        _suppressSelect = false;
    }
}
