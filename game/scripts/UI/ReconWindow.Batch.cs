using DealershipTycoon.Sim.Commands;
using Godot;

namespace DealershipTycoon.Game.UI;

public partial class ReconWindow
{
    private Control _shopHeader = null!, _shopSplit = null!, _batchPage = null!;
    private Tree _batchList = null!;
    private ColumnChooser _batchColumns = null!;
    private SpinBox _batchBudget = null!, _batchReserve = null!;
    private Label _batchSummary = null!;
    private Button _approveBatch = null!;
    private int[] _batchIds = [];
    private RepairBatchQuote[] _batchRows = [];

    private Control BuildBatch()
    {
        _batchList = Ui.DataList("repair-approvals",
            ["Car", "Estimate", "Max cost", "Advantage", "Parts days", "Days on lot", "VIN"],
            [230, 110, 110, 125, 110, 115, 155], new Vector2(780, 255),
            () => RefreshBatch(force: true), out _batchColumns, defaultColumns: 6);
        _batchBudget = Ui.MoneyBox(0, 1_000_000_000, 0);
        _batchReserve = Ui.MoneyBox(0, 1_000_000_000, 0);
        _batchBudget.Name = "RepairBudget";
        _batchReserve.Name = "RepairReserve";
        _batchSummary = Ui.Text("", 740, null, 14);
        _approveBatch = UiTheme.Primary(Ui.Button("Approve picked…", ConfirmBatch));
        Ui.TableSelection(_batchList).Changed += UpdateBatch;
        _batchBudget.ValueChanged += _ => UpdateBatch();
        _batchReserve.ValueChanged += _ => UpdateBatch();
        _batchPage = Ui.Column(7,
            Ui.Row(8, Ui.Button("Back to repairs", () => { HideBatch(); Refresh(); }),
                Ui.Label("Batch budget"), _batchBudget, Ui.Label("Keep in cash"), _batchReserve),
            Ui.Text("Max cost includes cleaning and the highest mechanic charge. Advantage compares projected gross after repairs with the better of selling as-is or to a dealer. Limits apply to this batch only.", 740, UiTheme.Muted, 13),
            Ui.WrappingRow(6, Ui.Button("Pick all plans", () => PickBatch(_batchRows)),
                Ui.Button("Fit budget", () =>
                {
                    CommitBatchLimits();
                    PickBatch(RepairBatchQuote.Fit(_batchRows, BatchAvailable()));
                },
                    "Replace picks with non-losing plans, highest advantage first. Skip any that don't fit."),
                Ui.Button("Clear picks", () => PickBatch([]))),
            _batchList, _batchSummary, _approveBatch);
        _batchPage.SizeFlagsVertical = SizeFlags.ExpandFill;
        _batchPage.Visible = false;
        return _batchPage;
    }

    private void OpenBatch(int[]? ids)
    {
        var sim = _session.Sim;
        _batchIds = ids ?? sim.Cars.Values.Where(c => c.ActiveReconPlan?.AwaitingApproval == true).Select(c => c.Id).ToArray();
        _shopHeader.Visible = _shopSplit.Visible = _delays.Visible = false;
        _batchPage.Visible = true;
        _batchReserve.SetValueNoSignal(0);
        RefreshBatch(force: true);
        _batchBudget.SetValueNoSignal(_batchRows.Sum(r => r.Ceiling));
        var picks = Ui.TableSelection(_queue).Picked;
        PickBatch(_batchRows.Where(r => ids is not null || picks.Count == 0 || picks.Contains(r.CarId.ToString())));
        _batchList.GrabFocus();
        FitVisibleTableColumns();
    }

    private void HideBatch()
    {
        _batchPage.Visible = false;
        _shopHeader.Visible = _shopSplit.Visible = true;
        _batchIds = [];
        _batchRows = [];
    }

    private long BatchAvailable() => RepairBatchQuote.Available(_session.Sim, (long)_batchBudget.Value, (long)_batchReserve.Value);

    private void PickBatch(IEnumerable<RepairBatchQuote> rows) =>
        Ui.TableSelection(_batchList).Set(rows.Select(r => r.CarId.ToString()));

    private RepairBatchQuote[] BatchPicked() => _batchRows.Where(r =>
        Ui.TableSelection(_batchList).Picked.Contains(r.CarId.ToString())).ToArray();

    private int _batchDay;
    private void RefreshBatch(bool force = false)
    {
        if (!_batchPage.Visible) return;
        var sim = _session.Sim;
        var rows = _batchIds.Select(id => RepairBatchQuote.For(sim, id)).OfType<RepairBatchQuote>().ToArray();
        if (force || _batchDay != sim.Today || !_batchRows.SequenceEqual(rows))
        {
            _batchDay = sim.Today;
            _batchRows = rows;
            var position = Ui.CaptureListPosition(_batchList);
            _batchList.Clear();
            var root = _batchList.CreateItem();
            foreach (var quote in rows)
            {
                var car = sim.Cars[quote.CarId];
                var row = _batchList.CreateItem(root);
                row.SetMetadata(0, car.Id.ToString());
                var name = Ui.ShortCarName(sim.Describe(car), car.Year, car.IsFactoryNew);
                _batchColumns.Set(row, 0, name, tip: $"{name} · {car.Vin}");
                _batchColumns.Set(row, 1, Ui.Money(quote.Estimate), sortValue: quote.Estimate);
                _batchColumns.Set(row, 2, Ui.Money(quote.Ceiling), sortValue: quote.Ceiling);
                _batchColumns.Set(row, 3, Ui.SignedMoney(quote.Advantage),
                    quote.Advantage < 0 ? UiTheme.Negative : UiTheme.Positive, sortValue: quote.Advantage);
                _batchColumns.Set(row, 4, quote.PartsDays.ToString(), sortValue: quote.PartsDays);
                int days = car.DaysInStock(sim.Today);
                _batchColumns.Set(row, 5, days.ToString(), sortValue: days);
                _batchColumns.Set(row, 6, car.Vin);
            }
            Ui.RestoreTableSelection(_batchList);
            Ui.RestoreListPosition(_batchList, position);
        }
        UpdateBatch();
    }

    private void UpdateBatch()
    {
        if (!_batchPage.Visible) return;
        var rows = BatchPicked();
        long max = rows.Sum(r => r.Ceiling);
        long available = BatchAvailable();
        _approveBatch.Disabled = rows.Length == 0 || max > available;
        _batchSummary.Text = $"{rows.Length} of {_batchRows.Length} picked · Estimate {Ui.Money(rows.Sum(r => r.Estimate))} · Max cost {Ui.Money(max)} · Available {Ui.Money(available)}\n"
            + (max > available ? $"Over limit by {Ui.Money(max - available)}. Reduce picks or use Fit budget."
                : $"Combined advantage {Ui.SignedMoney(rows.Sum(r => r.Advantage))} · {rows.Count(r => r.Advantage < 0)} below break-even versus selling now.");
    }

    private void CommitBatchLimits()
    {
        // Apply only typed edits. The displayed text can lag behind an arrow or programmatic change.
        if (_batchBudget.GetLineEdit().HasFocus()) _batchBudget.Apply();
        if (_batchReserve.GetLineEdit().HasFocus()) _batchReserve.Apply();
    }

    private void ConfirmBatch()
    {
        CommitBatchLimits();
        UpdateBatch();
        if (_approveBatch.Disabled) return;
        var sim = _session.Sim;
        var rows = BatchPicked();
        var command = new ApproveQuotedRepairsCommand(rows, (long)_batchBudget.Value, (long)_batchReserve.Value);
        _session.RequestConfirm($"Approve {rows.Length} repair plan(s)?\nEstimate {Ui.Money(rows.Sum(r => r.Estimate))} · Max cost {Ui.Money(rows.Sum(r => r.Ceiling))}.\n"
            + $"{rows.Count(r => r.Advantage < 0)} with negative repair advantage.\nCash is checked now. Other spending can still reduce it before work finishes.", () =>
        {
            if (_session.Sim != sim) return;
            _session.Issue(command);
            sim.ProcessCommands();
            HideBatch();
            Refresh();
        });
    }
}
