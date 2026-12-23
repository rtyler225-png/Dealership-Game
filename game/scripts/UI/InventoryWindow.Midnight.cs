using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

public partial class InventoryWindow
{
    private Control _midnight = null!;
    private Tree _checks = null!;
    private ColumnChooser _checkColumns = null!;
    private Label _checkTotals = null!, _checkDetail = null!;
    private Button _usePicks = null!;
    private Button _dealerReasons = null!, _cutReasons = null!;
    private record struct ReviewRow(int Id, long Price, StockReview Review);
    private ReviewRow[] _checkRows = [];
    private string _checkKey = "";

    private Control BuildMidnight()
    {
        _checks = Ui.DataList("midnight-stock",
            ["Car", "Dealer check", "Cut check", "Cash after loan", "Price cut", "New asking", "Dealer gross", "VIN"],
            [205, 167, 167, 137, 96, 113, 123, 160], new Vector2(760, 270),
            () => RefreshMidnight(true), out _checkColumns, defaultColumns: 6);
        _checks.ItemSelected += UpdateCheckDetail;
        Ui.TableSelection(_checks).Changed += UpdateCheckPicks;
        _usePicks = Ui.Button("Use picks in Cars", () => CloseMidnight(true));
        _checkTotals = Ui.Text("", 730, UiTheme.Accent, 14);
        _checkDetail = Ui.Text("", 730, null, 14);
        Button Reasons(bool dealer)
        {
            var button = Ui.ActionsButton(at => PickReason(at, dealer));
            button.Text = dealer ? "Dealer reasons ▾" : "Price cut reasons ▾";
            button.TooltipText = "Pick the cars with the same decision. No prices or policies change.";
            return button;
        }
        _midnight = Ui.Column(7,
            Ui.WrappingRow(6, Ui.Button("Back to cars", () => CloseMidnight(false)),
                _dealerReasons = Reasons(true), _cutReasons = Reasons(false), _usePicks,
                Ui.Button("Automation history", () => _session.FollowLink("inventory", "catalog",
                    () => _session.ShowWikiPage("db:WorldLog:Inventory%20automation")))),
            Ui.Text("Next midnight at current offers for the cars shown when you opened this review. Dealer sales run first. Off shows what would qualify. Totals include enabled rules only.", 730, UiTheme.Muted, 13),
            _checkTotals, _checks, _checkDetail);
        _midnight.SizeFlagsVertical = SizeFlags.ExpandFill;
        _midnight.Visible = false;
        return _midnight;
    }

    private void OpenMidnight()
    {
        _stockSplit.Visible = false;
        _midnight.Visible = true;
        RefreshMidnight(true);
        Ui.TableSelection(_checks).Set(_checkRows.Where(r => _pick.Picked.Contains(r.Id)).Select(r => r.Id.ToString()));
        _checks.GrabFocus();
        FitVisibleTableColumns();
    }

    private void HideMidnight()
    {
        _midnight.Visible = false;
        _stockSplit.Visible = true;
        _checkRows = [];
        _checkKey = "";
    }

    private void CloseMidnight(bool usePicks)
    {
        var picks = Ui.TableSelection(_checks).Picked;
        HideMidnight();
        Refresh();
        if (!usePicks) return;
        _pick.Set(_visibleIds.Where(id => picks.Contains(id.ToString())));
        if (PickedIds() is not [var first, ..]) return;
        _session.SelectCar(first);
        Refresh();
        Ui.RevealListRow(_tree, first);
    }

    private void RefreshMidnight(bool force = false)
    {
        if (!_midnight.Visible) return;
        var sim = _session.Sim;
        var rules = sim.State.Rules;
        string key = $"{sim.NextBillingDay}|{rules.AutoWholesale}|{rules.Markdowns}";
        var rows = sim.ReviewStock().Where(p => _visibleIds.Contains(p.Key))
            .Select(p => new ReviewRow(p.Key, sim.Cars[p.Key].StickerPrice, p.Value)).ToArray();
        if (!force && key == _checkKey && rows.SequenceEqual(_checkRows)) return;
        _checkRows = rows;
        _dealerReasons.Disabled = _cutReasons.Disabled = rows.Length == 0;
        _checkKey = key;
        var position = Ui.CaptureListPosition(_checks);
        var active = _checks.GetSelected()?.GetMetadata(0).AsString();
        _checks.Clear();
        var root = _checks.CreateItem();
        foreach (var (id, price, review) in rows)
        {
            var car = sim.Cars[id];
            var sale = StockReviewText.Describe(sim, car, review.Dealer, true);
            var cut = StockReviewText.Describe(sim, car, review.Markdown, false);
            var item = _checks.CreateItem(root);
            item.SetMetadata(0, id.ToString());
            _checkColumns.Set(item, 0, Ui.ShortCarName(sim.Describe(car), car.Year, car.IsFactoryNew), tip: sim.Describe(car));
            _checkColumns.Set(item, 1, sale.Cell, sale.Scheduled ? UiTheme.Accent : UiTheme.Muted, sale.Detail);
            _checkColumns.Set(item, 2, cut.Cell, cut.Scheduled ? UiTheme.Accent : UiTheme.Muted, cut.Detail);
            void Amount(int column, bool applies, long value) =>
                _checkColumns.Set(item, column, applies ? Ui.Money(value) : "—", sortValue: applies ? value : long.MinValue);
            Amount(3, sale.Scheduled, review.Dealer.CashAfterPayoff);
            Amount(4, cut.Scheduled, review.Markdown.Reduction);
            Amount(5, cut.Scheduled, price - review.Markdown.Reduction);
            Amount(6, sale.Scheduled, review.Dealer.Gross);
            _checkColumns.Set(item, 7, car.Vin);
            if (id.ToString() == active) item.Select(0);
        }
        if (_checks.GetSelected() == null) root.GetFirstChild()?.Select(0);
        Ui.RestoreTableSelection(_checks);
        Ui.RestoreListPosition(_checks, position);
        var sales = rows.Where(r => rules.AutoWholesale.Enabled && r.Review.Dealer.Eligible).ToArray();
        var cuts = rows.Where(r => rules.Markdowns.Enabled && r.Review.Markdown.Eligible).ToArray();
        _checkTotals.Text = $"{sales.Length} sales · {Ui.Money(sales.Sum(r => r.Review.Dealer.CashAfterPayoff))} cash after payoff · "
            + $"{cuts.Length} price cuts · {Ui.Money(cuts.Sum(r => r.Review.Markdown.Reduction))} off asking prices";
        UpdateCheckDetail();
        UpdateCheckPicks();
    }

    private void UpdateCheckPicks()
    {
        if (!_midnight.Visible) return;
        int count = Ui.TableSelection(_checks).Picked.Count;
        _summary.Text = $"Midnight review · {count} of {_checkRows.Length} picked";
        _usePicks.Disabled = count == 0;
    }

    private void UpdateCheckDetail()
    {
        var sim = _session.Sim;
        if (_checks.GetSelected() is not { } item || !int.TryParse(item.GetMetadata(0).AsString(), out int id)
            || sim.FindCar(id) is not { } car)
        {
            _checkDetail.Text = "No cars to review. Check the search and stock filter in Cars.";
            return;
        }
        var review = _checkRows.First(r => r.Id == id).Review;
        _checkDetail.Text = StockReviewText.Describe(sim, car, review.Dealer, true).Detail + "\n"
            + StockReviewText.Describe(sim, car, review.Markdown, false).Detail;
    }

    private void PickReason(Vector2 position, bool dealer)
    {
        var sim = _session.Sim;
        StockDecision Decision(ReviewRow row) => dealer ? row.Review.Dealer : row.Review.Markdown;
        var options = new List<Core.ContextOption>();
        foreach (var group in _checkRows.GroupBy(r => Decision(r).Reason).OrderBy(g => g.Key))
        {
            var first = group.First();
            if (sim.FindCar(first.Id) is not { } car) continue;
            var text = StockReviewText.Describe(sim, car, Decision(first), dealer);
            options.Add(new($"{text.Cell} ({group.Count()})", () =>
            {
                if (_session.Sim != sim || !_midnight.Visible) return;
                RefreshMidnight();
                var ids = _checkRows.Where(r => Decision(r).Reason == group.Key).Select(r => r.Id.ToString()).ToArray();
                Ui.TableSelection(_checks).Set(ids);
                if (ids.Length == 0) return;
                for (var row = _checks.GetRoot().GetFirstChild(); row != null; row = row.GetNext())
                {
                    if (row.GetMetadata(0).AsString() != ids[0]) continue;
                    row.Select(0);
                    _checks.ScrollToItem(row);
                    break;
                }
            }));
        }
        if (options.Count > 0) _session.ShowContextMenu(position, options);
    }
}
