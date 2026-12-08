using System.Globalization;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

public sealed partial class AnalyticsWindow
{
    private readonly record struct KpiCardWidgets(Label Value, Label Delta, SparklineControl Sparkline);

    // Tab 1: Overview & Trends
    private KpiCardWidgets[] _kpiCards = [];
    private CheckBox _showCash = null!, _showWorth = null!, _showDebt = null!, _showStock = null!;
    private LineChartControl _overviewLineChart = null!;
    private BarChartControl _monthlyCompareChart = null!;
    private DonutChartControl _expenseDonut = null!;
    private Label _expenseMixTitle = null!;

    // Tab 2: Financial Sheet
    private bool _sheetCashMode;
    private int _sheetMonths = 6;
    private Button _sheetPnlBtn = null!, _sheetCashBtn = null!, _sheet6Btn = null!, _sheet12Btn = null!;
    private Tree _sheetTree = null!;
    private Label _sheetHint = null!;
    private StackedBalanceBarControl _balanceBar = null!;
    private MonthlySpreadsheet? _lastSpreadsheet;

    // Tab 3: Sales & Funnel
    private Label _funnelSummary = null!;
    private BarChartControl _funnelBarChart = null!;
    private BarChartControl _segmentBarChart = null!;
    private Tree _segmentTree = null!;
    private ColumnChooser _segmentCols = null!;
    private IReadOnlyList<SegmentPerformanceRow> _lastSegments = [];
    private OptionButton _dealFilter = null!;
    private LineEdit _dealSearch = null!;
    private Tree _dealTree = null!;
    private ColumnChooser _dealCols = null!;
    private IReadOnlyList<CarDisposal> _lastDeals = [];
    private Button _dealBuyerBtn = null!, _dealModelBtn = null!;
    private int _selectedDealBuyerId;
    private string _selectedDealModelId = string.Empty;

    // Tab 4: Credit, Loans & Staff
    private int _creditChartMode;
    private Button _creditChartBtn = null!, _debtChartBtn = null!;
    private LineChartControl _creditLineChart = null!;
    private DonutChartControl _loanPortfolioDonut = null!;
    private Label _loanPortfolioSummary = null!;
    private Label _revenueMixTitle = null!;
    private DonutChartControl _revenueMixDonut = null!;
    private Tree _staffTree = null!;
    private ColumnChooser _staffCols = null!;
    private IReadOnlyList<StaffPerformanceRow> _lastStaff = [];
    private Button _openStaffBtn = null!, _openStaffWikiBtn = null!;
    private int _selectedStaffId;
    private int _selectedStaffProfileId;

    private static ScrollContainer WrapScroll(Control inner)
    {
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        inner.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(inner);
        return scroll;
    }

    // ========================================================================= Tab 1: Overview & Trends

    private Control BuildOverviewTab()
    {
        var kpiRow = Ui.Row(8);
        string[] titles = ["Net worth", "Cash", "Month net profit", "Shopper conv.", "Business credit", "Avg retail profit"];
        _kpiCards = new KpiCardWidgets[titles.Length];
        for (int i = 0; i < titles.Length; i++)
        {
            var titleLbl = Ui.Label(titles[i], UiTheme.Muted, 12);
            var valLbl = Ui.Label("—", UiTheme.TextPrimary, 19);
            var deltaLbl = Ui.Label("", UiTheme.Muted, 11);
            var spark = new SparklineControl();
            var card = Ui.Callout(Ui.Column(2, titleLbl, valLbl, deltaLbl, spark), UiTheme.PanelBorder);
            card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            kpiRow.AddChild(card);
            _kpiCards[i] = new KpiCardWidgets(valLbl, deltaLbl, spark);
        }

        _showCash = new CheckBox { Text = "Cash", ButtonPressed = true, FocusMode = FocusModeEnum.None };
        _showWorth = new CheckBox { Text = "Net worth", ButtonPressed = true, FocusMode = FocusModeEnum.None };
        _showDebt = new CheckBox { Text = "Total debt", ButtonPressed = true, FocusMode = FocusModeEnum.None };
        _showStock = new CheckBox { Text = "Inventory cost", ButtonPressed = false, FocusMode = FocusModeEnum.None };
        foreach (var cb in new[] { _showCash, _showWorth, _showDebt, _showStock })
        {
            cb.Toggled += _ => { Invalidate(); Refresh(); };
        }

        _overviewLineChart = new LineChartControl(minHeight: 205);

        _monthlyCompareChart = new BarChartControl(minHeight: 180);
        _expenseDonut = new DonutChartControl(minHeight: 180);
        _expenseMixTitle = Ui.Label("Expense mix", UiTheme.Accent, 14);
        var expBox = Ui.Column(4, _expenseMixTitle, _expenseDonut);
        expBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        expBox.SizeFlagsVertical = SizeFlags.ExpandFill;

        var bottomGrid = Ui.Row(10,
            ExpandedCard("Monthly profit vs costs", _monthlyCompareChart),
            expBox);

        var content = Ui.Column(8,
            kpiRow,
            Ui.Row(14, Ui.Label("Balance & equity trajectory", UiTheme.Accent, 15), _showCash, _showWorth, _showDebt, _showStock),
            _overviewLineChart,
            bottomGrid);

        var tab = WrapScroll(content);
        tab.Name = "Overview & Trends";
        return tab;
    }

    private static Control ExpandedCard(string title, Control child)
    {
        var box = Ui.Column(4, Ui.Label(title, UiTheme.Accent, 14), child);
        box.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.SizeFlagsVertical = SizeFlags.ExpandFill;
        return box;
    }

    private void RefreshOverviewTab(Simulation sim, int? windowDays)
    {
        var timeline = DealershipAnalytics.BuildTimeline(sim, windowDays);
        var kpis = DealershipAnalytics.BuildKpis(sim, windowDays);
        string rangeLabel = Ranges[_rangeIndex].Label;

        // KPI 0: Net Worth
        _kpiCards[0].Value.Text = Ui.Money(kpis.NetWorth);
        _kpiCards[0].Value.Modulate = kpis.NetWorth >= 0 ? UiTheme.Positive : UiTheme.Negative;
        _kpiCards[0].Delta.Text = $"{Ui.SignedMoney(kpis.NetWorthDeltaPeriod)} ({rangeLabel})";
        _kpiCards[0].Delta.Modulate = kpis.NetWorthDeltaPeriod >= 0 ? UiTheme.Positive : UiTheme.Negative;
        _kpiCards[0].Sparkline.SetValues(timeline.Select(s => (double)s.NetWorth).ToArray());

        // KPI 1: Cash
        _kpiCards[1].Value.Text = Ui.Money(kpis.Cash);
        _kpiCards[1].Value.Modulate = kpis.Cash >= 0 ? Colors.White : UiTheme.Negative;
        _kpiCards[1].Delta.Text = $"{Ui.SignedMoney(kpis.CashDeltaPeriod)} ({rangeLabel})";
        _kpiCards[1].Delta.Modulate = kpis.CashDeltaPeriod >= 0 ? UiTheme.Positive : UiTheme.Negative;
        _kpiCards[1].Sparkline.SetValues(timeline.Select(s => (double)s.Cash).ToArray());

        // KPI 2: Month profit
        long monthDelta = kpis.MonthProfit - kpis.PrevMonthProfit;
        _kpiCards[2].Value.Text = Ui.SignedMoney(kpis.MonthProfit);
        _kpiCards[2].Value.Modulate = kpis.MonthProfit >= 0 ? UiTheme.Positive : UiTheme.Negative;
        _kpiCards[2].Delta.Text = sim.Calendar.MonthIndexOf(sim.Today) > 0
            ? $"vs last mo {Ui.SignedMoney(monthDelta)}"
            : $"{kpis.MonthRetailSold} retail this mo";
        _kpiCards[2].Delta.Modulate = UiTheme.Muted;
        _kpiCards[2].Sparkline.SetValues(timeline.Select(s => (double)s.NetProfitToday).ToArray());

        // KPI 3: Conversion
        _kpiCards[3].Value.Text = kpis.RetailSoldWindow + kpis.WalkoutsWindow > 0 ? $"{kpis.ConversionRatePct:0.0}%" : "—";
        _kpiCards[3].Value.Modulate = kpis.ConversionRatePct >= 25 ? UiTheme.Positive : UiTheme.Mixed;
        _kpiCards[3].Delta.Text = $"{kpis.RetailSoldWindow} sold / {kpis.WalkoutsWindow} left";
        _kpiCards[3].Sparkline.SetValues(timeline.Select(s => (double)s.RetailSoldToday).ToArray());

        // KPI 4: Business Credit
        _kpiCards[4].Value.Text = $"{kpis.CreditScore}";
        _kpiCards[4].Value.Modulate = UiTheme.Rate((kpis.CreditScore - 300) / 550.0);
        _kpiCards[4].Delta.Text = $"{kpis.CreditRating} · {kpis.FloorplanUtilizationPct:0}% line used";
        _kpiCards[4].Sparkline.SetValues(timeline.Select(s => (double)s.CreditScore).ToArray());

        // KPI 5: Avg retail profit
        _kpiCards[5].Value.Text = kpis.TotalRetailSold > 0 ? Ui.SignedMoney(kpis.AvgRetailProfit) : "—";
        _kpiCards[5].Value.Modulate = kpis.AvgRetailProfit >= 0 ? UiTheme.Positive : UiTheme.Negative;
        _kpiCards[5].Delta.Text = kpis.TotalRetailSold > 0
            ? $"{kpis.AvgMarginPct:0.0}% margin · {kpis.AvgDaysToSell:0.0}d turn"
            : "No retail sales yet";
        _kpiCards[5].Sparkline.SetValues(timeline.Select(s => (double)s.GrossCarProfitToday).ToArray());

        // Main Line Chart
        string[] xLabels = timeline.Select(s => sim.Calendar.DateOf(s.DayIndex).FormatCompact(sim.Calendar.DaysPerMonth)).ToArray();
        var series = new List<ChartSeries>
        {
            new("Net worth", UiTheme.Accent, timeline.Select(s => (double)s.NetWorth).ToArray(), AreaFill: true, Visible: _showWorth.ButtonPressed),
            new("Cash", UiTheme.Positive, timeline.Select(s => (double)s.Cash).ToArray(), AreaFill: false, Visible: _showCash.ButtonPressed),
            new("Total debt", UiTheme.Negative, timeline.Select(s => (double)s.TotalLiabilities).ToArray(), AreaFill: false, Visible: _showDebt.ButtonPressed),
            new("Inventory cost", ChartPalette.SkyBlue, timeline.Select(s => (double)s.InventoryCost).ToArray(), AreaFill: false, Visible: _showStock.ButtonPressed),
        };
        _overviewLineChart.SetData(xLabels, series, FormatCompactMoney);

        // Grouped Monthly Profit vs Costs
        var monthly = DealershipAnalytics.BuildMonthlyComparison(sim, maxMonths: 6);
        _monthlyCompareChart.SetGroupedBars(
            monthly.Select(m => m.Label).ToArray(),
            [
                new GroupedBarSeries("Car gross", ChartPalette.SkyBlue, monthly.Select(m => (double)m.GrossCarProfit).ToArray()),
                new GroupedBarSeries("Running costs", UiTheme.Negative, monthly.Select(m => (double)m.OperatingCosts).ToArray()),
                new GroupedBarSeries("Net profit", UiTheme.Positive, monthly.Select(m => (double)m.NetProfit).ToArray()),
            ],
            FormatCompactMoney);

        // Expense Breakdown Donut
        _expenseMixTitle.Text = $"Expense mix ({rangeLabel})";
        var expenses = DealershipAnalytics.BuildExpenseBreakdown(sim, windowDays);
        long expTotal = expenses.Sum(x => x.Amount);
        _expenseDonut.SetSlices(
            "Expenses",
            Ui.Money(expTotal),
            expenses.Select(x => new DonutSliceEntry(x.Label, x.Amount, Ui.Money(x.Amount), x.SharePct, ChartPalette.ForSliceKey(x.ColorKey))).ToList(),
            $"No expenses in {rangeLabel}.");
    }

    // ========================================================================= Tab 2: Financial Sheet

    private Control BuildFinancialSheetTab()
    {
        var modeGroup = new ButtonGroup();
        _sheetPnlBtn = UiTheme.Tab(new Button { Text = "P&L & Summary", ButtonGroup = modeGroup });
        _sheetCashBtn = UiTheme.Tab(new Button { Text = "Full Cash Ledger", ButtonGroup = modeGroup });
        _sheetPnlBtn.SetPressedNoSignal(true);
        _sheetPnlBtn.Pressed += () => { _sheetCashMode = false; Invalidate(); Refresh(); };
        _sheetCashBtn.Pressed += () => { _sheetCashMode = true; Invalidate(); Refresh(); };

        var spanGroup = new ButtonGroup();
        _sheet6Btn = UiTheme.Tab(new Button { Text = "6 Months", ButtonGroup = spanGroup });
        _sheet12Btn = UiTheme.Tab(new Button { Text = "12 Months", ButtonGroup = spanGroup });
        _sheet6Btn.SetPressedNoSignal(true);
        _sheet6Btn.Pressed += () => { _sheetMonths = 6; Invalidate(); Refresh(); };
        _sheet12Btn.Pressed += () => { _sheetMonths = 12; Invalidate(); Refresh(); };

        var copyBtn = Ui.Button("Copy TSV (Excel / Sheets)", () =>
        {
            if (_lastSpreadsheet is null) return;
            DisplayServer.ClipboardSet(_lastSpreadsheet.ToTsv());
            _session.Notify("Copied financial spreadsheet to clipboard as TSV.");
        });

        _sheetHint = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _sheetTree = new Tree
        {
            HideRoot = true,
            ColumnTitlesVisible = true,
            SelectMode = Tree.SelectModeEnum.Row,
            CustomMinimumSize = new Vector2(900, 290),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            AllowSearch = false,
            ScrollHorizontalEnabled = true,
        };
        _balanceBar = new StackedBalanceBarControl();

        var content = Ui.Column(8,
            Ui.Row(10, _sheetPnlBtn, _sheetCashBtn, new VSeparator(), _sheet6Btn, _sheet12Btn,
                new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }, copyBtn),
            _sheetHint,
            _sheetTree,
            Ui.Label("Live Balance Sheet (Assets vs Liabilities)", UiTheme.Accent, 14),
            _balanceBar);

        var tab = WrapScroll(content);
        tab.Name = "Financial Sheet";
        return tab;
    }

    private void RefreshFinancialSheetTab(Simulation sim, BalanceSheetSummary balance)
    {
        var sheet = DealershipAnalytics.BuildMonthlySpreadsheet(sim, _sheetMonths, _sheetCashMode);
        _lastSpreadsheet = sheet;
        _sheetHint.Text = _sheetCashMode
            ? "Cash ledger flows by calendar month (negative numbers are cash spent; Copy TSV exports every column)."
            : "Monthly P&L recognizes car profit on disposal/sale day; cash balance & net worth show month-end snapshots.";

        int monthCols = sheet.MonthHeaders.Count;
        int totalCols = 1 + monthCols + 2; // Category + Months + Total + Share %
        _sheetTree.Clear();
        _sheetTree.Columns = totalCols;
        _sheetTree.SetColumnTitle(0, "Category");
        _sheetTree.SetColumnExpand(0, true);
        _sheetTree.SetColumnCustomMinimumWidth(0, 210);
        _sheetTree.SetColumnTitleAlignment(0, HorizontalAlignment.Left);

        for (int m = 0; m < monthCols; m++)
        {
            int c = 1 + m;
            _sheetTree.SetColumnTitle(c, sheet.MonthHeaders[m]);
            _sheetTree.SetColumnExpand(c, false);
            _sheetTree.SetColumnCustomMinimumWidth(c, 92);
            _sheetTree.SetColumnTitleAlignment(c, HorizontalAlignment.Right);
        }

        _sheetTree.SetColumnTitle(1 + monthCols, "Total");
        _sheetTree.SetColumnExpand(1 + monthCols, false);
        _sheetTree.SetColumnCustomMinimumWidth(1 + monthCols, 102);
        _sheetTree.SetColumnTitleAlignment(1 + monthCols, HorizontalAlignment.Right);

        _sheetTree.SetColumnTitle(2 + monthCols, "Share %");
        _sheetTree.SetColumnExpand(2 + monthCols, false);
        _sheetTree.SetColumnCustomMinimumWidth(2 + monthCols, 72);
        _sheetTree.SetColumnTitleAlignment(2 + monthCols, HorizontalAlignment.Right);

        var root = _sheetTree.CreateItem();
        foreach (var row in sheet.Rows)
        {
            var item = _sheetTree.CreateItem(root);
            item.SetText(0, row.Label);
            item.SetCustomColor(0, row.IsSummary ? UiTheme.Accent : UiTheme.TextPrimary);
            if (row.IsSummary) item.SetCustomBgColor(0, UiTheme.Raised with { A = 0.5f });

            void SetNum(int col, long val)
            {
                string txt = row.IsCount ? val.ToString("N0", Ui.Culture) : Ui.SignedMoney(val);
                item.SetText(col, txt);
                item.SetTextAlignment(col, HorizontalAlignment.Right);
                var clr = row.IsCount
                    ? UiTheme.TextPrimary
                    : val > 0 ? UiTheme.Positive : val < 0 ? UiTheme.Negative : UiTheme.Muted;
                item.SetCustomColor(col, clr);
                if (row.IsSummary) item.SetCustomBgColor(col, UiTheme.Raised with { A = 0.5f });
            }

            for (int m = 0; m < monthCols; m++)
            {
                SetNum(1 + m, m < row.MonthValues.Count ? row.MonthValues[m] : 0);
            }
            SetNum(1 + monthCols, row.Total);

            int shareCol = 2 + monthCols;
            item.SetText(shareCol, row.SharePct is { } pct ? $"{pct:0.0}%" : string.Empty);
            item.SetTextAlignment(shareCol, HorizontalAlignment.Right);
            item.SetCustomColor(shareCol, UiTheme.Muted);
            if (row.IsSummary) item.SetCustomBgColor(shareCol, UiTheme.Raised with { A = 0.5f });
        }

        _balanceBar.SetBalance(balance);
    }

    // ========================================================================= Tab 3: Sales & Funnel

    private Control BuildSalesFunnelTab()
    {
        _funnelSummary = Ui.Label(string.Empty, UiTheme.TextPrimary, 14);
        _funnelBarChart = new BarChartControl(minHeight: 165);
        _segmentBarChart = new BarChartControl(minHeight: 165);

        var funnelCol = Ui.Column(4, Ui.Label("Shopper Conversion & Walkout Reasons", UiTheme.Accent, 14), _funnelSummary, _funnelBarChart);
        funnelCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var topCharts = Ui.Row(10, funnelCol, ExpandedCard("Total Profit by Body Segment", _segmentBarChart));

        _segmentTree = Ui.DataList(
            "analytics-segments",
            ["Segment", "Retail", "Wholesale", "Avg price", "Total profit", "Avg profit", "Margin", "Avg days", "In stock"],
            [140, 60, 78, 92, 102, 92, 72, 74, 68],
            new Vector2(920, 145),
            () => { Invalidate(); Refresh(); },
            out _segmentCols);
        var copySegmentsBtn = Ui.Button("Copy segments TSV", () =>
        {
            DisplayServer.ClipboardSet(DealershipAnalytics.SegmentRowsToTsv(_lastSegments));
            _session.Notify("Copied segment profitability table to clipboard.");
        });

        _dealFilter = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (string f in new[] { "All disposals", "Retail cash & finance", "Store loans only", "Wholesale & auction", "Theft & write-offs" })
        {
            _dealFilter.AddItem(f);
        }
        _dealFilter.ItemSelected += _ => { Invalidate(); Refresh(); };
        _dealSearch = new LineEdit { PlaceholderText = "Search car or buyer...", CustomMinimumSize = new Vector2(210, 0) };
        _dealSearch.TextChanged += _ => { Invalidate(); Refresh(); };
        var copyDealsBtn = Ui.Button("Copy deals TSV", () =>
        {
            DisplayServer.ClipboardSet(DealershipAnalytics.DealLedgerToTsv(_session.Sim, _lastDeals));
            _session.Notify("Copied filtered deal ledger to clipboard.");
        });

        _dealBuyerBtn = Ui.Button("View buyer in Wiki", () =>
        {
            if (_selectedDealBuyerId > 0)
            {
                _session.FollowLink("analytics", "catalog", () => _session.ShowWikiPage("person:" + _selectedDealBuyerId));
            }
        });
        _dealBuyerBtn.Visible = false;

        _dealModelBtn = Ui.Button("View model in Wiki", () =>
        {
            if (!string.IsNullOrEmpty(_selectedDealModelId))
            {
                _session.FollowLink("analytics", "catalog", () => _session.ShowWikiPage("model:" + _selectedDealModelId));
            }
        });
        _dealModelBtn.Visible = false;

        _dealTree = Ui.DataList(
            "analytics-deals",
            ["Date", "Type", "Car", "Buyer / Channel", "Days", "Price", "Cost", "Profit"],
            [86, 86, 220, 150, 56, 88, 88, 92],
            new Vector2(920, 175),
            () => { Invalidate(); Refresh(); },
            out _dealCols);
        _dealTree.ItemSelected += OnDealSelected;

        var content = Ui.Column(8,
            topCharts,
            Ui.Row(8, Ui.Label("Segment Performance", UiTheme.Accent, 14), new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }, copySegmentsBtn),
            _segmentTree,
            Ui.Row(8, Ui.Label("Deal & Disposal Ledger", UiTheme.Accent, 14), _dealFilter, _dealSearch,
                new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }, _dealBuyerBtn, _dealModelBtn, copyDealsBtn),
            _dealTree);

        var tab = WrapScroll(content);
        tab.Name = "Sales & Funnel";
        return tab;
    }

    private void OnDealSelected()
    {
        if (_dealTree.GetSelected() is not { } item)
        {
            _selectedDealBuyerId = 0;
            _selectedDealModelId = string.Empty;
        }
        else
        {
            int idx = item.GetMetadata(0).AsInt32();
            var d = idx >= 0 && idx < _lastDeals.Count ? _lastDeals[idx] : null;
            _selectedDealBuyerId = d is { BuyerPersonId: > 0 } && _session.Sim.State.PeopleRegistry.ContainsKey(d.BuyerPersonId) ? d.BuyerPersonId : 0;
            _selectedDealModelId = d?.ModelId ?? string.Empty;
        }
        _dealBuyerBtn.Visible = _selectedDealBuyerId > 0;
        _dealModelBtn.Visible = !string.IsNullOrEmpty(_selectedDealModelId);
    }

    private void RefreshSalesFunnelTab(Simulation sim, int? windowDays)
    {
        var funnel = DealershipAnalytics.BuildConversionFunnel(sim, windowDays);
        _funnelSummary.Text = funnel.TotalShoppers > 0
            ? $"{funnel.RetailSold} bought  ·  {funnel.Walkouts} walked out  ·  {funnel.ConversionPct:0.0}% conversion ({Ranges[_rangeIndex].Label})"
            : "No shopper traffic completed yet in this window.";
        _funnelBarChart.SetHorizontalBars(
            funnel.Reasons.Select(r => new HorizontalBarEntry(r.Reason, r.Count, $"{r.Count} ({r.SharePct:0}%)", UiTheme.Accent)).ToList(),
            "No shopper walkouts recorded in this window.");

        var segments = DealershipAnalytics.BuildSegmentBreakdown(sim);
        _lastSegments = segments;
        _segmentBarChart.SetHorizontalBars(
            segments.Take(7).Select(s => new HorizontalBarEntry(
                s.Segment,
                s.TotalProfit,
                Ui.SignedMoney(s.TotalProfit),
                s.TotalProfit >= 0 ? UiTheme.Positive : UiTheme.Negative)).ToList(),
            "Sell or stock cars to compare vehicle segments.");

        _segmentTree.Clear();
        var sRoot = _segmentTree.CreateItem();
        for (int i = 0; i < segments.Count; i++)
        {
            var r = segments[i];
            var item = _segmentTree.CreateItem(sRoot);
            item.SetMetadata(0, r.Segment);
            _segmentCols.Set(item, 0, r.Segment);
            _segmentCols.Set(item, 1, r.RetailSold.ToString(CultureInfo.InvariantCulture), sortValue: r.RetailSold);
            _segmentCols.Set(item, 2, r.WholesaleSold.ToString(CultureInfo.InvariantCulture), sortValue: r.WholesaleSold);
            _segmentCols.Set(item, 3, r.RetailSold > 0 ? Ui.Money(r.AvgSalePrice) : "—", sortValue: r.AvgSalePrice);
            _segmentCols.Set(item, 4, Ui.SignedMoney(r.TotalProfit), r.TotalProfit >= 0 ? UiTheme.Positive : UiTheme.Negative, sortValue: r.TotalProfit);
            _segmentCols.Set(item, 5, Ui.SignedMoney(r.AvgProfit), r.AvgProfit >= 0 ? UiTheme.Positive : UiTheme.Negative, sortValue: r.AvgProfit);
            _segmentCols.Set(item, 6, $"{r.AvgMarginPct:0.0}%", sortValue: r.AvgMarginPct);
            _segmentCols.Set(item, 7, $"{r.AvgDaysInStock:0.0}d", sortValue: r.AvgDaysInStock);
            _segmentCols.Set(item, 8, r.InStockNow.ToString(CultureInfo.InvariantCulture), sortValue: r.InStockNow);
        }

        int filterIdx = _dealFilter.Selected;
        string query = _dealSearch.Text.Trim();
        var filtered = sim.Ledger.Disposals
            .Reverse()
            .Where(d => filterIdx switch
            {
                1 => d.Kind == DisposalKind.Retail,
                2 => d.Kind == DisposalKind.Retail && d.OnStoreLoan,
                3 => d.Kind is DisposalKind.Wholesale or DisposalKind.Auction or DisposalKind.Returned,
                4 => d.Kind is DisposalKind.Stolen or DisposalKind.WriteOff,
                _ => true,
            })
            .Where(d => string.IsNullOrEmpty(query)
                        || d.Description.Contains(query, StringComparison.OrdinalIgnoreCase)
                        || d.BuyerName.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Take(200)
            .ToList();
        _lastDeals = filtered;

        _dealTree.Clear();
        var dRoot = _dealTree.CreateItem();
        for (int i = 0; i < filtered.Count; i++)
        {
            var d = filtered[i];
            var item = _dealTree.CreateItem(dRoot);
            item.SetMetadata(0, i);
            string date = sim.Calendar.DateOf(d.DayIndex).FormatCompact(sim.Calendar.DaysPerMonth);
            string kind = d.Kind switch
            {
                DisposalKind.Retail when d.OnStoreLoan => "Store loan",
                DisposalKind.Retail => "Retail",
                DisposalKind.Wholesale => "Wholesale",
                DisposalKind.Auction => "Auction",
                DisposalKind.Returned => "Arbitration",
                DisposalKind.Stolen => "Stolen",
                DisposalKind.WriteOff => "Write-off",
                _ => d.Kind.ToString(),
            };
            string who = !string.IsNullOrEmpty(d.BuyerName)
                ? d.BuyerName
                : d.Kind is DisposalKind.Wholesale or DisposalKind.Auction ? "Dealer / Auction" : "—";
            _dealCols.Set(item, 0, date, sortValue: d.DayIndex);
            _dealCols.Set(item, 1, kind);
            _dealCols.Set(item, 2, d.Description);
            _dealCols.Set(item, 3, who);
            _dealCols.Set(item, 4, d.DaysInStock.ToString(CultureInfo.InvariantCulture), sortValue: d.DaysInStock);
            _dealCols.Set(item, 5, Ui.Money(d.Price), sortValue: d.Price);
            _dealCols.Set(item, 6, Ui.Money(d.Invested), sortValue: d.Invested);
            _dealCols.Set(item, 7, Ui.SignedMoney(d.Profit), d.Profit >= 0 ? UiTheme.Positive : UiTheme.Negative, sortValue: d.Profit);
        }
        OnDealSelected();
    }

    // ========================================================================= Tab 4: Credit, Loans & Staff

    private Control BuildCreditStaffTab()
    {
        var chartGroup = new ButtonGroup();
        _creditChartBtn = UiTheme.Tab(new Button { Text = "Credit Score & Reputation", ButtonGroup = chartGroup });
        _debtChartBtn = UiTheme.Tab(new Button { Text = "Debt vs Receivables", ButtonGroup = chartGroup });
        _creditChartBtn.SetPressedNoSignal(true);
        _creditChartBtn.Pressed += () => { _creditChartMode = 0; Invalidate(); Refresh(); };
        _debtChartBtn.Pressed += () => { _creditChartMode = 1; Invalidate(); Refresh(); };

        _creditLineChart = new LineChartControl(minHeight: 175);
        _loanPortfolioDonut = new DonutChartControl(minHeight: 165);
        _loanPortfolioSummary = Ui.Label(string.Empty, UiTheme.Muted, 13);
        _revenueMixDonut = new DonutChartControl(minHeight: 165);

        _staffTree = Ui.DataList(
            "analytics-staff",
            ["Staff member", "Role", "Skill", "Days", "Wage/day", "Est. wages", "Handled", "Gross profit", "Est. net", "Need %"],
            [140, 64, 58, 52, 74, 86, 70, 96, 92, 64],
            new Vector2(920, 160),
            () => { Invalidate(); Refresh(); },
            out _staffCols);
        _staffTree.ItemSelected += OnStaffSelected;

        _openStaffBtn = Ui.Button("Open in Staff", () =>
        {
            if (_selectedStaffId > 0) _session.FollowLink("analytics", "staff", () => _session.ShowStaff(_selectedStaffId));
        });
        _openStaffBtn.Visible = false;

        _openStaffWikiBtn = Ui.Button("View dossier in Wiki", () =>
        {
            if (_selectedStaffProfileId > 0) _session.FollowLink("analytics", "catalog", () => _session.ShowWikiPage("person:" + _selectedStaffProfileId));
        });
        _openStaffWikiBtn.Visible = false;

        var copyStaffBtn = Ui.Button("Copy staff TSV", () =>
        {
            DisplayServer.ClipboardSet(DealershipAnalytics.StaffRowsToTsv(_lastStaff));
            _session.Notify("Copied staff contribution spreadsheet to clipboard.");
        });

        var loanCol = Ui.Column(4, Ui.Label("Store Loan Portfolio (BHPH)", UiTheme.Accent, 14), _loanPortfolioSummary, _loanPortfolioDonut);
        loanCol.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _revenueMixTitle = Ui.Label("Revenue & Cash Inflow Mix", UiTheme.Accent, 14);
        var revBox = Ui.Column(4, _revenueMixTitle, _revenueMixDonut);
        revBox.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        revBox.SizeFlagsVertical = SizeFlags.ExpandFill;
        var content = Ui.Column(8,
            Ui.Row(8, Ui.Label("Credit & Leverage History", UiTheme.Accent, 14), _creditChartBtn, _debtChartBtn),
            _creditLineChart,
            Ui.Row(10, loanCol, revBox),
            Ui.Row(8, Ui.Label("Staff Productivity & Estimated ROI", UiTheme.Accent, 14),
                new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill }, _openStaffBtn, _openStaffWikiBtn, copyStaffBtn),
            _staffTree);

        var tab = WrapScroll(content);
        tab.Name = "Credit, Loans & Staff";
        return tab;
    }

    private void OnStaffSelected()
    {
        if (_staffTree.GetSelected() is not { } item)
        {
            _selectedStaffId = 0;
            _selectedStaffProfileId = 0;
        }
        else
        {
            int staffId = item.GetMetadata(0).AsInt32();
            var row = _lastStaff.FirstOrDefault(s => s.StaffId == staffId);
            _selectedStaffId = row?.StaffId ?? 0;
            _selectedStaffProfileId = row?.PersonProfileId ?? 0;
        }
        _openStaffBtn.Visible = _selectedStaffId > 0;
        _openStaffWikiBtn.Visible = _selectedStaffProfileId > 0;
    }

    private void RefreshCreditStaffTab(Simulation sim, int? windowDays)
    {
        var timeline = DealershipAnalytics.BuildTimeline(sim, windowDays);
        string[] xLabels = timeline.Select(s => sim.Calendar.DateOf(s.DayIndex).FormatCompact(sim.Calendar.DaysPerMonth)).ToArray();

        if (_creditChartMode == 0)
        {
            // Normalize reputation to 300..850 visual equivalence on second scale? Better: plot Credit Score directly on 300..850, and scaled Rep (0..100 -> 300 + rep*5.5) or keep Reputation % separately if scaled clearly.
            // Even clearer: plot Credit Score (300..850) as primary line, and Credit Score axis 300..850 with Rep (0..100 scaled * 8.5)! Or single Credit Score + Floorplan Utilization %?
            // Let's keep Credit Score cleanly as exact 300..850 series so tooltip & axis never mislead!
            _creditLineChart.SetData(
                xLabels,
                [new ChartSeries("Business Credit", UiTheme.Accent, timeline.Select(s => (double)s.CreditScore).ToArray(), AreaFill: true)],
                v => $"{v:0}",
                fixedMinY: 300,
                fixedMaxY: 850);
        }
        else
        {
            _creditLineChart.SetData(
                xLabels,
                [
                    new ChartSeries("Car loan debt", UiTheme.Accent, timeline.Select(s => (double)s.FloorplanBalance).ToArray(), AreaFill: true),
                    new ChartSeries("Bank loans", UiTheme.Negative, timeline.Select(s => (double)s.BankLoanDebt).ToArray()),
                    new ChartSeries("Store loans owed to you", ChartPalette.Teal, timeline.Select(s => (double)s.StoreLoansReceivable).ToArray()),
                ],
                FormatCompactMoney);
        }

        var portfolio = DealershipAnalytics.BuildLoanPortfolio(sim);
        _loanPortfolioSummary.Text = portfolio.TotalLoans > 0
            ? $"{portfolio.TotalLoans} loans ({portfolio.ActiveApr:P1} APR) · Collected {Ui.Money(portfolio.TotalCollected)} · Owed {Ui.Money(portfolio.TotalReceivable)}"
              + (portfolio.TotalWrittenOff > 0 ? $" · Written off {Ui.Money(portfolio.TotalWrittenOff)}" : "")
            : "No store loans issued yet (enable Store loans in Policies to start BHPH lending).";

        var loanSlices = new List<DonutSliceEntry>();
        if (portfolio.TotalLoans > 0)
        {
            double tot = portfolio.TotalLoans;
            void AddSlice(string label, int count, Color color)
            {
                if (count <= 0) return;
                loanSlices.Add(new DonutSliceEntry(label, count, $"{count} loans", count * 100.0 / tot, color));
            }
            AddSlice("Paying on time", portfolio.OpenOnTime, ChartPalette.SkyBlue);
            AddSlice("Paid off", portfolio.PaidOff, UiTheme.Positive);
            AddSlice("Missed / late", portfolio.OpenBehind, UiTheme.Mixed);
            AddSlice("Being towed", portfolio.Towing, UiTheme.Accent);
            AddSlice("Repossessed", portfolio.Repossessed, ChartPalette.Peach);
            AddSlice("Lost / write-off", portfolio.Lost, UiTheme.Negative);
        }
        _loanPortfolioDonut.SetSlices("Loans", $"{portfolio.TotalLoans}", loanSlices, "No store loans yet.");

        _revenueMixTitle.Text = $"Revenue & Cash Inflow Mix ({Ranges[_rangeIndex].Label})";
        var revMix = DealershipAnalytics.BuildRevenueBreakdown(sim, windowDays);
        _revenueMixDonut.SetSlices(
            "Inflows",
            Ui.Money(revMix.Sum(r => r.Amount)),
            revMix.Select(r => new DonutSliceEntry(r.Label, r.Amount, Ui.Money(r.Amount), r.SharePct, ChartPalette.ForSliceKey(r.ColorKey))).ToList(),
            "No sales inflows yet in this window.");

        var staffRows = DealershipAnalytics.BuildStaffPerformance(sim);
        _lastStaff = staffRows;
        _staffTree.Clear();
        var root = _staffTree.CreateItem();
        foreach (var s in staffRows)
        {
            var item = _staffTree.CreateItem(root);
            item.SetMetadata(0, s.StaffId);
            _staffCols.Set(item, 0, s.Name);
            _staffCols.Set(item, 1, s.RoleLabel);
            _staffCols.Set(item, 2, $"{s.SkillScore}/100", UiTheme.Rate(s.SkillScore / 100.0), sortValue: s.SkillScore);
            _staffCols.Set(item, 3, s.DaysEmployed.ToString(CultureInfo.InvariantCulture), sortValue: s.DaysEmployed);
            _staffCols.Set(item, 4, Ui.Money(s.DailyWage), sortValue: s.DailyWage);
            _staffCols.Set(item, 5, Ui.Money(s.EstWagesPaid), sortValue: s.EstWagesPaid);
            _staffCols.Set(item, 6, s.HandledCount.ToString(CultureInfo.InvariantCulture), sortValue: s.HandledCount);
            _staffCols.Set(item, 7, s.Role == "salesperson" ? Ui.SignedMoney(s.GrossProfit) : "—", sortValue: s.GrossProfit);
            _staffCols.Set(item, 8, Ui.SignedMoney(s.EstNetContribution),
                s.EstNetContribution >= 0 ? UiTheme.Positive : UiTheme.Muted, sortValue: s.EstNetContribution);
            _staffCols.Set(item, 9, $"{s.LowestNeed:0}%", UiTheme.Rate(s.LowestNeed / 100.0), sortValue: s.LowestNeed);
        }
        OnStaffSelected();
    }

    private static string FormatCompactMoney(double value)
    {
        double abs = Math.Abs(value);
        string sign = value < 0 ? "-" : "";
        if (abs >= 1_000_000) return $"{sign}${abs / 1_000_000.0:0.0}M";
        if (abs >= 10_000) return $"{sign}${abs / 1_000.0:0.#}k";
        return $"{sign}${abs:N0}";
    }
}
