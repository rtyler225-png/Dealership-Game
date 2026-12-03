using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Every car in stock in a sortable list, with the bulk pricing tool. Click a row to open its card.</summary>
public partial class InventoryWindow : HudWindow
{
    private static readonly string[] Columns = ["Car", "Miles", "Cond.", "Days", "Cost so far", "Guide", "Asking", "Profit", "Where"];

    private GameSession _session = null!;
    private Tree _tree = null!;
    private Label _summary = null!;
    private SpinBox _markup = null!;
    private int _sortColumn = 3;
    private bool _sortDescending = true;
    private bool _suppressSelect;
    private string _signature = string.Empty;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Your cars", new Vector2(860, 480));

        _summary = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(_summary);

        _tree = new Tree
        {
            Columns = Columns.Length,
            ColumnTitlesVisible = true,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(820, 340),
            FocusMode = FocusModeEnum.Click,
        };
        for (int i = 0; i < Columns.Length; i++)
        {
            _tree.SetColumnTitle(i, Columns[i]);
            _tree.SetColumnExpand(i, i == 0);
            _tree.SetColumnCustomMinimumWidth(i, i == 0 ? 220 : 70);
        }

        _tree.ColumnTitleClicked += (column, _) => SortBy((int)column);
        _tree.ItemSelected += OnItemSelected;
        Body.AddChild(_tree);

        _markup = new SpinBox { MinValue = -20, MaxValue = 50, Step = 1, Value = 8, Suffix = "%", CustomMinimumSize = new Vector2(90, 0) };
        Body.AddChild(Ui.Row(8,
            Ui.Label("Price every car at guide +"),
            _markup,
            Ui.Button("Apply", () => _session.Issue(new PriceAllAtGuideCommand(_markup.Value / 100.0)), "Set every asking price to the guide price plus this much")));
    }

    private void SortBy(int column)
    {
        _sortDescending = column == _sortColumn ? !_sortDescending : column != 0;
        _sortColumn = column;
        Refresh();
    }

    private void OnItemSelected()
    {
        if (!_suppressSelect && _tree.GetSelected() is { } item)
        {
            _session.SelectCar((int)item.GetMetadata(0).AsInt64());
        }
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var cars = sim.Cars.Values.ToList();
        int aged = _session.Content.Balance.Inventory.AgedCarDays;

        _summary.Text = cars.Count == 0
            ? "No cars yet. Buy some at the auction (U)."
            : $"{cars.Count} cars  ·  they've cost you {Ui.Money(cars.Sum(c => c.TotalInvested))}  ·  "
              + $"{Ui.Money(sim.Ledger.FloorplanBalance)} owed on the car loan  ·  {cars.Count(c => c.DaysInStock(sim.Today) >= aged)} sitting {aged}+ days";

        // Rebuilding the list resets its scroll position, so only do it when something shown has changed.
        string signature = string.Join(';', cars.Select(c => $"{c.Id},{c.StickerPrice},{c.Status},{c.DaysInStock(sim.Today)},{c.TotalInvested},{c.Condition},{c.Defects.Count(d => d.Known)}"))
            + $"|{_sortColumn}{_sortDescending}{_session.SelectedCarId}";
        if (signature == _signature)
        {
            return;
        }

        _signature = signature;

        IEnumerable<Car> sorted = _sortColumn switch
        {
            0 => cars.OrderBy(sim.Describe),
            1 => cars.OrderBy(c => c.DisplayedMileage),
            2 => cars.OrderBy(c => c.Condition),
            3 => cars.OrderBy(c => c.DaysInStock(sim.Today)),
            4 => cars.OrderBy(c => c.TotalInvested),
            5 => cars.OrderBy(c => sim.Guide.Retail(c)),
            6 => cars.OrderBy(c => c.StickerPrice),
            7 => cars.OrderBy(c => c.StickerPrice - c.TotalInvested),
            _ => cars.OrderBy(c => c.Status),
        };
        if (_sortDescending)
        {
            sorted = sorted.Reverse();
        }

        _suppressSelect = true;
        _tree.Clear();
        var root = _tree.CreateItem();
        foreach (var car in sorted)
        {
            var item = _tree.CreateItem(root);
            int days = car.DaysInStock(sim.Today);
            long margin = car.StickerPrice - car.TotalInvested;
            item.SetText(0, sim.Describe(car));
            item.SetMetadata(0, car.Id);
            item.SetText(1, car.DisplayedMileage.ToString("N0", Ui.Culture));
            item.SetText(2, car.Condition.ToString(Ui.Culture));
            item.SetText(3, days.ToString(Ui.Culture));
            item.SetText(4, Ui.Money(car.TotalInvested));
            item.SetText(5, Ui.Money(sim.Guide.Retail(car)));
            item.SetText(6, Ui.Money(car.StickerPrice));
            item.SetText(7, Ui.SignedMoney(margin));
            item.SetText(8, car.Status switch
            {
                CarStatus.OnStall => "Lot",
                CarStatus.AwaitingStall => "No space",
                CarStatus.InRecon => "Shop",
                CarStatus.OnTestDrive => "Test drive",
                CarStatus.Sublet => "Specialist",
                CarStatus.Consigned => "Auction",
                _ => "Moving",
            });
            if (days >= aged)
            {
                item.SetCustomColor(3, UiTheme.Negative);
            }

            item.SetCustomColor(7, margin >= 0 ? UiTheme.Positive : UiTheme.Negative);
            if (car.Status == CarStatus.AwaitingStall)
            {
                item.SetCustomColor(8, UiTheme.Accent);
            }

            if (car.Id == _session.SelectedCarId)
            {
                item.Select(0);
            }
        }

        _suppressSelect = false;
    }
}
