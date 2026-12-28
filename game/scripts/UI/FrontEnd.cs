using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Title screen. No simulation is created or advanced until a game is chosen.</summary>
public partial class FrontEnd : Control
{
    internal static string? InitialPage { get; set; }
    private ContentDatabase _content = null!;
    private VBoxContainer _page = null!;
    private Label _status = null!;
    private bool _busy;
    private Button _resumeButton = null!;
    private readonly List<Button> _navigation = [];
    public override void _Ready()
    {
        GameSettings.Apply(GetTree().Root);
        var args=OS.GetCmdlineUserArgs();
        if(!args.Contains("--menu") && (args.Contains("--demo") || args.Contains("--empty-lot") || args.Any(a=>a.StartsWith("--scenario=") || a.StartsWith("--window="))))
        {
            Callable.From(()=>GetTree().ChangeSceneToFile("res://scenes/Main.tscn")).CallDeferred(); return;
        }
        Theme=UiTheme.Create(); SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); Resized+=QueueRedraw;
        try { _content=ContentDatabase.Load(new GodotContentSource("res://data")); }
        catch(ContentLoadException ex) { AddChild(Ui.Text(ex.Message,900,UiTheme.Negative,16)); return; }
        var center=new CenterContainer(); center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); AddChild(center);
        var title=Ui.Label("CAR DEALERSHIP TYCOON",UiTheme.Accent,36);
        var subtitle=Ui.Label("Start small, or take over an established dealership.",UiTheme.Muted,16);
        var nav=Ui.Column(10);
        Button Nav(string name,Action action)
        {
            var button=Ui.Button(name,()=>{if(!_busy)action();}); button.CustomMinimumSize=new Vector2(250,48);
            nav.AddChild(button);_navigation.Add(button);
            return button;
        }
        _resumeButton = Nav("Continue", () => { if (LatestReadableSave() is { } slot) Launch(new("used_lot_1985", 1, slot)); });
        RefreshContinueButton();
        Nav("New Game",ShowNewGame); Nav("Load Game",ShowLoad); Nav("Scenarios",ShowScenarios); Nav("Settings",ShowSettings); Nav("Quit to Desktop",()=>GetTree().Quit());
        nav.AddChild(Ui.Spacer(18));
        nav.AddChild(Ui.Text($"1985\nA procedural car world and a dealership of your own.\n\n{GameVersion.FullLabel}", 245, UiTheme.Muted, 14));
        var panel=new PanelContainer { CustomMinimumSize=new Vector2(670,480) };
        var scroll=new ScrollContainer { HorizontalScrollMode=ScrollContainer.ScrollMode.Disabled,CustomMinimumSize=new Vector2(640,450) };
        _page=Ui.Column(12);_page.SizeFlagsHorizontal=SizeFlags.ExpandFill;scroll.AddChild(_page);panel.AddChild(scroll);
        _status=Ui.Text("",940,UiTheme.Negative,14);
        var layout=Ui.Column(10,title,subtitle,Ui.Spacer(8),Ui.Row(28,nav,panel),_status);
        center.AddChild(layout);
        void FitViewport()
        {
            var vp = GetViewportRect().Size;
            float panelH = Mathf.Clamp(vp.Y - 260f, 320f, 480f);
            float panelW = Mathf.Clamp(vp.X - 360f, 520f, 670f);
            panel.CustomMinimumSize = new Vector2(panelW, panelH);
            scroll.CustomMinimumSize = new Vector2(panelW - 30f, panelH - 30f);
            _status.CustomMinimumSize = new Vector2(Mathf.Min(940f, vp.X - 60f), 0);
            float navH = vp.Y < 780f ? 40f : 48f;
            foreach (var btn in _navigation) btn.CustomMinimumSize = new Vector2(250, navH);
        }
        Resized += FitViewport;
        FitViewport();
        ShowWelcome();
        string? page = InitialPage ?? args.FirstOrDefault(a => a.StartsWith("--menu-page="))?.Split('=', 2)[1];
        InitialPage = null;
        if (page == "scenarios") ShowScenarios(); else if (page == "settings") ShowSettings(); else if (page == "load") ShowLoad(); else if (page == "new") ShowNewGame();
    }
    public override void _Draw()
    {
        // A faint top-down parking lot behind everything; the opaque menu panels sit on top of it.
        DrawRect(new Rect2(Vector2.Zero,Size),Color.FromHtml("#10171F"));
        var line=Color.FromHtml("#1C2631"); var blue=Color.FromHtml("#1F2A36"); var tan=Color.FromHtml("#2C2620");
        for(float y=40,row=0;y<Size.Y;y+=130,row++)
        {
            DrawRect(new Rect2(0,y+100,Size.X,4),line);
            for(float x=20+(row%2)*30,col=0;x<Size.X;x+=62,col++)
            {
                DrawRect(new Rect2(x,y,48,90),line,false,2);
                int pick=(int)(row*7+col*3)%5;
                if(pick<3) DrawRect(new Rect2(x+9,y+10,30,68),pick==1?tan:blue);
            }
        }
    }
    private void Clear(string title,int navIndex=-1)
    {
        for(int i=0;i<_navigation.Count;i++) _navigation[i].Modulate=i==navIndex?UiTheme.Accent:Colors.White;
        foreach(var child in _page.GetChildren()){_page.RemoveChild(child);child.QueueFree();}
        _status.Text=""; _page.AddChild(Ui.Label(title,UiTheme.Accent,23));
    }
    private void ShowWelcome()
    {
        Clear("Your next dealership");
        _page.AddChild(Ui.Text("First time playing? Click New Game for a small office, three starter cars, and guided first-week goals that walk you through buying, hiring, repairs, and sales.",600,null,16));
        _page.AddChild(new HSeparator());
        _page.AddChild(Ui.Text("Want to jump straight into a busy lot? Scenarios offers three established dealerships: a small used lot, a mixed new-and-used dealer, or a full regional auto center.",600,null,16));
        _page.AddChild(Ui.Text("Tips: Press F1 anytime for controls, F5/F9 to quicksave and quickload, and the game autosaves at the start of each month. Share logs from Menu → Open logs folder if you spot a bug.",600,UiTheme.Muted,14));
    }
    private LineEdit SeedBox()
    {
        var seed=new LineEdit {PlaceholderText="World seed (optional)",CustomMinimumSize=new Vector2(310,36)};
        _page.AddChild(seed);_page.AddChild(Ui.Text("Leave blank for a new world. Reuse a seed to replay the same generated car industry.",600,UiTheme.Muted,13));return seed;
    }
    private void Start(string scenario, LineEdit seed, bool enableTutorial = true)
    {
        ulong value=0;
        if(seed.Text.Trim().Length>0 && (!ulong.TryParse(seed.Text.Trim(),out value)||value==0)){_status.Text="Enter a positive whole-number seed, or leave it blank.";return;}
        if(value==0)value=(ulong)System.Random.Shared.NextInt64(1,long.MaxValue);
        Launch(new(scenario, value, null, enableTutorial));
    }
    private void ShowNewGame()
    {
        Clear("New Game",1);var scenario=_content.Scenarios.Get("used_lot_1985");
        int startCredit = BankLoans.StartingCreditScore(scenario.Id);
        _page.AddChild(Ui.Text(scenario.Description,600,null,16));
        _page.AddChild(Ui.Text($"Cash: {Ui.Money(scenario.StartingCash)}. Car-loan limit: {Ui.Money(scenario.FloorplanCreditLimit)}. Business credit: {startCredit} ({BankLoans.CreditRating(startCredit)}).\nStarts with a small sales office, restroom and three used cars for sale (a commuter car, a family car and a work truck), bought on car loans. No employees yet.",600,UiTheme.Muted,14));
        var seed=SeedBox();
        var tutorial = new CheckBox
        {
            Text = "Enable guided tutorial (recommended for first-time players)",
            FocusMode = FocusModeEnum.None,
            ButtonPressed = true,
        };
        _page.AddChild(tutorial);
        _page.AddChild(UiTheme.Primary(Ui.Button("Start new game", () => Start(scenario.Id, seed, tutorial.ButtonPressed))));
    }
    private void ShowScenarios()
    {
        Clear("Choose a starting dealership",3);
        var scenarios=_content.Scenarios.Where(s=>s.Layout!=ScenarioLayout.Starter).OrderBy(s=>s.Layout).ToArray();
        var pick=new OptionButton {FocusMode=FocusModeEnum.None};
        foreach(var s in scenarios)pick.AddItem((s.Layout==ScenarioLayout.UsedLot?"Early: ":s.Layout==ScenarioLayout.MixedDealer?"Mid: ":"Late: ")+s.Name);
        _page.AddChild(pick);
        var description=Ui.Text("",600,null,16);var money=Ui.Text("",600,UiTheme.Muted,14);_page.AddChild(description);_page.AddChild(money);
        var seed=SeedBox();var play=UiTheme.Primary(Ui.Button("Start scenario",()=>Start(scenarios[pick.Selected].Id,seed)));
        void ShowSelected()
        {
            var s=scenarios[pick.Selected];description.Text=s.Description;
            int startCredit = BankLoans.StartingCreditScore(s.Id);
            money.Text=$"Cash: {Ui.Money(s.StartingCash)}. Car-loan limit: {Ui.Money(s.FloorplanCreditLimit)}. Business credit: {startCredit} ({BankLoans.CreditRating(startCredit)}).\nExisting buildings and equipment are included. Starting cars carry normal car loans and running costs apply.";
            play.Text="Play "+s.Name;
        }
        pick.ItemSelected+=_=>ShowSelected();pick.Select(0);ShowSelected();_page.AddChild(play);
    }
    private void ShowLoad()
    {
        Clear("Load Game", 2);
        var summaries = SaveFiles.ListSummaries(_content);
        if (summaries.Count == 0)
        {
            _page.AddChild(Ui.Text("No saved games yet. Use Save game in the game menu to name a save, or press F5 for a quicksave.", 560, null, 16));
            return;
        }

        var list = Ui.List(["Save", "Dealership", "Date", "Cash", "Saved"], [145, 135, 85, 80, 105], new Vector2(0, 200));
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var root = list.CreateItem();
        foreach (var s in summaries)
        {
            var row = list.CreateItem(root);
            row.SetMetadata(0, s.Name);
            row.SetText(0, SaveFiles.DisplayName(s.Name));
            row.SetText(1, s.Readable ? s.ScenarioName : "Unreadable");
            row.SetText(2, s.DateText);
            row.SetText(3, s.Readable ? Ui.Money(s.Cash) : "—");
            row.SetText(4, s.SavedAtUtc > DateTime.MinValue ? s.SavedAtUtc.ToString("yyyy-MM-dd HH:mm") : "—");
            if (!s.Readable) row.SetCustomColor(1, UiTheme.Negative);
            else if (SaveFiles.IsReservedSlot(s.Name)) row.SetCustomColor(0, UiTheme.Accent);
        }

        var details = Ui.Text(string.Empty, 540, UiTheme.Muted, 14);
        var detailCard = Ui.Callout(details, UiTheme.PanelBorder);
        var load = UiTheme.Primary(Ui.Button("Load selected game", () =>
        {
            if (list.GetSelected() is { } item)
            {
                string slot = item.GetMetadata(0).AsString();
                if (summaries.FirstOrDefault(s => s.Name == slot) is { Readable: true })
                    Launch(new("used_lot_1985", 1, slot));
            }
        }));
        var rename = Ui.Button("Rename", () =>
        {
            if (list.GetSelected() is not { } item) return;
            string slot = item.GetMetadata(0).AsString();
            if (SaveFiles.IsReservedSlot(slot)) return;
            OpenRenameDialog(slot, summaries);
        });
        var delete = Ui.Button("Delete", () =>
        {
            if (list.GetSelected() is not { } item) return;
            ConfirmDeleteSave(item.GetMetadata(0).AsString());
        });
        var openFolder = UiTheme.Ghost(Ui.Button("Open saves folder", () =>
        {
            System.IO.Directory.CreateDirectory(SaveFiles.GlobalDirectory);
            OS.ShellOpen(SaveFiles.GlobalDirectory);
        }));

        void ShowSelected()
        {
            var slot = list.GetSelected()?.GetMetadata(0).AsString();
            var s = summaries.FirstOrDefault(x => x.Name == slot);
            if (s is null)
            {
                details.Text = "Select a saved game.";
                details.Modulate = UiTheme.Muted;
                load.Disabled = rename.Disabled = delete.Disabled = true;
                return;
            }

            if (!s.Readable)
            {
                details.Text = $"{SaveFiles.DisplayName(s.Name)} ({s.Kind})\nCannot load this save: {s.Error}";
                details.Modulate = UiTheme.Negative;
            }
            else
            {
                string flags = (s.Bankrupt ? " · BANKRUPT" : string.Empty) + (s.Sandbox ? " · Sandbox" : string.Empty);
                string kb = s.SizeBytes > 0 ? $" · {Math.Max(1, s.SizeBytes / 1024):N0} KB" : string.Empty;
                details.Text = $"{SaveFiles.DisplayName(s.Name)} ({s.Kind})\n"
                    + $"{s.ScenarioName}{flags} · {s.DateText}\n"
                    + $"Cash: {Ui.Money(s.Cash)} · Credit: {s.CreditScore} · Cars: {s.Cars}{kb}\n"
                    + $"Saved {s.SavedAtUtc:yyyy-MM-dd HH:mm} UTC";
                details.Modulate = Colors.White;
            }

            load.Disabled = !s.Readable;
            rename.Disabled = SaveFiles.IsReservedSlot(s.Name);
            delete.Disabled = false;
        }

        list.ItemSelected += ShowSelected;
        Ui.OnRowDoubleClick(list, meta =>
        {
            string slot = meta.AsString();
            if (summaries.FirstOrDefault(s => s.Name == slot) is { Readable: true })
                Launch(new("used_lot_1985", 1, slot));
        });
        root.GetFirstChild()?.Select(0);
        ShowSelected();
        _page.AddChild(list);
        _page.AddChild(detailCard);
        _page.AddChild(Ui.WrappingRow(8, load, rename, delete, openFolder));
    }

    private void ConfirmDeleteSave(string slot)
    {
        var dialog = new ConfirmationDialog
        {
            Title = "Delete saved game?",
            DialogText = $"Delete saved game “{SaveFiles.DisplayName(slot)}”? This cannot be undone.",
            OkButtonText = "Delete",
            MinSize = new Vector2I(380, 0),
            Theme = UiTheme.Create(),
        };
        AddChild(dialog);
        dialog.Confirmed += () =>
        {
            dialog.QueueFree();
            try
            {
                SaveFiles.Delete(slot);
                RefreshContinueButton();
                ShowLoad();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                _status.Text = $"Could not delete save: {ex.Message}";
            }
        };
        dialog.Canceled += dialog.QueueFree;
        dialog.PopupCentered();
    }

    private void OpenRenameDialog(string oldName, IReadOnlyList<SaveSummary> summaries)
    {
        var dialog = new ConfirmationDialog
        {
            Title = "Rename saved game",
            OkButtonText = "Rename",
            MinSize = new Vector2I(400, 0),
            Theme = UiTheme.Create(),
        };
        var input = new LineEdit { Text = oldName, PlaceholderText = "New save name", MaxLength = 48, ClearButtonEnabled = true };
        var error = Ui.Text(string.Empty, 360, UiTheme.Negative, 12);
        bool Validate()
        {
            string target = input.Text.Trim();
            string? msg = SaveFiles.NameError(target);
            if (msg is null && summaries.Any(s => s.Name.Equals(target, StringComparison.OrdinalIgnoreCase)
                && !s.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase)))
                msg = $"A save named “{target}” already exists.";
            error.Text = msg ?? string.Empty;
            dialog.GetOkButton().Disabled = msg is not null;
            return msg is null;
        }
        input.TextChanged += _ => Validate();
        dialog.AddChild(Ui.Column(6, input, error));
        AddChild(dialog);
        dialog.Confirmed += () =>
        {
            string target = input.Text.Trim();
            dialog.QueueFree();
            try
            {
                SaveFiles.Rename(oldName, target);
                RefreshContinueButton();
                ShowLoad();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            {
                _status.Text = $"Could not rename save: {ex.Message}";
            }
        };
        dialog.Canceled += dialog.QueueFree;
        Validate();
        dialog.PopupCentered();
        input.GrabFocus();
        input.SelectAll();
    }

    private void RefreshContinueButton()
    {
        string? latest = LatestReadableSave();
        _resumeButton.Visible = latest is not null;
        _resumeButton.TooltipText = latest is null ? string.Empty : $"Resume “{SaveFiles.DisplayName(latest)}”, your most recent save.";
    }

    private string? LatestReadableSave() =>
        SaveFiles.ListSummaries(_content).FirstOrDefault(s => s.Readable)?.Name;

    private void ShowSettings(){Clear("Settings",4);_page.AddChild(SettingsPanel.Create(GetTree().Root, 590));}
    private void Launch(GameLaunchRequest request)
    {
        if(_busy)return;_busy=true;foreach(var b in _navigation)b.Disabled=true;
        _status.Text="Loading dealership...";GameLaunch.Set(request);
        Callable.From(()=>
        {
            var result=GetTree().ChangeSceneToFile("res://scenes/Main.tscn");
            if(result!=Error.Ok){_busy=false;foreach(var b in _navigation)b.Disabled=false;_status.Text="Could not open game: "+result;GameLaunch.Take();}
        }).CallDeferred();
    }
}
