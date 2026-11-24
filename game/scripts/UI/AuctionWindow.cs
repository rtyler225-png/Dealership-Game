using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// This week's wholesale auction. Pick a lot, set your top bid, bid once. You see the grade and the
/// announced problems; other problems stay hidden until someone inspects the car.
/// </summary>
public partial class AuctionWindow : HudWindow
{
    private static readonly string[] Columns = ["Car", "Grade", "Miles", "Announced issues", "Book wholesale", "Result"];

    private GameSession _session = null!;
    private Tree _tree = null!;
    private Label _info = null!;
    private Label _selectedLabel = null!;
    private SpinBox _bid = null!;
    private Button _bidButton = null!;
    private int _selectedLotId;
    private string _signature = string.Empty;
    private bool _suppressSelect;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Auction", new Vector2(880, 470));

        _info = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(_info);

        _tree = new Tree
        {
            Columns = Columns.Length,
            ColumnTitlesVisible = true,
            HideRoot = true,
            SelectMode = Tree.SelectModeEnum.Row,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(840, 320),
        };
        for (int i = 0; i < Columns.Length; i++)
        {
            _tree.SetColumnTitle(i, Columns[i]);
            _tree.SetColumnExpand(i, i is 0 or 3);
            _tree.SetColumnCustomMinimumWidth(i, i switch { 0 => 210, 3 => 170, 4 => 120, 5 => 120, _ => 70 });
        }

        _tree.ItemSelected += () =>
        {
            if (!_suppressSelect && _tree.GetSelected() is { } item)
            {
                SelectLot((int)item.GetMetadata(0).AsInt64());
            }
        };
        Body.AddChild(_tree);

        _selectedLabel = Ui.Label("Pick a car to bid on.");
        _bid = Ui.MoneyBox(100, 50_000, 25, 1000);
        _bidButton = Ui.Button("Place bid", PlaceBid, "You get one bid per car. If it beats the room, you pay one step over the next-highest bid.");
        Body.AddChild(Ui.Row(10, _selectedLabel, Ui.Label("Your top bid:", UiTheme.Muted), _bid, _bidButton));
    }

    private void SelectLot(int lotId)
    {
        _selectedLotId = lotId;
        if (FindLot(lotId) is { } lot)
        {
            _bid.Value = _session.Sim.Guide.AuctionWholesale(lot.Car);
        }

        Refresh();
    }

    private AuctionLot? FindLot(int id) => _session.Sim.State.Auction.Lots.FirstOrDefault(l => l.Id == id);

    private void PlaceBid()
    {
        if (FindLot(_selectedLotId) is { Status: LotStatus.Open } lot)
        {
            _session.Issue(new PlaceBidCommand(lot.Id, (long)_bid.Value));
        }
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var house = sim.State.Auction;
        var content = _session.Content;
        int daysToMonday = ((int)DayOfWeek.Monday - (int)sim.Clock.DayOfWeek + 7) % 7;
        if (daysToMonday == 0)
        {
            daysToMonday = 7;
        }

        _info.Text = $"Floorplan available: {Ui.Money(sim.Ledger.FloorplanAvailable)}  ·  Buyer fee {Ui.Money(content.Balance.Auction.BuyerFee)} per car (cash)  ·  "
                     + $"New list in {daysToMonday} day{(daysToMonday == 1 ? string.Empty : "s")}";

        string signature = $"{house.ListDay}|{_selectedLotId}|" + string.Join(';', house.Lots.Select(l => $"{l.Id}{l.Status}"));
        if (signature != _signature)
        {
            _signature = signature;
            RebuildList(sim, house, content);
        }

        if (FindLot(_selectedLotId) is { } selected)
        {
            _selectedLabel.Text = sim.Describe(selected.Car);
            _bidButton.Disabled = selected.Status != LotStatus.Open;
        }
        else
        {
            _selectedLabel.Text = "Pick a car to bid on.";
            _bidButton.Disabled = true;
        }
    }

    private void RebuildList(DealershipTycoon.Sim.Simulation sim, AuctionHouse house, DealershipTycoon.Sim.Content.ContentDatabase content)
    {
        _suppressSelect = true;
        _tree.Clear();
        var root = _tree.CreateItem();
        foreach (var lot in house.Lots)
        {
            var item = _tree.CreateItem(root);
            var car = lot.Car;
            item.SetText(0, sim.Describe(car));
            item.SetMetadata(0, lot.Id);
            item.SetText(1, lot.Grade.ToString("0.0", Ui.Culture));
            item.SetText(2, car.Mileage.ToString("N0", Ui.Culture));
            var announced = car.KnownDefects.Select(d => content.Defects.TryGet(d.DefectId, out var def) ? def.Name : d.DefectId).ToList();
            item.SetText(3, announced.Count == 0 ? "-" : string.Join(", ", announced));
            item.SetText(4, Ui.Money(sim.Guide.AuctionWholesale(car)));
            switch (lot.Status)
            {
                case LotStatus.Won:
                    item.SetText(5, $"Won {Ui.Money(lot.SoldFor)}");
                    item.SetCustomColor(5, UiTheme.Positive);
                    break;
                case LotStatus.Lost:
                    item.SetText(5, lot.SoldFor > 0 ? $"Sold {Ui.Money(lot.SoldFor)}" : "Sold");
                    item.SetCustomColor(5, UiTheme.Muted);
                    break;
                default:
                    item.SetText(5, "Open");
                    break;
            }

            if (lot.Id == _selectedLotId)
            {
                item.Select(0);
            }
        }

        _suppressSelect = false;
    }
}
