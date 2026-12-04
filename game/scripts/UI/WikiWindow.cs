using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Sortable live database beside linked encyclopedia pages. Filters survive navigation and updates.</summary>
public partial class WikiWindow : HudWindow
{
    private const int PageSize = 100;
    private GameSession _session = null!;
    private Tree _table = null!;
    private RichTextLabel _page = null!;
    private OptionButton _categoryPicker = null!, _maker = null!, _body = null!, _production = null!;
    private LineEdit _search = null!;
    private SpinBox _from = null!, _to = null!;
    private Label _results = null!;
    private Button _back = null!, _previous = null!, _next = null!;
    private readonly Stack<ViewState> _history = new();
    private readonly Dictionary<string, TreeItem> _items = [];
    private string _address = "home", _signature = "", _makersKey = "";
    private WikiCategory _category;
    private int _sort, _pageIndex, _year;
    private bool _descending, _restoring, _latestYear = true, _building;
    private DealershipTycoon.Sim.Simulation? _lastSim;
    private sealed record ViewState(string Address, WikiCategory Category, string Search, string Maker, string Body,
        int Production, int From, int To, int Sort, bool Descending, int Page, bool LatestYear,
        string SelectedRow, float ListScroll, double ArticleScroll);

    public override void _Ready()
    {
        float height = Math.Clamp(GetViewportRect().Size.Y - 360, 280, 480);
        _table.CustomMinimumSize = new Vector2(640, height);
        _page.CustomMinimumSize = new Vector2(520, height);
        CustomMinimumSize = new Vector2(1220, Math.Min(650, GetViewportRect().Size.Y - 100));
    }

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("World Wiki and Database", new Vector2(1220, 650));
        _back = Ui.Button("Back", Back);
        _categoryPicker = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(210, 0) };
        foreach (var c in Enum.GetValues<WikiCategory>()) _categoryPicker.AddItem(WikiDatabase.CategoryName(c), (int)c);
        _categoryPicker.ItemSelected += index => ChangeCategory((WikiCategory)_categoryPicker.GetItemId((int)index));
        _search = new LineEdit { PlaceholderText = "Filter this database...", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _search.TextChanged += _ => FilterChanged();
        _search.TextSubmitted += _ => _search.ReleaseFocus();
        Body.AddChild(Ui.Row(8, _back, Ui.Button("Home", () => Navigate("home")), Ui.Button("World log", () => Navigate("db:WorldLog")),
            _categoryPicker, _search, Ui.Button("Search all", () => Navigate("search:" + _search.Text.Trim()))));
        _maker = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(185, 0) };
        _body = new OptionButton { FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(120, 0) };
        _production = new OptionButton { FocusMode = FocusModeEnum.None };
        foreach (string label in new[] { "All production", "Current", "Historical" }) _production.AddItem(label);
        _maker.ItemSelected += _ => FilterChanged(); _body.ItemSelected += _ => FilterChanged(); _production.ItemSelected += _ => FilterChanged();
        _from = new SpinBox { MinValue = 1900, MaxValue = 9999, Value = 1900, CustomMinimumSize = new Vector2(90, 0) };
        _to = new SpinBox { MinValue = 1900, MaxValue = 9999, Value = session.Sim.Clock.CurrentDate.Year, CustomMinimumSize = new Vector2(90, 0) };
        _from.ValueChanged += _ => FilterChanged();
        _to.ValueChanged += value => { if (!_restoring) _latestYear = (int)value == _year; FilterChanged(); };
        Body.AddChild(Ui.Row(8, _maker, _body, _production, Ui.Label("Years"), _from, Ui.Label("to"), _to,
            Ui.Button("Clear filters", ResetFilters)));
        _results = Ui.Text("", 850, UiTheme.Muted, 13);
        _previous = Ui.Button("Previous 100", () => { _pageIndex = Math.Max(0, _pageIndex - 1); _signature = ""; Refresh(); });
        _next = Ui.Button("Next 100", () => { _pageIndex++; _signature = ""; Refresh(); });
        Body.AddChild(Ui.Row(8, _results, _previous, _next));
        _table = Ui.List(WikiDatabase.Columns(_category), [190, 100, 65, 60, 60, 90], new Vector2(640, 480), sortable: false);
        _table.ColumnTitleClicked += (col, _) =>
        {
            int column = (int)col; _descending = column == _sort ? !_descending : false; _sort = column;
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
        session.WikiPageRequested += address => { session.ShowWindow("catalog"); Navigate(address); };
        _page = new RichTextLabel { BbcodeEnabled = true, ScrollActive = true, SelectionEnabled = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(520, 480) };
        _page.AddThemeFontSizeOverride("normal_font_size", 14);
        _page.MetaClicked += meta => Navigate(meta.AsString());
        var row = Ui.Row(12, _table, new VSeparator(), _page); row.SizeFlagsVertical = SizeFlags.ExpandFill; Body.AddChild(row);
        Body.AddChild(Ui.Text("Click a heading to sort. Select a row for its full page. HP = horsepower; MPG = fuel economy. New price is the original factory price. Updates live; future events and unknown faults stay hidden.", 1170, UiTheme.Muted, 12));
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
                "log" => "log:" + new WikiDatabase(session.Sim).Timeline()[0].Id, _ => requested,
            });
        }
    }

    private static string Metadata(OptionButton picker) => picker.Selected >= 0 ? picker.GetItemMetadata(picker.Selected).AsString() : "";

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
        _session.ShowContextMenu(position, options);
    }
    private ViewState Capture() => new(_address, _category, _search.Text, Metadata(_maker), Metadata(_body), _production.Selected,
        (int)_from.Value, (int)_to.Value, _sort, _descending, _pageIndex, _latestYear,
        _table.GetSelected()?.GetMetadata(0).AsString() ?? string.Empty, _table.GetScroll().Y, _page.GetVScrollBar().Value);

    public override Action CaptureReturn(int? sourceRow)
    {
        var state = Capture();
        return () => Restore(state);
    }
    private void FilterChanged() { if (_restoring) return; _pageIndex = 0; _signature = ""; Refresh(); }
    private void ResetFilters()
    {
        _restoring = true; _search.Text = ""; _maker.Select(0); _body.Select(0); _production.Select(0);
        _from.SetValueNoSignal(1900); _to.SetValueNoSignal(_year); _latestYear = true; _restoring = false; FilterChanged();
    }
    private void ChangeCategory(WikiCategory category)
    {
        if (_restoring) return;
        _history.Push(Capture()); _category = category; _categoryPicker.Select((int)category);
        _sort = 0; _descending = category == WikiCategory.WorldLog; ResetFilters();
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
        RefreshPage(false); _page.ScrollToLine(0);
    }
    private void Back()
    {
        if (_history.TryPop(out var state)) Restore(state);
    }

    private void Restore(ViewState state)
    {
        _restoring = true; _address = state.Address; _category = state.Category; _categoryPicker.Select((int)_category);
        _search.Text = state.Search; SelectMetadata(_maker, state.Maker); SelectMetadata(_body, state.Body); _production.Select(state.Production);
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
        Callable.From(() =>
        {
            if (GodotObject.IsInstanceValid(_page) && _address == state.Address) _page.GetVScrollBar().Value = state.ArticleScroll;
        }).CallDeferred();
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
            _lastSim = sim; _history.Clear(); _address = "home"; _signature = ""; _makersKey = "";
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
        _maker.Disabled = !WikiDatabase.HasMaker(_category); _body.Disabled = !WikiDatabase.HasBody(_category);
        _production.Disabled = !WikiDatabase.HasProduction(_category); _from.Editable = _to.Editable = WikiDatabase.HasYears(_category);
        var query = new WikiQuery(_category, _search.Text, Metadata(_maker), Metadata(_body), (WikiProduction)_production.Selected,
            (int)_from.Value, (int)_to.Value, _sort, _descending);
        var rows = new WikiDatabase(sim).Query(query);
        int pages = Math.Max(1, (rows.Count + PageSize - 1) / PageSize); _pageIndex = Math.Clamp(_pageIndex, 0, pages - 1);
        var shown = rows.Skip(_pageIndex * PageSize).Take(PageSize).ToList();
        string signature = $"{_category}|{_sort}|{_descending}|{_pageIndex}|" + string.Join('|', shown.Select(r => r.Address + string.Join('~', r.Cells)));
        if (signature != _signature)
        {
            var position = _signature.Length > 0 ? Ui.CaptureListPosition(_table) : default;
            _signature = signature;
            _building = true; _table.Clear(); _items.Clear(); var root = _table.CreateItem();
            var headings = WikiDatabase.Columns(_category);
            int[] widths = Widths(_category);
            // The log's headlines already name the car and its maker, so they get the room instead.
            _table.Columns = widths.Length;
            for (int col = 0; col < widths.Length; col++)
            {
                _table.SetColumnTitle(col, headings[col] + (col == _sort ? (_descending ? " ▼" : " ▲") : ""));
                _table.SetColumnCustomMinimumWidth(col, widths[col]); _table.SetColumnExpand(col, col == (_category == WikiCategory.WorldLog ? 1 : 0));
                _table.SetColumnClipContent(col, true); _table.SetColumnTitleAlignment(col, HorizontalAlignment.Left);
            }
            foreach (var row in shown)
            {
                var item = _table.CreateItem(root); item.SetMetadata(0, row.Address); _items[row.Address] = item;
                for (int col = 0; col < widths.Length; col++) { item.SetText(col, row.Cells[col]); item.SetTooltipText(col, row.Cells[col]); }
                if (row.Address == _address) item.Select(0);
            }
            _building = false;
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
        WikiCategory.Parts => [205, 96, 64, 104, 74, 70],
        WikiCategory.Markets => [262, 82, 76, 66, 78, 64],
        WikiCategory.Notices => [276, 96, 56, 48, 68, 74],
        WikiCategory.Findings => [226, 96, 92, 64, 80, 64],
        _ => [100, 380, 140],
    };
    private void RefreshPage(bool keepScroll)
    {
        string text = new WikiPages(_session.Sim).Build(_address);
        if (_page.Text != text)
        {
            double scroll = _page.GetVScrollBar().Value; string address = _address; _page.Text = text;
            if (keepScroll) Callable.From(() => { if (_address == address) _page.GetVScrollBar().Value = scroll; }).CallDeferred();
        }
        Ui.Allow(_back, _history.Count == 0 ? "No earlier page to return to." : null, "Return to the previous page and filters.");
    }
}
