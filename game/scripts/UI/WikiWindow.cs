using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

public partial class WikiWindow : HudWindow
{
    private GameSession _session = null!;
    private Tree _tree = null!;
    private RichTextLabel _page = null!;
    private Button _back = null!;
    private readonly Stack<string> _history = new();
    private string _address = "home";
    private int _treeYear = -1;
    private DealershipTycoon.Sim.Simulation? _lastSim;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("World Wiki", new Vector2(1060, 580));
        _back = Ui.Button("Back", Back);
        var search = new LineEdit { PlaceholderText = "Search makers, models, engines, dealers…", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        search.TextSubmitted += text => { Navigate("search:" + text.Trim()); search.ReleaseFocus(); };
        Body.AddChild(Ui.Row(8, _back, Ui.Button("Home", () => Navigate("home")), search, Ui.Button("Search", () => Navigate("search:" + search.Text.Trim()))));
        _tree = Ui.List(["Browse"], [225], new Vector2(240, 440));
        _tree.SizeFlagsHorizontal = SizeFlags.Fill;
        _tree.ItemSelected += () =>
        {
            if (_tree.GetSelected() is { } item) Navigate(item.GetMetadata(0).AsString());
        };
        _page = new RichTextLabel { BbcodeEnabled = true, ScrollActive = true, SelectionEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(740, 440) };
        _page.AddThemeFontSizeOverride("normal_font_size", 15);
        _page.MetaClicked += meta => Navigate(meta.AsString());
        var row = Ui.Row(12, _tree, new VSeparator(), _page);
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        Body.AddChild(row);
        Body.AddChild(Ui.Text("Underlined names open another page. Only public notices and your shop's findings reveal recurring faults.", 960, UiTheme.Muted, 12));
        Refresh();
        // Reproducible page renders, without driving mouse coordinates.
        string? requested = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--wiki-page="))?.Split('=', 2)[1];
        if (requested is not null)
        {
            var catalog = session.Sim.State.Catalog;
            Navigate(requested switch
            {
                "maker" => "maker:" + catalog.Manufacturers[0].Id,
                "model" => "model:" + catalog.Models[0].Id,
                "engine" => "engine:" + catalog.Engines.Keys.First(),
                "trans" => "trans:" + catalog.Transmissions.Keys.First(),
                "rival" => "rival:" + session.Sim.State.RivalDealers[0].Id,
                _ => requested,
            });
        }
    }

    private void Navigate(string address)
    {
        if (address == "rivals") address = "rival:";
        if (address != _address) { _history.Push(_address); _address = address; }
        RefreshPage();
        _page.ScrollToLine(0);
    }

    private void Back()
    {
        if (_history.TryPop(out var address)) { _address = address; RefreshPage(); _page.ScrollToLine(0); }
    }

    protected override void Refresh()
    {
        if (_session?.Sim is not { } sim) return;
        if (!ReferenceEquals(sim, _lastSim))
        {
            _lastSim = sim; _address = "home"; _history.Clear(); _treeYear = -1;
        }
        if (_treeYear != sim.Clock.CurrentDate.Year)
        {
            _treeYear = sim.Clock.CurrentDate.Year;
            _tree.Clear();
            var root = _tree.CreateItem();
            TreeItem Add(TreeItem parent, string title, string address)
            {
                var item = _tree.CreateItem(parent); item.SetText(0, title); item.SetMetadata(0, address); return item;
            }
            Add(root, "Home", "home");
            var makers = Add(root, "Car makers", "home");
            foreach (var maker in sim.State.Catalog.Manufacturers.OrderBy(m => m.Name))
            {
                var item = Add(makers, maker.Name, "maker:" + maker.Id);
                foreach (var model in sim.State.Catalog.Models.Where(m => m.ManufacturerId == maker.Id && m.FirstYear <= _treeYear).OrderBy(m => m.Name)) Add(item, model.Name, "model:" + model.Id);
                item.Collapsed = true;
            }
            makers.Collapsed = true;
            var rivals = Add(root, "Rival dealers", "rival:");
            foreach (var dealer in sim.State.RivalDealers) Add(rivals, dealer.Name, "rival:" + dealer.Id);
            rivals.Collapsed = true;
            Add(root, "Recalls & bulletins", "notices");
            Add(root, "Your shop's findings", "findings");
        }
        RefreshPage();
    }

    private void RefreshPage()
    {
        if (_session.Sim is not { } sim) return;
        string text = new WikiPages(sim).Build(_address);
        if (_page.Text != text) _page.Text = text;
        Ui.Allow(_back, _history.Count == 0 ? "No earlier page to return to." : null, "Return to the previous page.");
    }
}
