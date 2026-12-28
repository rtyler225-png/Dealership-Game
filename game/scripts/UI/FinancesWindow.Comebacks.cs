using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

public partial class FinancesWindow
{
    private Tree _comebackHistory = null!;
    private Control _comebackSplit = null!;
    private ColumnChooser _comebackColumns = null!;
    private Label _comebackDetail = null!, _noComebacks = null!;
    private Action _showComebackPage = () => { };
    private Simulation? _comebackSim;
    private int _indexedHistory;
    private int _selectedComeback = -1;

    private Control BuildComebackHistory()
    {
        _comebackHistory = Ui.DataList("comebacks", ["Date", "Incident"], [126, 480], new Vector2(650, 236),
            () => { _indexedHistory = 0; RefreshComebacks(_session.Sim); }, out _comebackColumns);
        _comebackHistory.ItemSelected += () =>
        {
            _selectedComeback = _comebackHistory.GetSelected()?.GetMetadata(0).AsInt32() ?? -1;
            ShowComebackDetail();
        };
        _noComebacks = Ui.Text("New warranty claims, goodwill decisions and state complaints appear here.", 650, UiTheme.Muted, 14);
        _comebackDetail = Ui.Text("", 625, null, 14);
        var policies = Ui.Button("Review store policies", () =>
            _session.FollowLink("finances", "policies", () => _session.ShowPoliciesTab("Selling")),
            "The Selling tab has warranty defaults and the goodwill limit.");
        _comebackSplit = Ui.VerticalSplit(_comebackHistory, Ui.Callout(_comebackDetail, UiTheme.Accent),
            preferredBottomHeight: 120, topMinHeight: 110, bottomMinHeight: 64);
        var container = Ui.Column(8, Ui.Row(10, Ui.Label("Comebacks", UiTheme.Accent, 20), policies), _noComebacks, _comebackSplit);
        container.SizeFlagsVertical = SizeFlags.ExpandFill;
        return container;
    }

    public void ShowComebacks()
    {
        _showComebackPage();
        RefreshComebacks(_session.Sim);
        if (_comebackHistory.GetRoot()?.GetChildren().MaxBy(row => row.GetMetadata(0).AsInt32()) is { } latest)
        {
            latest.Select(0);
            Ui.RevealListRow(_comebackHistory, latest.GetMetadata(0));
        }
        ShowComebackDetail();
    }

    private void RefreshComebacks(Simulation sim)
    {
        if (!ReferenceEquals(_comebackSim, sim))
        {
            _comebackSim = sim;
            _indexedHistory = 0;
            _selectedComeback = -1;
            _comebackHistory.Clear();
        }

        var history = sim.State.WorldHistory;
        var root = _comebackHistory.GetRoot() ?? _comebackHistory.CreateItem();
        for (; _indexedHistory < history.Count; _indexedHistory++)
        {
            var entry = history[_indexedHistory];
            if (entry.Category != Comebacks.HistoryCategory) continue;
            var item = _comebackHistory.CreateItem(root, 0);
            item.SetMetadata(0, _indexedHistory);
            _comebackColumns.Set(item, 0, LoanDetails.DayText(sim, entry.Day), sortValue: entry.Day);
            _comebackColumns.Set(item, 1, entry.Headline, tip: entry.Headline);
            if (_indexedHistory == _selectedComeback) item.Select(0);
        }
        bool hasIncidents = root.GetFirstChild() is not null;
        _noComebacks.Visible = !hasIncidents;
        _comebackSplit.Visible = hasIncidents;
        _comebackHistory.Visible = hasIncidents;
        if (hasIncidents && _comebackHistory.GetSelected() is null) root.GetFirstChild().Select(0);
        Ui.RestoreTableSelection(_comebackHistory);
        ShowComebackDetail();
    }

    private void ShowComebackDetail()
    {
        var selected = _comebackHistory.GetSelected();
        _comebackDetail.GetParent<Control>().Visible = selected is not null;
        if (selected is null) return;
        int index = selected.GetMetadata(0).AsInt32();
        var entry = _session.Sim.State.WorldHistory[index];
        _comebackDetail.Text = entry.Headline + "\n" + entry.Detail;
    }
}
