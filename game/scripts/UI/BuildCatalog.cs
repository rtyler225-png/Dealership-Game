using System.Globalization;
using DealershipTycoon.Game.Building;
using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>The Build mode catalog along the bottom of the screen: category tabs, then the items in the chosen one.</summary>
public partial class BuildCatalog : PanelContainer
{
    private readonly List<(string Name, List<(string Label, BuildTool Tool)> Items)> _categories = [];
    private readonly Dictionary<BuildTool, Button> _itemButtons = [];
    private GameSession? _session;
    private HBoxContainer _tabs = null!;
    private HBoxContainer _items = null!;
    private Label _hint = null!;
    private int _category;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildCategories(session.Content);

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        AddChild(column);

        _tabs = new HBoxContainer();
        _tabs.AddThemeConstantOverride("separation", 4);
        column.AddChild(_tabs);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(760, 44),
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        _items = new HBoxContainer();
        _items.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(_items);
        column.AddChild(scroll);

        _hint = new Label { Modulate = UiTheme.Muted };
        column.AddChild(_hint);

        var tabGroup = new ButtonGroup();
        for (int i = 0; i < _categories.Count; i++)
        {
            int index = i;
            var tab = new Button
            {
                Text = _categories[i].Name,
                ToggleMode = true,
                ButtonGroup = tabGroup,
                FocusMode = FocusModeEnum.None,
                ButtonPressed = i == 0,
            };
            tab.Pressed += () => ShowCategory(index);
            _tabs.AddChild(tab);
        }

        session.ToolChanged += Refresh;
        session.ModeChanged += Refresh;
        ShowCategory(0);
        Refresh();
    }

    private void BuildCategories(ContentDatabase content)
    {
        _categories.Clear();
        var floors = content.FloorTypes
            .Where(f => f.Layer != FloorLayer.Terrain && f.Buildable)
            .Select(f => ($"{f.Name}  ${f.Cost}/tile", new BuildTool(BuildToolKind.Floor, f.Id)))
            .ToList();
        _categories.Add(("Floors", floors));

        var balance = content.Balance.Building;
        _categories.Add(("Walls", [
            ($"Walls  ${balance.WallCost}/m", new BuildTool(BuildToolKind.Walls)),
            ($"Door  ${balance.DoorCost}", new BuildTool(BuildToolKind.Door)),
            ($"Window  ${balance.WindowCost}", new BuildTool(BuildToolKind.Window)),
        ]));

        foreach (var group in content.Objects.GroupBy(o => o.Category))
        {
            var items = group.Select(o => ($"{o.Name}  ${o.Cost:N0}", new BuildTool(BuildToolKind.Object, o.Id))).ToList();
            if (group.Key == "lot")
            {
                items.Insert(0, ($"Parking Stall  ${balance.StallCost}", new BuildTool(BuildToolKind.Stall)));
            }

            _categories.Add((Title(group.Key), items));
        }

        _categories.Add(("Demolish", [("Demolish (50% refund)", new BuildTool(BuildToolKind.Demolish))]));
    }

    private static string Title(string id) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Replace('_', ' '));

    private void ShowCategory(int index)
    {
        _category = index;
        foreach (var child in _items.GetChildren())
        {
            child.QueueFree();
        }

        _itemButtons.Clear();
        foreach (var (label, tool) in _categories[index].Items)
        {
            var button = new Button { Text = label, ToggleMode = true, FocusMode = FocusModeEnum.None };
            button.Pressed += () => _session?.SetTool(_session.Tool == tool ? null : tool);
            _items.AddChild(button);
            _itemButtons[tool] = button;
        }

        Refresh();
    }

    private void Refresh()
    {
        if (_session is null)
        {
            return;
        }

        Visible = _session.Mode == InteractionMode.Build;
        foreach (var (tool, button) in _itemButtons)
        {
            button.SetPressedNoSignal(tool == _session.Tool);
        }

        _hint.Text = _session.Tool?.Kind switch
        {
            BuildToolKind.Floor => "Drag to paint a rectangle.   Right-click: cancel",
            BuildToolKind.Walls => "Drag along grid lines: a straight wall, or a room outline.   Right-click: cancel",
            BuildToolKind.Door or BuildToolKind.Window => "Click a wall to fit it.   Right-click: cancel",
            BuildToolKind.Object or BuildToolKind.Stall => $"Click to place.   R: rotate ({_session.BuildRotation.Degrees()}°)   Right-click: cancel",
            BuildToolKind.Demolish => "Click an object, stall or wall piece.   Right-click: cancel",
            _ => "Pick something to build.   Tab or Esc: back to Play mode",
        };
    }
}
