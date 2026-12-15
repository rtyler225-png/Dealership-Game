using DealershipTycoon.Game.Core;
using DealershipTycoon.Game.Rendering;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Sortable live database beside linked encyclopedia pages. Filters survive navigation and updates.</summary>
public partial class WikiWindow : HudWindow
{
    private const int PageSize = 100;
    private GameSession _session = null!;
    private Tree _table = null!;
    private ColumnChooser _columns = null!;
    private MultiPick<string> _picks = null!;
    private IReadOnlyList<WikiRow> _matchingRows = [];
    private RichTextLabel _articleTitle = null!, _page = null!;
    private ScrollContainer _articleScroll = null!;
    private Control _sidebar = null!, _comparisonFilters = null!, _yearFilter = null!, _figure = null!, _carPreview = null!;
    private HSplitContainer _databaseSplit = null!;
    private Label _figureCaption = null!;
    private OptionButton _categoryPicker = null!, _maker = null!, _body = null!, _production = null!, _peopleRole = null!;
    private LineEdit _search = null!, _wikiSearch = null!;
    private SpinBox _from = null!, _to = null!;
    private Label _results = null!;
    private Button _back = null!, _databaseToggle = null!, _previous = null!, _next = null!, _copyPicked = null!;
    private readonly Stack<ViewState> _history = new();
    private readonly Dictionary<string, TreeItem> _items = [];
    private string _address = "home", _articleText = "", _signature = "", _makersKey = "";
    private WikiPages.VehicleIllustration? _illustration;
    private Control _sheetDivider = null!;
    private WindowSheetView _windowSheet = null!;
    private int _lastSheetCarId;
    private WikiCategory _category;
    private int _sort, _pageIndex, _year;
    private bool _descending, _restoring, _latestYear = true, _building;
    private DealershipTycoon.Sim.Simulation? _lastSim;
    private sealed record ViewState(string Address, WikiCategory Category, string WikiSearch, bool DatabaseVisible,
        string Search, string Maker, string Body,
        int Production, int From, int To, int Sort, bool Descending, int Page, bool LatestYear,
        string SelectedRow, float ListScroll, double ArticleScroll, string PeopleRole = "");

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("World Wiki", new Vector2(1200, 620));
        _back = Ui.Button("Back", Back);
        _databaseToggle = Ui.Button("Show database", () =>
        {
            SetDatabaseVisible(!_sidebar.Visible);
            if (_sidebar.Visible) Refresh();
        }, "Show or hide the database and its filters");
        _wikiSearch = new LineEdit { PlaceholderText = "Search the wiki…", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        void SearchWiki()
        {
            string query = _wikiSearch.Text.Trim();
            if (query.Length > 0) Navigate("search:" + query);
            _wikiSearch.ReleaseFocus();
        }
        _wikiSearch.TextSubmitted += _ => SearchWiki();
        Body.AddChild(Ui.Row(8, _back, Ui.Button("Home", () => Navigate("home")), _databaseToggle,
            _wikiSearch, Ui.Button("Search", SearchWiki)));

        _sidebar = BuildDatabase();
        var article = BuildArticle();
        _databaseSplit = Ui.SplitPanes(_sidebar, article, fixedPane: _sidebar, preferredWidth: 700);
        Body.AddChild(_databaseSplit);
        SetDatabaseVisible(false);

        session.WikiPageRequested += address => { session.ShowWindow("catalog"); Navigate(address); };
        Refresh();
        string[] args = OS.GetCmdlineUserArgs();
        if (args.FirstOrDefault(a => a.StartsWith("--wiki-category="))?.Split('=', 2)[1] is { } category && Enum.TryParse<WikiCategory>(category, true, out var chosen)) ChangeCategory(chosen);
        if (args.FirstOrDefault(a => a.StartsWith("--wiki-page="))?.Split('=', 2)[1] is { } requested)
        {
            var c = session.Sim.State.Catalog;
            Navigate(requested switch
            {
                "maker" => "maker:" + c.Manufacturers[0].Id, "model" => "model:" + c.Models[0].Id,
                "spec" => "spec:" + c.ModelYearSpecs[0].Id, "engine" => "engine:" + c.Engines.Keys.First(),
                "trans" => "trans:" + c.Transmissions.Keys.First(), "chassis" => "chassis:" + c.Chassis.Keys.First(),
                "rival" => "rival:" + session.Sim.State.RivalDealers[0].Id,
                "car" => "car:" + (session.Sim.Cars.Values.FirstOrDefault() ?? session.Sim.State.AuctionCars.Values.FirstOrDefault())?.Id,
                "log" => "log:" + new WikiDatabase(session.Sim).Timeline()[0].Id, _ => requested,
            });
        }
    }

    private Control BuildDatabase()
    {
        var sidebar = new PanelContainer { CustomMinimumSize = new Vector2(500, 0) };
        sidebar.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.PanelColor, 10, 10));
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 7);
        sidebar.AddChild(content);
        _categoryPicker = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (var c in Enum.GetValues<WikiCategory>()) _categoryPicker.AddItem(WikiDatabase.CategoryName(c), (int)c);
        _categoryPicker.ItemSelected += index => ChangeCategory((WikiCategory)_categoryPicker.GetItemId((int)index));
        _search = new LineEdit { PlaceholderText = "Filter rows…", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _search.TextChanged += _ => FilterChanged();
        _search.TextSubmitted += _ => _search.ReleaseFocus();
        content.AddChild(Ui.Row(8, _categoryPicker, _search));
        _maker = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(158, 0), FitToLongestItem = false };
        _body = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(118, 0), FitToLongestItem = false };
        _production = new OptionButton { FocusMode = FocusModeEnum.None, FitToLongestItem = false, CustomMinimumSize = new Vector2(124, 0) };
        foreach (string label in new[] { "All production", "Current", "Historical" }) _production.AddItem(label);
        _peopleRole = new OptionButton { FocusMode = FocusModeEnum.None, FitToLongestItem = false, CustomMinimumSize = new Vector2(150, 0) };
        foreach (var (label, roleKey) in new[] { ("All people", ""), ("Employees", "Employee"), ("Applicants", "Applicant"), ("Customers", "Customer"), ("Rival owners", "Rival owner") })
        {
            _peopleRole.AddItem(label);
            _peopleRole.SetItemMetadata(_peopleRole.ItemCount - 1, roleKey);
        }
        _maker.ItemSelected += _ => FilterChanged(); _body.ItemSelected += _ => FilterChanged(); _production.ItemSelected += _ => FilterChanged(); _peopleRole.ItemSelected += _ => FilterChanged();
        _from = new NumberBox { MinValue = 1900, MaxValue = 9999, Value = 1900, SelectAllOnFocus = true, CustomMinimumSize = new Vector2(90, 0) };
        _to = new NumberBox { MinValue = 1900, MaxValue = 9999, Value = _session.Sim.Clock.CurrentDate.Year, SelectAllOnFocus = true, CustomMinimumSize = new Vector2(90, 0) };
        _from.ValueChanged += _ => FilterChanged();
        _to.ValueChanged += value => { if (!_restoring) _latestYear = (int)value == _year; FilterChanged(); };
        _comparisonFilters = Ui.Row(6, _maker, _body, _production, _peopleRole);
        content.AddChild(_comparisonFilters);
        _yearFilter = Ui.Row(6, Ui.Label("Years", UiTheme.Muted), _from, Ui.Label("to", UiTheme.Muted), _to);
        content.AddChild(Ui.Row(8, _yearFilter, Ui.Button("Clear filters", ResetFilters)));
        _table = Ui.List(WikiDatabase.Columns(_category), Widths(_category), new Vector2(0, 140), sortable: false);
        _columns = ColumnChooser.Attach(_table, $"wiki-{_category}", WikiDatabase.Columns(_category), Widths(_category),
            () => { _signature = ""; Refresh(); });
        _picks = new MultiPick<string>(_table, row => row.GetMetadata(0).AsString(), _ => true,
            () => _matchingRows.Select(row => row.Address));
        _picks.Changed += RefreshCopyButton;
        _table.GuiInput += input =>
        {
            if (input is InputEventKey { Pressed: true, Echo: false, AltPressed: false, Keycode: Key.C } key
                && (key.CtrlPressed || key.MetaPressed))
            {
                CopyPickedRows();
                _table.AcceptEvent();
            }
        };
        _table.ColumnTitleClicked += (col, button) =>
        {
            if (button != (long)MouseButton.Left) return;
            int column = _columns.LogicalColumn((int)col);
            _descending = column == _sort && !_descending; _sort = column;
            _pageIndex = 0; _signature = ""; Refresh();
        };
        _table.ItemSelected += () => { if (!_building && _table.GetSelected() is { } item) Navigate(item.GetMetadata(0).AsString()); };
        Ui.OnTextRowContextClick(_table, OpenRowMenu);
        Ui.OnRowDoubleClick(_table, value =>
        {
            string address = value.AsString();
            if (address.StartsWith("car:", StringComparison.Ordinal) && int.TryParse(address.AsSpan(4), out int carId))
                CarActions.OpenInCars(_session, carId, "catalog");
            else if (address.StartsWith("staff:", StringComparison.Ordinal) && int.TryParse(address.AsSpan(6), out int staffId))
                _session.LocateStaff(staffId);
            else
                Navigate(address);
        });
        content.AddChild(_table);
        _results = Ui.Text("", 210, UiTheme.Muted, 13);
        _results.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _previous = Ui.Button("Previous", () => { _pageIndex = Math.Max(0, _pageIndex - 1); _signature = ""; Refresh(); });
        _next = Ui.Button("Next", () => { _pageIndex++; _signature = ""; Refresh(); });
        _copyPicked = Ui.Button("Copy selected", CopyPickedRows, "Copy selected rows as TSV (Ctrl+C)");
        _copyPicked.Disabled = true;
        content.AddChild(Ui.Row(6, _results, _copyPicked, _previous, _next));
        return sidebar;
    }

    private Control BuildArticle()
    {
        var article = new PanelContainer { CustomMinimumSize = new Vector2(260, 0) };
        var background = UiTheme.Box(Color.FromHtml("#151B23"), 0, 0);
        background.BorderColor = UiTheme.PanelBorder;
        background.SetBorderWidthAll(1);
        article.AddThemeStyleboxOverride("panel", background);
        _articleScroll = new ScrollContainer();
        article.AddChild(_articleScroll);

        var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (string side in new[] { "left", "right" }) margin.AddThemeConstantOverride("margin_" + side, 24);
        margin.AddThemeConstantOverride("margin_top", 18);
        margin.AddThemeConstantOverride("margin_bottom", 28);
        _articleScroll.AddChild(margin);
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 10);
        margin.AddChild(content);

        _articleTitle = ArticleText();
        _figure = BuildVehicleFigure();
        var header = Ui.Row(16, _articleTitle, _figure);
        content.AddChild(header);
        content.AddChild(new HSeparator());
        _page = ArticleText();
        _page.MetaClicked += meta => Navigate(meta.AsString());
        content.AddChild(_page);
        _sheetDivider = new HSeparator { Visible = false };
        content.AddChild(_sheetDivider);
        _windowSheet = new WindowSheetView { Visible = false };
        _windowSheet.Build();
        content.AddChild(_windowSheet);
        return article;
    }

    private static RichTextLabel ArticleText()
    {
        var text = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, SelectionEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        text.AddThemeFontSizeOverride("normal_font_size", 16);
        text.AddThemeColorOverride("default_color", UiTheme.TextPrimary);
        text.AddThemeConstantOverride("line_separation", 5);
        text.AddThemeConstantOverride("table_h_separation", 0);
        text.AddThemeConstantOverride("table_v_separation", 0);
        return text;
    }

    private Control BuildVehicleFigure()
    {
        var figure = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkBegin, Visible = false };
        figure.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Raised, 10, 5));
        var content = new VBoxContainer();
        figure.AddChild(content);
        _carPreview = new Control { CustomMinimumSize = new Vector2(144, 58), MouseFilter = MouseFilterEnum.Ignore };
        _carPreview.Draw += DrawVehicleFigure;
        content.AddChild(_carPreview);
        _figureCaption = Ui.Label("", UiTheme.Muted, 12);
        _figureCaption.HorizontalAlignment = HorizontalAlignment.Center;
        _figureCaption.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        content.AddChild(_figureCaption);
        return figure;
    }

    private void DrawVehicleFigure()
    {
        if (_illustration is not { } image) return;
        var info = _session.Sim.GetModelInfo(image.ModelId);
        var size = _carPreview.Size;
        float scale = Math.Min((size.X - 16) / (float)info.LengthM, (size.Y - 10) / (float)info.WidthM);
        var paint = image.PaintId is { } id && _session.Content.PaintColors.TryGet(id, out var color)
            ? Color.FromHtml(color.Hex) : Color.FromHtml("#8793A0");
        CarArt.Draw(_carPreview, size / 2, MathF.PI / 2, (float)info.LengthM * scale,
            (float)info.WidthM * scale, paint, info.BodyType, selected: false, isTowTruck: image.IsTowTruck);
    }

    private void SetDatabaseVisible(bool visible)
    {
        _sidebar.Visible = visible;
        _databaseToggle.Text = visible ? "Hide database" : "Show database";
        if (visible) FitDatabaseColumns();
    }

    private void FitDatabaseColumns()
    {
        if (Ui.SplitHasBeenDragged(_databaseSplit)) return;
        _databaseSplit.SplitOffsets = [Math.Max(700, _columns.PreferredWidth + 20)];
        FitVisibleTableColumns();
    }

    private static string Metadata(OptionButton picker) => picker.Selected >= 0 ? picker.GetItemMetadata(picker.Selected).AsString() : "";

    private void RefreshCopyButton()
    {
        int count = _matchingRows.Count(row => _picks.Picked.Contains(row.Address));
        _copyPicked.Disabled = count == 0;
        _copyPicked.Text = count == 0 ? "Copy selected" : $"Copy selected ({count:N0})";
    }

    private void CopyPickedRows()
    {
        var rows = _matchingRows.Where(row => _picks.Picked.Contains(row.Address)).ToArray();
        if (rows.Length == 0) return;

        int[] columns = Enumerable.Range(0, _table.Columns).Select(_columns.LogicalColumn).ToArray();
        DisplayServer.ClipboardSet(WikiDatabase.RowsToTsv(_category, rows, columns));
        _session.Notify($"Copied {rows.Length:N0} selected Wiki rows.");
    }

    private void OpenRowMenu(string address, Vector2 position)
    {
        var options = new List<ContextOption> { new("Open article", () => Navigate(address)) };
        if (_items.TryGetValue(address, out var row))
        {
            string text = string.Join("\t", Enumerable.Range(0, _table.Columns).Select(row.GetText));
            options.Add(new("Copy row", () => DisplayServer.ClipboardSet(text)));
        }
        if (address.StartsWith("car:", StringComparison.Ordinal) && int.TryParse(address.AsSpan(4), out int carId)
            && _session.Sim.FindCar(carId) is not null)
            options.Add(new("Open in Cars", () =>
            {
                Navigate(address);
                CarActions.OpenInCars(_session, carId, "catalog");
            }));
        if ((address.StartsWith("person:", StringComparison.Ordinal) && int.TryParse(address.AsSpan(7), out int personId)
                || address.StartsWith("staff:", StringComparison.Ordinal) && int.TryParse(address.AsSpan(6), out personId))
            && (_session.Sim.FindStaff(personId) is not null || _session.Sim.State.Candidates.Any(c => c.Id == personId)))
            options.Add(new("Open in Staff", () => _session.FollowLink("catalog", "staff", () => _session.ShowStaff(personId))));
        _session.ShowContextMenu(position, options);
    }
    private ViewState Capture() => new(_address, _category, _wikiSearch.Text, _sidebar.Visible,
        _search.Text, Metadata(_maker), Metadata(_body), _production.Selected,
        (int)_from.Value, (int)_to.Value, _sort, _descending, _pageIndex, _latestYear,
        _table.GetSelected()?.GetMetadata(0).AsString() ?? string.Empty, _table.GetScroll().Y, _articleScroll.GetVScrollBar().Value, Metadata(_peopleRole));

    public override Action CaptureReturn(int? sourceRow)
    {
        var state = Capture();
        return () => Restore(state);
    }
    private void FilterChanged()
    {
        if (_restoring) return;
        _picks.Set([]);
        _pageIndex = 0; _signature = ""; Refresh();
    }
    private void ResetFilters()
    {
        _restoring = true; _search.Text = ""; _maker.Select(0); _body.Select(0); _production.Select(0); _peopleRole.Select(0);
        _from.SetValueNoSignal(1900); _to.SetValueNoSignal(_year); _latestYear = true; _restoring = false; FilterChanged();
    }
    private void ChangeCategory(WikiCategory category)
    {
        if (_restoring) return;
        _history.Push(Capture()); _category = category; _categoryPicker.Select((int)category);
        SetDatabaseVisible(true);
        _sort = 0; _descending = category == WikiCategory.WorldLog; ResetFilters();
        FitDatabaseColumns();
    }
    private void Navigate(string address)
    {
        if (address.StartsWith("db:"))
        {
            string[] parts = address.Split(':', 3);
            if (Enum.TryParse<WikiCategory>(parts[1], out var category))
            {
                ChangeCategory(category);
                if (parts.Length > 2) _search.Text = Uri.UnescapeDataString(parts[2]);
            }
            return;
        }
        if (address != _address) { _history.Push(Capture()); _address = address; }
        if (_items.TryGetValue(address, out var item)) { _building = true; item.Select(0); _building = false; }
        RefreshPage(false);
        _articleScroll.ScrollVertical = 0;
    }
    private void Back()
    {
        if (_history.TryPop(out var state)) Restore(state);
    }

    private void Restore(ViewState state)
    {
        _picks.Set([]);
        _restoring = true; _address = state.Address; _category = state.Category; _categoryPicker.Select((int)_category);
        _wikiSearch.Text = state.WikiSearch;
        SetDatabaseVisible(state.DatabaseVisible);
        _search.Text = state.Search; SelectMetadata(_maker, state.Maker); SelectMetadata(_body, state.Body); _production.Select(state.Production); SelectMetadata(_peopleRole, state.PeopleRole);
        _from.SetValueNoSignal(state.From); _to.SetValueNoSignal(state.LatestYear ? _session.Sim.Clock.CurrentDate.Year : state.To);
        _latestYear = state.LatestYear;
        _sort = state.Sort; _descending = state.Descending; _pageIndex = state.Page; _signature = ""; _restoring = false;
        Refresh();
        if (_items.GetValueOrDefault(state.Address) is null && _items.GetValueOrDefault(state.SelectedRow) is { } row)
        {
            _building = true;
            row.Select(0);
            _building = false;
        }
        Ui.RestoreListScroll(_table, state.ListScroll);
        RestoreArticleScroll(state.Address, state.ArticleScroll);
    }
    private static void SelectMetadata(OptionButton picker, string value)
    {
        for (int i = 0; i < picker.ItemCount; i++) if (picker.GetItemMetadata(i).AsString() == value) { picker.Select(i); return; }
        picker.Select(0);
    }

    protected override void Refresh()
    {
        if (_session?.Sim is not { } sim || _table is null) return;
        if (!ReferenceEquals(sim, _lastSim))
        {
            _picks.Set([]);
            _lastSim = sim; _history.Clear(); _address = "home"; _signature = ""; _makersKey = "";
            _illustration = null;
            _figure.Hide();
            _articleScroll.ScrollVertical = 0;
        }
        int year = sim.Clock.CurrentDate.Year;
        if (year != _year) { _year = year; if (_latestYear) _to.SetValueNoSignal(year); }
        string makersKey = string.Join('|', sim.State.Catalog.Manufacturers.Where(m => m.FoundedYear <= year).Select(m => m.Id));
        if (makersKey != _makersKey)
        {
            _makersKey = makersKey; string selectedMaker = Metadata(_maker), selectedBody = Metadata(_body);
            _restoring = true; _maker.Clear(); _maker.AddItem("All makers"); _maker.SetItemMetadata(0, "");
            foreach (var m in sim.State.Catalog.Manufacturers.Where(m => m.FoundedYear <= year).OrderBy(m => m.Name))
            { _maker.AddItem(m.Name); _maker.SetItemMetadata(_maker.ItemCount - 1, m.Id); }
            _body.Clear(); _body.AddItem("All bodies"); _body.SetItemMetadata(0, "");
            foreach (string body in sim.State.Catalog.Models.Where(m => m.FirstYear <= year).Select(m => m.BodyType).Distinct().Order())
            { _body.AddItem(body); _body.SetItemMetadata(_body.ItemCount - 1, body); }
            SelectMetadata(_maker, selectedMaker); SelectMetadata(_body, selectedBody); _restoring = false;
        }
        _maker.Visible = WikiDatabase.HasMaker(_category);
        _body.Visible = WikiDatabase.HasBody(_category);
        _production.Visible = WikiDatabase.HasProduction(_category);
        _peopleRole.Visible = WikiDatabase.HasPeopleRole(_category);
        _comparisonFilters.Visible = _maker.Visible || _body.Visible || _production.Visible || _peopleRole.Visible;
        _yearFilter.Visible = WikiDatabase.HasYears(_category);
        var headings = WikiDatabase.Columns(_category);
        bool worldLog = _category == WikiCategory.WorldLog;
        _columns.SetLayout($"wiki-{_category}", headings, Widths(_category),
            expandColumn: worldLog ? 1 : 0, defaultColumns: worldLog ? 3 : headings.Length);
        if (_columns.Slot(_sort) < 0) { _sort = 0; _descending = worldLog; }
        var query = new WikiQuery(_category, _search.Text, Metadata(_maker), Metadata(_body), (WikiProduction)_production.Selected,
            (int)_from.Value, (int)_to.Value, _sort, _descending, Metadata(_peopleRole));
        var rows = new WikiDatabase(sim).Query(query);
        _matchingRows = rows;
        RefreshCopyButton();
        int pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize); _pageIndex = Math.Clamp(_pageIndex, 0, pages - 1);
        var shown = rows.Skip(_pageIndex * PageSize).Take(PageSize).ToList();
        string signature = $"{_category}|{_sort}|{_descending}|{_pageIndex}|" + string.Join('|', shown.Select(r => r.Address + string.Join('~', r.Cells)));
        if (signature != _signature)
        {
            var position = _signature.Length > 0 ? Ui.CaptureListPosition(_table) : default;
            _signature = signature;
            _building = true; _table.Clear(); _items.Clear(); var root = _table.CreateItem();
            for (int slot = 0; slot < _table.Columns; slot++)
            {
                int column = _columns.LogicalColumn(slot);
                _table.SetColumnTitle(slot, headings[column] + (column == _sort ? (_descending ? " ▼" : " ▲") : ""));
            }
            foreach (var row in shown)
            {
                var item = _table.CreateItem(root); item.SetMetadata(0, row.Address); _items[row.Address] = item;
                for (int col = 0; col < headings.Length; col++)
                    _columns.Set(item, col, row.Cells[col], tip: row.Cells[col]);
                if (row.Address == _address) item.Select(0);
            }
            _building = false;
            _picks.RestoreRows();
            Ui.RestoreListPosition(_table, position);
        }
        _results.Text = $"{rows.Count:N0} results. Page {_pageIndex + 1} of {pages}. Live as of {sim.Clock.CurrentDate.FormatMonthYear()}, day {sim.Clock.CurrentDate.DayOfMonth}.";
        if (_category == WikiCategory.Models) _results.Text += $" Specs through {Math.Min((int)_to.Value, year)}.";
        if (WikiDatabase.HasYears(_category) && _from.Value > _to.Value) _results.Text = "Start year must be no later than end year.";
        Ui.Allow(_previous, _pageIndex == 0 ? "Already on the first page." : null, "Previous page of results.");
        Ui.Allow(_next, _pageIndex >= pages - 1 ? "Already on the last page." : null, "Next page of results.");
        RefreshPage(true);
    }
    /// <summary>Column widths that fit each table's own headings and longest entries.</summary>
    private static int[] Widths(WikiCategory category) => category switch
    {
        WikiCategory.Models or WikiCategory.ModelYears => [190, 100, 94, 52, 60, 98],
        WikiCategory.Makers => [150, 110, 90, 92, 78, 80],
        WikiCategory.Engines => [180, 100, 68, 74, 52, 94],
        WikiCategory.Transmissions => [160, 100, 66, 120, 78, 62],
        WikiCategory.Chassis => [160, 100, 86, 98, 94, 66],
        WikiCategory.Rivals => [228, 112, 60, 74, 68, 86],
        WikiCategory.Vehicles => [232, 54, 66, 104, 66, 100],
        WikiCategory.Staff => [150, 100, 76, 90, 110, 90],
        WikiCategory.People => [165, 92, 46, 86, 62, 52],
        WikiCategory.Parts => [205, 96, 64, 104, 74, 70],
        WikiCategory.Markets => [262, 82, 76, 66, 78, 64],
        WikiCategory.Notices => [276, 96, 56, 48, 68, 74],
        WikiCategory.Findings => [226, 96, 92, 64, 80, 64],
        _ => [100, 380, 140, 150, 110, 130],
    };
    private void RefreshPage(bool keepScroll)
    {
        var pages = new WikiPages(_session.Sim);
        string text = pages.Build(_address);
        if (_articleText != text)
        {
            double scroll = _articleScroll.GetVScrollBar().Value;
            _articleText = text;
            string[] article = text.Split(WikiPages.TitleBreak, 2, StringSplitOptions.None);
            _articleTitle.Text = article[0];
            _page.Text = article[1];
            if (keepScroll) RestoreArticleScroll(_address, scroll);
        }
        var illustration = pages.Illustration(_address);
        if (_illustration != illustration)
        {
            _illustration = illustration;
            _figure.Visible = illustration is not null;
            if (illustration is not null)
            {
                _figureCaption.Text = illustration.PaintId is { } id && _session.Content.PaintColors.TryGet(id, out var paint)
                    ? paint.Name : "Model illustration";
                _carPreview.QueueRedraw();
            }
        }
        if (_address.StartsWith("car:", StringComparison.Ordinal)
            && int.TryParse(_address.AsSpan(4), out int carId)
            && _session.Sim.FindAnyCar(carId) is { } targetCar)
        {
            var sheet = DealershipTycoon.Sim.Inventory.WindowSheetBuilder.Build(_session.Sim, targetCar);
            _windowSheet.ShowSheet(sheet, preferOriginal: true, resetMode: carId != _lastSheetCarId);
            _lastSheetCarId = carId;
            _sheetDivider.Visible = true;
            _windowSheet.Visible = true;
        }
        else
        {
            _lastSheetCarId = 0;
            _sheetDivider.Visible = false;
            _windowSheet.Visible = false;
        }
        Ui.Allow(_back, _history.Count == 0 ? "No earlier page to return to." : null, "Return to the previous page and filters.");
    }

    private void RestoreArticleScroll(string address, double scroll) => Callable.From(() =>
    {
        if (GodotObject.IsInstanceValid(_articleScroll) && _address == address)
            _articleScroll.GetVScrollBar().Value = scroll;
    }).CallDeferred();
}
