using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Software Inc-style analytics hub: KPI cards with sparklines, interactive multi-series financial trends,
/// exportable multi-month P&amp;L and cash-flow spreadsheets, conversion funnels, segment ROI, loan portfolio,
/// and staff contribution tables.
/// </summary>
public sealed partial class AnalyticsWindow : HudWindow
{
    private static readonly (string Label, int? Days)[] Ranges =
    [
        ("14d", 14),
        ("30d", 30),
        ("90d", 90),
        ("All", null),
    ];

    private GameSession _session = null!;
    private TabContainer _tabs = null!;
    private Label _subtitle = null!;
    private readonly Button[] _rangeButtons = new Button[Ranges.Length];
    private int _rangeIndex = 1; // 30d default

    private readonly record struct DirtyKey(
        int Today,
        int Hour,
        int Entries,
        int Disposals,
        int Departures,
        int Staff,
        int Cars,
        int CitySales,
        int Tab,
        int Range,
        bool SheetCashMode,
        int SheetMonths,
        int DealFilter,
        string DealSearch,
        int CreditMode,
        int CityChartMode,
        int DemoChartMode,
        int CityDistrictFilter,
        int CityStatusFilter,
        bool ShowCash,
        bool ShowWorth,
        bool ShowDebt,
        bool ShowStock);

    private Simulation? _lastSim;
    private DirtyKey? _dirtyKey;

    public int ActiveTab => _tabs?.CurrentTab ?? 0;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Analytics & Reports", new Vector2(1010, 565));

        var rangeRow = Ui.Row(4);
        var rangeGroup = new ButtonGroup();
        for (int i = 0; i < Ranges.Length; i++)
        {
            int idx = i;
            var btn = UiTheme.Tab(new Button { Text = Ranges[i].Label, ButtonGroup = rangeGroup, TooltipText = $"Show {Ranges[i].Label} window" });
            btn.CustomMinimumSize = new Vector2(48, 0);
            btn.Pressed += () => { _rangeIndex = idx; Invalidate(); Refresh(); };
            _rangeButtons[i] = btn;
            rangeRow.AddChild(btn);
        }
        _rangeButtons[_rangeIndex].SetPressedNoSignal(true);

        _subtitle = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _subtitle.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _subtitle.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        var openMoneyBtn = UiTheme.Ghost(Ui.Button("Open Money (F)", () => _session.FollowLink("analytics", "finances", () => _session.ShowWindow("finances"))));
        Body.AddChild(Ui.Row(10, _subtitle, rangeRow, openMoneyBtn));

        _tabs = new TabContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _tabs.AddChild(BuildOverviewTab());
        _tabs.AddChild(BuildFinancialSheetTab());
        _tabs.AddChild(BuildSalesFunnelTab());
        _tabs.AddChild(BuildCreditStaffTab());
        _tabs.AddChild(BuildCityDemographicsTab());
        _tabs.TabChanged += _ => { Refresh(); FitVisibleTableColumns(); };
        Body.AddChild(_tabs);

        session.SimulationReplaced += () =>
        {
            _lastSim = null;
            _dirtyKey = null;
            _selectedDealBuyerId = 0;
            _selectedDealModelId = string.Empty;
            _selectedStaffId = 0;
            _selectedStaffProfileId = 0;
            _selectedCitizenProfileId = 0;
            if (_dealSearch is not null) _dealSearch.Text = string.Empty;
        };

        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--analytics-tab=", StringComparison.Ordinal)) is { } arg
            && int.TryParse(arg["--analytics-tab=".Length..], out int startTab))
        {
            ShowTab(startTab);
        }
    }

    public void ShowTab(int index)
    {
        if (_tabs is null) return;
        _tabs.CurrentTab = Math.Clamp(index, 0, _tabs.GetTabCount() - 1);
        Invalidate();
        Refresh();
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        int tab = _tabs.CurrentTab;
        int range = _rangeIndex;
        return () =>
        {
            _rangeIndex = range;
            _rangeButtons[range].SetPressedNoSignal(true);
            _tabs.CurrentTab = tab;
            Invalidate();
            Refresh();
        };
    }

    private void Invalidate() => _dirtyKey = null;

    protected override void Refresh()
    {
        var sim = _session.Sim;
        int tab = _tabs.CurrentTab;
        var key = new DirtyKey(
            sim.Today,
            sim.Clock.Hour,
            sim.Ledger.Entries.Count,
            sim.Ledger.Disposals.Count,
            sim.State.ShopperDepartures.Count,
            sim.Staff.Count,
            sim.Cars.Count,
            sim.City.CumulativeDealerSales + sim.City.CumulativeRivalSales,
            tab,
            _rangeIndex,
            _sheetCashMode,
            _sheetMonths,
            _dealFilter?.Selected ?? 0,
            _dealSearch?.Text ?? string.Empty,
            _creditChartMode,
            _cityChartMode,
            _demoChartMode,
            _cityDistrictFilter?.Selected ?? 0,
            _cityStatusFilter?.Selected ?? 0,
            _showCash?.ButtonPressed ?? true,
            _showWorth?.ButtonPressed ?? true,
            _showDebt?.ButtonPressed ?? true,
            _showStock?.ButtonPressed ?? false);

        if (ReferenceEquals(sim, _lastSim) && _dirtyKey == key)
        {
            return;
        }

        _lastSim = sim;
        _dirtyKey = key;

        int? windowDays = Ranges[_rangeIndex].Days;
        var date = sim.Clock.CurrentDate;
        var balance = DealershipAnalytics.BuildBalanceSheet(sim);
        _subtitle.Text = $"{date.FullMonthName} · Day {sim.Today + 1} · Cash {Ui.Money(sim.Ledger.Cash)} · Net worth {Ui.SignedMoney(balance.NetWorth)} · Credit {sim.Ledger.CreditScore} ({BankLoans.CreditRating(sim.Ledger.CreditScore)})";

        switch (tab)
        {
            case 0: RefreshOverviewTab(sim, windowDays); break;
            case 1: RefreshFinancialSheetTab(sim, balance); break;
            case 2: RefreshSalesFunnelTab(sim, windowDays); break;
            case 3: RefreshCreditStaffTab(sim, windowDays); break;
            case 4: RefreshCityDemographicsTab(sim, windowDays); break;
        }
    }
}
