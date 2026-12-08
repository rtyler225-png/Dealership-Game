using DealershipTycoon.Game.Building;
using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// The Build mode menu along the bottom of the screen: a header (Build mode, what the tool does, Done),
/// category tabs, cards with a drawn preview and price, and an info panel that explains the hovered or
/// selected item, or, with nothing picked, what makes the category's room and whether you have one.
/// </summary>
public partial class BuildCatalog : PanelContainer
{
    private sealed record Item(string Name, int Cost, string CostSuffix, string Details, string Description, BuildTool Tool, Texture2D Swatch, string? CostLabel = null);

    private sealed record Category(string Name, string Blurb, RoomDef? Room, List<Item> Items);

    private static readonly Vector2I SwatchSize = new(72, 44);
    private static readonly Color WallInk = new(0.16f, 0.15f, 0.14f);
    private static readonly Color DoorInk = new(0.62f, 0.42f, 0.22f);
    private static readonly Color WindowInk = new(0.62f, 0.82f, 0.95f);
    private static readonly Color StallInk = new(0.97f, 0.97f, 0.92f);
    private static readonly Color RoomFloor = new(0.79f, 0.76f, 0.65f);
    private static readonly Color Asphalt = new(0.27f, 0.29f, 0.31f);
    private static readonly Color Grass = new(0.37f, 0.55f, 0.29f);
    private static readonly Color DarkText = new(0.1f, 0.1f, 0.12f);

    private readonly List<Category> _categories = [];
    private readonly List<(Item Item, Button Card, Label Cost)> _cards = [];
    private readonly List<Button> _tabs = [];
    private GameSession? _session;
    private HBoxContainer _cardRow = null!;
    private Label _hintLabel = null!;
    private Label _infoTitle = null!;
    private Label _infoMeta = null!;
    private Label _infoBody = null!;
    private Item? _hovered;
    private int _category;
    private double _refreshTimer;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildCategories(session.Content);

        // A tray across the bottom, sitting on the dock: categories | items | details (like Software Inc).
        var tray = UiTheme.Box(UiTheme.PanelColor, 14, 10);
        tray.SetCornerRadiusAll(0);
        tray.BorderColor = UiTheme.PanelBorder;
        tray.BorderWidthTop = 1;
        AddThemeStyleboxOverride("panel", tray);

        var body = Ui.Row(14);
        AddChild(body);
        body.AddChild(BuildTabs());
        body.AddChild(new VSeparator());

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 116),
            VerticalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        _cardRow = Ui.Row(6);
        scroll.AddChild(_cardRow);
        body.AddChild(scroll);
        body.AddChild(new VSeparator());
        body.AddChild(BuildInfoPanel());

        session.ToolChanged += Refresh;
        session.ModeChanged += Refresh;
        session.FloorChanged += Refresh;
        ShowCategory(0);
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        _refreshTimer -= delta;
        if (_refreshTimer <= 0)
        {
            _refreshTimer = 0.25;
            RefreshLive();
        }
    }

    // ------------------------------------------------------------------ layout

    /// <summary>The categories, two columns of tabs on the left.</summary>
    private Control BuildTabs()
    {
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 2);
        grid.AddThemeConstantOverride("v_separation", 0);
        var group = new ButtonGroup();
        for (int i = 0; i < _categories.Count; i++)
        {
            int index = i;
            var tab = UiTheme.Tab(new Button { Text = _categories[i].Name, ButtonGroup = group, Alignment = HorizontalAlignment.Left });
            tab.AddThemeFontSizeOverride("font_size", 14);
            tab.CustomMinimumSize = new Vector2(128, 0);
            tab.Pressed += () => OpenCategory(index);
            grid.AddChild(tab);
            _tabs.Add(tab);
        }

        return grid;
    }

    private Control BuildInfoPanel()
    {
        _infoTitle = Ui.Label("", UiTheme.TextPrimary, 17);
        _infoMeta = Ui.Label("", UiTheme.Muted, 13);
        _infoBody = Ui.Label("", null, 14);
        _infoBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _infoBody.CustomMinimumSize = new Vector2(320, 0);
        _hintLabel = Ui.Label("", UiTheme.Accent, 13);
        _hintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _hintLabel.CustomMinimumSize = new Vector2(320, 0);
        return Ui.Column(3, _infoTitle, _infoMeta, _infoBody, _hintLabel);
    }

    /// <summary>
    /// A tab click. Whatever was in hand from another tab is put away, so it can't stay armed out of sight, and
    /// the Demolish tab picks its tool straight up.
    /// </summary>
    private void OpenCategory(int index)
    {
        ShowCategory(index);
        if (_session is not { } session) return;
        var items = _categories[index].Items;
        if (items.Any(item => item.Tool == session.Tool)) return;
        session.SetTool(items is [{ Tool.Kind: BuildToolKind.Demolish } demolish] ? demolish.Tool
            : items is [{ Tool.Kind: BuildToolKind.Land }, ..] ? new BuildTool(BuildToolKind.Land)
            : null);
    }

    /// <summary>
    /// Build mode comes back on the tab it was left on, but leaving it emptied your hands. Land gets its tool back, so
    /// the strips are on the map again. Demolish doesn't: reopening shouldn't leave you holding a wrecking tool.
    /// </summary>
    private void Reopen()
    {
        if (_categories[_category].Items is [{ Tool.Kind: BuildToolKind.Demolish }]) ShowCategory(0);
        else if (_categories[_category].Items is [{ Tool.Kind: BuildToolKind.Land }, ..]) OpenCategory(_category);
    }

    private void ShowCategory(int index)
    {
        _category = index;
        _hovered = null;
        for (int i = 0; i < _tabs.Count; i++)
        {
            _tabs[i].SetPressedNoSignal(i == index); // the group only unpresses on clicks
        }

        foreach (var child in _cardRow.GetChildren())
        {
            child.QueueFree();
        }

        _cards.Clear();
        foreach (var item in _categories[index].Items)
        {
            _cards.Add(MakeCard(item));
        }

        Refresh();
    }

    private (Item, Button, Label) MakeCard(Item item)
    {
        var card = new Button
        {
            ToggleMode = true,
            FocusMode = FocusModeEnum.None,
            CustomMinimumSize = new Vector2(120, 108),
            ClipContents = true,
            TooltipText = item.Description,
        };
        StyleCard(card);
        _cardRow.AddChild(card);

        var swatch = new TextureRect
        {
            Texture = item.Swatch,
            StretchMode = TextureRect.StretchModeEnum.KeepCentered,
            CustomMinimumSize = new Vector2(0, SwatchSize.Y),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var name = Ui.Label(item.Name, null, 13);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.MouseFilter = MouseFilterEnum.Ignore;
        var cost = Ui.Label(CostText(item), UiTheme.Accent, 13);
        cost.HorizontalAlignment = HorizontalAlignment.Center;
        cost.MouseFilter = MouseFilterEnum.Ignore;

        var column = Ui.Column(2, swatch, name, cost);
        column.MouseFilter = MouseFilterEnum.Ignore;
        card.AddChild(column);
        column.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.KeepSize, 6);

        bool land = item.Tool.Kind == BuildToolKind.Land;
        if (land)
        {
            card.ToggleMode = false; // pressing it buys (after asking); there's nothing to hold
            card.Pressed += () =>
            {
                if (_session is { } owner) BuildController.AskToBuyLand(owner, SideOf(item));
            };
        }
        else
        {
            card.Pressed += () => _session?.SetTool(_session.Tool == item.Tool ? null : item.Tool);
        }

        Ui.OnContextClick(card, position =>
        {
            if (land || _session is not { } session) return;
            var options = new List<ContextOption> { new($"Use {item.Name}", () => session.SetTool(item.Tool)) };
            if (item.Tool.Kind is BuildToolKind.Object or BuildToolKind.Stall or BuildToolKind.Room)
                options.Add(new("Use and rotate", () => { session.SetTool(item.Tool); session.RotateBuild(); }));
            session.ShowContextMenu(card.GetGlobalTransformWithCanvas() * position, options);
        });
        card.MouseEntered += () =>
        {
            _hovered = item;
            RefreshInfo();
        };
        card.MouseExited += () =>
        {
            if (_hovered == item)
            {
                _hovered = null;
                RefreshInfo();
            }
        };
        return (item, card, cost);
    }

    // ------------------------------------------------------------------ refresh

    private void Refresh()
    {
        if (_session is null)
        {
            return;
        }

        bool opening = !Visible && _session.Mode == InteractionMode.Build;
        Visible = _session.Mode == InteractionMode.Build;
        if (opening) Reopen();
        foreach (var (item, card, _) in _cards)
        {
            card.SetPressedNoSignal(item.Tool == _session.Tool);
        }

        _hintLabel.Text = _session.Tool?.Kind switch
        {
            BuildToolKind.Floor => "Drag on the map to paint a rectangle",
            BuildToolKind.Room => "Drag a box: floor, walls and a door (R turns it). Overlap a room to make it bigger",
            BuildToolKind.Walls => "Drag along the grid: a wall, or a box for a whole room",
            BuildToolKind.Door or BuildToolKind.Window => "Click a wall to fit it",
            BuildToolKind.Object => $"Click to place. R rotates ({_session.BuildRotation.Degrees()}°)",
            BuildToolKind.Stall => $"Click to place, or drag for a row. R rotates ({_session.BuildRotation.Degrees()}°)",
            BuildToolKind.SpaceUse => "Click a parking space, or drag a box over several",
            BuildToolKind.Demolish => "Click one thing, or drag a box to clear an area. Right-click to stop",
            BuildToolKind.Land => "Click a card, or an outlined strip on the map. Right-click to stop",
            _ => "Pick something to build",
        };

        RefreshLive();
    }

    /// <summary>The parts that change while the menu is open: cash, what you can afford, rooms you have.</summary>
    private void RefreshLive()
    {
        if (_session is null)
        {
            return;
        }

        var sim = _session.Sim;
        bool sandbox = sim.State.Rules.Sandbox;
        long cash = sim.Ledger.Cash;
        foreach (var (item, _, cost) in _cards)
        {
            long price = item.Cost;
            if (item.Tool.Kind == BuildToolKind.Land)
            {
                // The price follows the lot: a longer side makes a bigger strip.
                var (check, strip) = BuildRules.BuyLand(sim, SideOf(item));
                price = strip is null ? 0 : check.Cost;
                cost.Text = strip is null ? "None left" : Ui.Money(check.Cost);
            }

            cost.Modulate = !sandbox && price > cash ? UiTheme.Negative : UiTheme.Accent;
        }

        RefreshInfo();
    }

    private void RefreshInfo()
    {
        if (_session is null)
        {
            return;
        }

        var selected = _cards.Select(c => c.Item).FirstOrDefault(i => i.Tool == _session.Tool);
        if ((_hovered ?? selected) is { } item)
        {
            var sim = _session.Sim;
            _infoTitle.Text = item.Name;
            _infoMeta.Text = item.Tool.Kind == BuildToolKind.Land ? LandText(item) : CostText(item) + "  ·  " + item.Details;
            _infoMeta.Modulate = UiTheme.Muted;
            _infoMeta.Visible = true;
            long price = item.Tool.Kind == BuildToolKind.Land ? BuildRules.BuyLand(sim, SideOf(item)).Check.Cost : item.Cost;
            string loanHint = string.Empty;
            if (!sim.State.Rules.Sandbox && price > sim.Ledger.Cash)
            {
                long borrow = BankLoans.MaxBorrowable(sim);
                if (borrow >= BankLoans.MinLoanAmount)
                    loanHint = $"\nShort on cash? Up to {Ui.Money(borrow)} in Construction / Expansion bank loans is available in Money → Credit & bank loans.";
            }
            _infoBody.Text = item.Description + loanHint;
            return;
        }

        var category = _categories[_category];
        _infoTitle.Text = category.Room?.Name ?? category.Name;
        if (category.Room is { } room)
        {
            int have = _session.Sim.RoomsOn(_session.CurrentFloor).RoomsOfType(room.Id).Count();
            _infoMeta.Text = have > 0 ? $"You have {have}" : "You don't have one yet";
            _infoMeta.Modulate = have > 0 ? UiTheme.Positive : UiTheme.Muted;
            _infoBody.Text = room.Description + "\nTo make one: build a room (Rooms tab), then put inside: "
                + string.Join(" + ", room.Requires.Select(r => (r.Count > 1 ? $"{r.Count} " : "") + TagName(r.Tag, r.Count))) + ".";
        }
        else
        {
            _infoMeta.Text = "";
            _infoBody.Text = category.Blurb;
        }

        _infoMeta.Visible = _infoMeta.Text.Length > 0;
    }

    private static LandSide SideOf(Item item) => Enum.Parse<LandSide>(item.Tool.Id!);

    private string LandText(Item item)
    {
        var (check, strip) = BuildRules.BuyLand(_session!.Sim, SideOf(item));
        return strip is { } land ? $"{Ui.Money(check.Cost)}  ·  {land.Width} × {land.Height} m" : check.Reason!;
    }

    /// <summary>Opens a category tab by its position, as if it had been clicked.</summary>
    public void ShowCategoryAt(int index) => OpenCategory(Math.Clamp(index, 0, _categories.Count - 1));

    private static string CostText(Item item) => item.CostLabel ?? (item.Cost > 0 ? Ui.Money(item.Cost) + item.CostSuffix : "Free");

    private string TagName(string tag, int count)
    {
        var def = _session!.Content.Objects.FirstOrDefault(o => o.Tags.Contains(tag));
        string name = def?.Name ?? tag.Replace('_', ' ');
        return count > 1 ? name + "s" : name;
    }

    // ------------------------------------------------------------------ catalog

    private void BuildCategories(ContentDatabase content)
    {
        _categories.Clear();
        var building = content.Balance.Building;

        var lot = new List<Item>();
        foreach (var floor in content.FloorTypes.Where(f => f.Layer == FloorLayer.Paving && f.Buildable))
        {
            lot.Add(FloorItem(floor, "Outdoor paving. Cars drive and park only on paving; parking spaces need it underneath."));
        }

        lot.Add(new Item("Parking Space", building.StallCost, "", "3×6 tiles  ·  on paving",
            "Cars for sale park here. Spaces near the road, under a light pole or inside a showroom get noticed first.",
            new BuildTool(BuildToolKind.Stall), Swatch(DrawStalls)));
        lot.Add(SpaceItem("For Sale Spaces", StallRole.Display, "Shoppers look at and buy cars parked here. Every new space starts like this."));
        lot.Add(SpaceItem("Repair Spaces", StallRole.ServiceQueue, "Where a car you've taken off sale waits for a mechanic. Nobody can buy cars here."));
        lot.Add(SpaceItem("Off Sale Spaces", StallRole.OffSale, "For cars you're holding back. Nobody can buy them here."));
        lot.AddRange(content.Objects.Where(o => o.Category == "lot").Select(ObjectItem));
        _categories.Add(new Category("Lot", "Outside, between your building and the road. Customers walk in from the road.", null, lot));

        _categories.Add(new Category("Rooms",
            "Drag a box and get the floor, walls all around and a door in one go. Then furnish it from the room tabs to make it a showroom, office, restroom and so on. To make a room bigger, drag a box that starts inside it and reaches outside.",
            null,
            [
                RoomItem(content, "Office", "carpet", "Carpet. For a sales office or a break room."),
                RoomItem(content, "Showroom", "showroom_tile", "Showroom tile. Big enough for parking spaces inside, so cars are seen first and never stolen."),
                RoomItem(content, "Garage", "shop_floor", "Sealed concrete. For a repair shop: a lift needs 3×6 tiles."),
                RoomItem(content, "Back Room", "linoleum", "Linoleum. For a restroom or a break room."),
            ]));

        _categories.Add(new Category("Walls & Doors",
            "Drag along the grid lines to draw a wall, or drag a box to outline a whole room. Then click a wall to fit a door or window.",
            null,
            [
                new Item("Walls", building.WallCost, "/m", "Drag", "Drag along grid lines for a straight wall, or drag a box to outline a whole room.",
                    new BuildTool(BuildToolKind.Walls), Swatch(DrawRoomOutline)),
                new Item("Door", building.DoorCost, "", "Click a wall", "People can only get into a room through a door.",
                    new BuildTool(BuildToolKind.Door), Swatch(img => DrawWallWithGap(img, DoorInk))),
                new Item("Window", building.WindowCost, "", "Click a wall", "Fits into a wall. People can't walk through it.",
                    new BuildTool(BuildToolKind.Window), Swatch(img => DrawWallWithGap(img, WindowInk))),
            ]));

        _categories.Add(new Category("Floors", "Floors for inside your buildings.", null,
            content.FloorTypes.Where(f => f.Layer == FloorLayer.Interior && f.Buildable)
                .Select(f => FloorItem(f, "An indoor floor. Paint it inside your rooms."))
                .ToList()));

        // Object categories in data order; each one that holds everything a room needs is named after that room.
        foreach (var group in content.Objects.Where(o => o.Category != "lot").GroupBy(o => o.Category))
        {
            var tags = group.SelectMany(o => o.Tags).ToHashSet();
            var room = content.Rooms.FirstOrDefault(r => r.Requires.All(req => tags.Contains(req.Tag)));
            string name = room?.Name ?? Title(group.Key);
            _categories.Add(new Category(name, $"{name} items.", room, group.Select(ObjectItem).ToList()));
        }

        _categories.Add(new Category("Land",
            "Buy the ground beside your lot to make room for more cars and buildings. The road is to the south, so the lot grows west, north and east.",
            null,
            Enum.GetValues<LandSide>().Select(side => new Item($"Land {side.ToString().ToLowerInvariant()}", 0, "", "A strip 8 m deep",
                "Adds a strip of ground on this side of your lot. It comes as grass: paint paving on it before parking cars there. Land can't be sold back.",
                new BuildTool(BuildToolKind.Land, side.ToString()), Swatch(image => DrawLand(image, side)))).ToList()));

        _categories.Add(new Category("Demolish", "Click an object, parking space, wall, door or window to remove it.", null,
        [
            new Item("Demolish", 0, "", "Gives back half of what it cost", "Click an object, parking space, wall, door or window to remove it, or an empty tile to take up its floor. Drag a box to clear everything in it at once (spaces with cars stay). You get half of what it cost back.",
                new BuildTool(BuildToolKind.Demolish), Swatch(DrawCross), "50% back"),
        ]));
    }

    private static Item SpaceItem(string name, StallRole role, string description) =>
        new(name, 0, "", "Click a space or drag over several", description,
            new BuildTool(BuildToolKind.SpaceUse, role.ToString()),
            Swatch(img => DrawSpaceUse(img, SpaceUse.Of(role)?.Color ?? new Color(0.95f, 0.82f, 0.42f))));

    private static void DrawSpaceUse(Image image, Color color)
    {
        var lot = Centered(60, 40);
        image.FillRect(lot, Asphalt);
        var space = Centered(22, 34);
        image.FillRect(space, color);
        image.FillRect(space.Grow(-3), Asphalt.Lerp(color, 0.45f));
    }

    private static Item RoomItem(ContentDatabase content, string name, string floorId, string description)
    {
        var floor = content.FloorTypes.Get(floorId);
        var building = content.Balance.Building;
        return new Item(name, floor.Cost, "/tile", "Drag a box  ·  floor + walls + door  ·  R: door side",
            description + $" Costs {Ui.Money(floor.Cost)}/tile, {Ui.Money(building.WallCost)}/m of wall and {Ui.Money(building.DoorCost)} for the door.",
            new BuildTool(BuildToolKind.Room, floorId), Swatch(img => DrawRoomShell(img, Color.FromHtml(floor.PlaceholderColor))), "Drag to size");
    }

    private static Item FloorItem(FloorTypeDef floor, string description) =>
        new(floor.Name, floor.Cost, "/tile", "Drag to paint", description,
            new BuildTool(BuildToolKind.Floor, floor.Id), Swatch(img => DrawFloor(img, Color.FromHtml(floor.PlaceholderColor))));

    private static Item ObjectItem(ObjectDef def)
    {
        string where = def.Placement switch
        {
            PlacementArea.Indoor => "indoors",
            PlacementArea.Outdoor => "outdoors",
            _ => "inside or out",
        };
        return new Item(def.Name, def.Cost, "", $"{def.Width}×{def.Height} tiles  ·  {where}", def.Description,
            new BuildTool(BuildToolKind.Object, def.Id), Swatch(img => DrawFootprint(img, def.Width, def.Height, Color.FromHtml(def.PlaceholderColor))));
    }

    private static string Title(string id) =>
        System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(id.Replace('_', ' '));

    // ------------------------------------------------------------------ swatches

    private static Texture2D Swatch(Action<Image> draw)
    {
        var image = Image.CreateEmpty(SwatchSize.X, SwatchSize.Y, false, Image.Format.Rgba8);
        image.Fill(Colors.Transparent);
        draw(image);
        return ImageTexture.CreateFromImage(image);
    }

    private static Rect2I Centered(int width, int height) =>
        new((SwatchSize.X - width) / 2, (SwatchSize.Y - height) / 2, width, height);

    private static void DrawFootprint(Image image, int width, int height, Color color)
    {
        if (height > width)
        {
            (width, height) = (height, width); // lie long things down so they fit the card
        }

        int tile = Math.Min(20,Math.Min((SwatchSize.X - 8) / width, (SwatchSize.Y - 8) / height));
        var rect = Centered(width * tile, height * tile);
        image.FillRect(rect, new Color(0, 0, 0, 0.6f));
        image.FillRect(rect.Grow(-1), color);
    }

    private static void DrawFloor(Image image, Color color)
    {
        var rect = Centered(60, 36);
        image.FillRect(rect, color);
        var line = color.Darkened(0.18f);
        for (int x = rect.Position.X + 12; x < rect.End.X; x += 12)
        {
            image.FillRect(new Rect2I(x, rect.Position.Y, 1, rect.Size.Y), line);
        }

        for (int y = rect.Position.Y + 12; y < rect.End.Y; y += 12)
        {
            image.FillRect(new Rect2I(rect.Position.X, y, rect.Size.X, 1), line);
        }
    }

    /// <summary>The lot, with the strip being offered in gold on one side.</summary>
    private static void DrawLand(Image image, LandSide side)
    {
        image.FillRect(Centered(68, 42), Grass);
        var lot = Centered(36, 24);
        image.FillRect(lot, Asphalt);
        var strip = side switch
        {
            LandSide.West => new Rect2I(lot.Position.X - 12, lot.Position.Y, 12, lot.Size.Y),
            LandSide.East => new Rect2I(lot.End.X, lot.Position.Y, 12, lot.Size.Y),
            _ => new Rect2I(lot.Position.X, lot.Position.Y - 8, lot.Size.X, 8),
        };
        image.FillRect(strip, new Color(1f, 0.85f, 0.35f));
    }

    private static void DrawRoomOutline(Image image)
    {
        image.FillRect(Centered(64, 40), Grass);
        var room = Centered(48, 30);
        image.FillRect(room, WallInk);
        image.FillRect(room.Grow(-3), RoomFloor);
    }

    private static void DrawRoomShell(Image image, Color floor)
    {
        image.FillRect(Centered(64, 40), Grass);
        var room = Centered(48, 30);
        image.FillRect(room, WallInk);
        image.FillRect(room.Grow(-3), floor);
        image.FillRect(new Rect2I(room.Position.X + 18, room.End.Y - 3, 12, 3), DoorInk);
    }

    private static void DrawWallWithGap(Image image, Color fill)
    {
        var floor = Centered(60, 36);
        image.FillRect(floor, RoomFloor);
        int y = floor.Position.Y + 16;
        image.FillRect(new Rect2I(floor.Position.X, y, floor.Size.X, 4), WallInk);
        image.FillRect(new Rect2I(floor.Position.X + 20, y, 20, 4), fill);
    }

    private static void DrawStalls(Image image)
    {
        var lot = Centered(60, 40);
        image.FillRect(lot, Asphalt);
        for (int i = 0; i < 3; i++)
        {
            image.FillRect(new Rect2I(lot.Position.X + 4 + i * 18, lot.Position.Y + 4, 2, lot.Size.Y - 8), StallInk);
        }

        image.FillRect(new Rect2I(lot.Position.X + 4, lot.Position.Y + 4, 38, 2), StallInk);
    }

    private static void DrawCross(Image image)
    {
        var color = UiTheme.Negative;
        int size = 30;
        int left = (SwatchSize.X - size) / 2;
        int top = (SwatchSize.Y - size) / 2;
        for (int i = 0; i < size; i++)
        {
            image.FillRect(new Rect2I(left + i - 1, top + i - 1, 3, 3), color);
            image.FillRect(new Rect2I(left + size - 1 - i - 1, top + i - 1, 3, 3), color);
        }
    }

    // ------------------------------------------------------------------ styles

    private static void StyleCard(Button card)
    {
        card.AddThemeStyleboxOverride("normal", Style(UiTheme.Raised, UiTheme.Raised, 0));
        card.AddThemeStyleboxOverride("hover", Style(UiTheme.Hover, UiTheme.Hover, 0));
        var picked = Style(new Color(UiTheme.Accent, 0.14f), UiTheme.Accent, 2);
        card.AddThemeStyleboxOverride("pressed", picked);
        card.AddThemeStyleboxOverride("hover_pressed", picked);
    }

    private static StyleBoxFlat Style(Color background, Color border, int borderWidth, int padX = 4)
    {
        var box = UiTheme.Box(background, padX, 4);
        box.BorderColor = border;
        box.SetBorderWidthAll(borderWidth);
        return box;
    }
}
