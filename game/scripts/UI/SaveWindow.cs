using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Save;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Manual save/load manager: create, overwrite, inspect, load, rename, and delete saved games.</summary>
public partial class SaveWindow : HudWindow
{
    private GameSession _session = null!;
    private LineEdit _name = null!;
    private Button _save = null!;
    private Label _status = null!;
    private Tree _list = null!;
    private Label _detail = null!;
    private Button _loadBtn = null!;
    private Button _renameBtn = null!;
    private Button _deleteBtn = null!;

    private ConfirmationDialog _replace = null!;
    private ConfirmationDialog _loadConfirm = null!;
    private ConfirmationDialog _deleteConfirm = null!;
    private ConfirmationDialog _renameDialog = null!;
    private LineEdit _renameInput = null!;
    private Label _renameError = null!;

    private string? _pendingOverwrite;
    private string? _pendingLoad;
    private string? _pendingDelete;
    private string? _pendingRename;
    private string? _liveAuctionBlock;
    private string _selectedSlot = string.Empty;
    private IReadOnlyList<SaveSummary> _summaries = [];
    private bool _needsList = true;
    private bool _suppressSelect;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Save game", new Vector2(680, 0));

        _name = new LineEdit { PlaceholderText = "Save name", ClearButtonEnabled = true, MaxLength = 48, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _save = UiTheme.Primary(Ui.Button("Save", ConfirmOrWrite));
        _name.TextChanged += _ => UpdateInput();
        _name.TextSubmitted += _ => ConfirmOrWrite();
        _status = Ui.Text(string.Empty, 630, UiTheme.Muted, 13);

        _list = Ui.List(["Save", "Dealership", "Date", "Cash", "Saved"], [165, 165, 100, 90, 110], new Vector2(0, 210));
        _list.ItemSelected += OnRowSelected;
        Ui.OnRowDoubleClick(_list, meta =>
        {
            string slot = meta.AsString();
            if (FindSummary(slot) is { Readable: true }) ConfirmLoad(slot);
        });
        Ui.OnRowContextClick(_list, OpenRowMenu);

        _detail = Ui.Text("Select a saved game to inspect, load, rename, or delete it.", 600, UiTheme.Muted, 13);
        var detailCard = Ui.Callout(_detail, UiTheme.PanelBorder);

        _loadBtn = Ui.Button("Load", () => { if (SelectedSummary() is { Readable: true } s) ConfirmLoad(s.Name); },
            "Load the selected saved game (replaces your current session)");
        _renameBtn = Ui.Button("Rename", () => { if (SelectedSummary() is { } s && !SaveFiles.IsReservedSlot(s.Name)) OpenRename(s.Name); },
            "Rename the selected manual save");
        _deleteBtn = Ui.Button("Delete", () => { if (SelectedSummary() is { } s) ConfirmDelete(s.Name); },
            "Permanently delete the selected save file");
        var openFolder = UiTheme.Ghost(Ui.Button("Open saves folder", () =>
        {
            System.IO.Directory.CreateDirectory(SaveFiles.GlobalDirectory);
            OS.ShellOpen(SaveFiles.GlobalDirectory);
        }, "Open the saves folder on disk"));

        Body.AddChild(Ui.Column(8,
            Ui.Row(8, _name, _save),
            _status,
            _list,
            detailCard,
            Ui.WrappingRow(8, _loadBtn, _renameBtn, _deleteBtn, openFolder)));

        BuildDialogs();
        Closed += HideDialogsAndReset;
        session.SimulationReplaced += () =>
        {
            _name.Text = string.Empty;
            _selectedSlot = string.Empty;
            HideDialogsAndReset();
            UpdateInput();
        };
        UpdateInput();
    }

    private void BuildDialogs()
    {
        _replace = new ConfirmationDialog { Title = "Replace saved game?", OkButtonText = "Replace save", MinSize = new Vector2I(380, 0) };
        _replace.Confirmed += () =>
        {
            if (_pendingOverwrite is { } target) Write(target, overwrite: true);
            _pendingOverwrite = null;
        };
        _replace.Canceled += () => _pendingOverwrite = null;
        AddChild(_replace);

        _loadConfirm = new ConfirmationDialog { Title = "Load saved game?", OkButtonText = "Load game", MinSize = new Vector2I(380, 0) };
        _loadConfirm.Confirmed += () =>
        {
            if (_pendingLoad is { } target) DoLoad(target);
            _pendingLoad = null;
        };
        _loadConfirm.Canceled += () => _pendingLoad = null;
        AddChild(_loadConfirm);

        _deleteConfirm = new ConfirmationDialog { Title = "Delete saved game?", OkButtonText = "Delete", MinSize = new Vector2I(380, 0) };
        _deleteConfirm.Confirmed += () =>
        {
            if (_pendingDelete is { } target) DoDelete(target);
            _pendingDelete = null;
        };
        _deleteConfirm.Canceled += () => _pendingDelete = null;
        AddChild(_deleteConfirm);

        _renameDialog = new ConfirmationDialog { Title = "Rename saved game", OkButtonText = "Rename", MinSize = new Vector2I(400, 0) };
        _renameInput = new LineEdit { PlaceholderText = "New save name", MaxLength = 48, ClearButtonEnabled = true };
        _renameError = Ui.Text(string.Empty, 360, UiTheme.Negative, 12);
        _renameInput.TextChanged += _ => ValidateRename();
        _renameInput.TextSubmitted += _ =>
        {
            if (ValidateRename())
            {
                _renameDialog.Hide();
                DoRename();
            }
        };
        _renameDialog.AddChild(Ui.Column(6, _renameInput, _renameError));
        _renameDialog.Confirmed += DoRename;
        _renameDialog.Canceled += () => _pendingRename = null;
        AddChild(_renameDialog);
    }

    private void HideDialogsAndReset()
    {
        _replace.Hide();
        _loadConfirm.Hide();
        _deleteConfirm.Hide();
        _renameDialog.Hide();
        _pendingOverwrite = _pendingLoad = _pendingDelete = _pendingRename = null;
        _needsList = true;
    }

    private SaveSummary? FindSummary(string name) =>
        _summaries.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private SaveSummary? SelectedSummary() =>
        string.IsNullOrEmpty(_selectedSlot) ? null : FindSummary(_selectedSlot);

    private void OnRowSelected()
    {
        if (_suppressSelect || _list.GetSelected() is not { } item) return;
        _selectedSlot = item.GetMetadata(0).AsString();
        if (!string.IsNullOrEmpty(_selectedSlot) && !SaveFiles.IsReservedSlot(_selectedSlot))
        {
            _name.Text = _selectedSlot;
        }

        UpdateInput();
        RefreshSelection();
    }

    private void OpenRowMenu(int _, Vector2 position)
    {
        if (_list.GetSelected() is not { } item) return;
        string slot = item.GetMetadata(0).AsString();
        if (FindSummary(slot) is not { } summary) return;

        var options = new List<ContextOption>();
        if (summary.Readable)
        {
            options.Add(new("Load", () => ConfirmLoad(slot)));
        }

        if (!SaveFiles.IsReservedSlot(slot))
        {
            options.Add(new("Overwrite with current game", () =>
            {
                _name.Text = slot;
                ConfirmOrWrite();
            }, _session.Sim.LiveAuctionBlock));
            options.Add(new("Rename…", () => OpenRename(slot)));
        }

        options.Add(new("Delete…", () => ConfirmDelete(slot)));
        _session.ShowContextMenu(position, options);
    }

    private void UpdateInput()
    {
        string name = _name.Text.Trim();
        _liveAuctionBlock = _session.Sim.LiveAuctionBlock;
        var error = _liveAuctionBlock ?? SaveFiles.NameError(name);
        _save.Disabled = error is not null;
        if (_liveAuctionBlock is not null)
        {
            _status.Text = _liveAuctionBlock;
            _status.Modulate = UiTheme.Negative;
        }
        else if (name.Length > 0 && error is not null)
        {
            _status.Text = error;
            _status.Modulate = UiTheme.Negative;
        }
        else
        {
            _status.Text = string.Empty;
        }
    }

    private void ConfirmOrWrite()
    {
        if (_replace.Visible) return;
        if (_session.Sim.LiveAuctionBlock is not null)
        {
            UpdateInput();
            return;
        }

        string name = _name.Text.Trim();
        if (SaveFiles.NameError(name) is not null) return;

        string? existing = SaveFiles.ListNames().FirstOrDefault(slot => slot.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            Write(name, overwrite: false);
            return;
        }

        _pendingOverwrite = existing;
        _replace.DialogText = $"Replace the saved game “{existing}” with your current dealership?";
        _replace.PopupCentered();
    }

    private void Write(string name, bool overwrite)
    {
        try
        {
            _session.Sim.ProcessCommands();
            if (_session.Sim.LiveAuctionBlock is not null)
            {
                UpdateInput();
                return;
            }

            SaveFiles.Save(_session.Sim, name, overwrite);
            _session.LogDiagnostic("save", $"SaveSlot ok slot=\"{name}\" overwrite={overwrite} day={_session.Sim.Today} cash={_session.Sim.Ledger.Cash}");
            _selectedSlot = name;
            _status.Text = $"Saved as “{name}”.";
            _status.Modulate = UiTheme.Positive;
            _needsList = true;
            Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning(ex.Message);
            _session.LogDiagnostic("save", $"SaveSlot FAILED slot=\"{name}\" err={ex.Message}");
            _status.Text = !overwrite && SaveFiles.Exists(name) ? "This save already exists. Choose a different name or confirm replacement."
                : "Could not write the save. Check that the save folder is writable.";
            _status.Modulate = UiTheme.Negative;
        }
    }

    private void ConfirmLoad(string slot)
    {
        if (_loadConfirm.Visible || FindSummary(slot) is not { Readable: true }) return;
        _pendingLoad = slot;
        _loadConfirm.DialogText = $"Load “{SaveFiles.DisplayName(slot)}”? Unsaved progress in the current game will be lost.";
        _loadConfirm.PopupCentered();
    }

    private void DoLoad(string slot)
    {
        try
        {
            var sim = SaveFiles.Load(_session.Content, slot);
            _session.ReplaceSimulation(sim);
            _session.LogDiagnostic("save", $"LoadSlot ok slot=\"{slot}\" day={sim.Today} cash={sim.Ledger.Cash}");
            _session.Notify($"Loaded “{SaveFiles.DisplayName(slot)}”.");
        }
        catch (Exception ex) when (ex is SaveLoadException or IOException or UnauthorizedAccessException or FormatException)
        {
            GD.PushWarning(ex.Message);
            _session.LogDiagnostic("save", $"LoadSlot FAILED slot=\"{slot}\" err={ex.Message}");
            _status.Text = $"Could not load save: {ex.Message}";
            _status.Modulate = UiTheme.Negative;
        }
    }

    private void ConfirmDelete(string slot)
    {
        if (_deleteConfirm.Visible) return;
        _pendingDelete = slot;
        _deleteConfirm.DialogText = $"Delete saved game “{SaveFiles.DisplayName(slot)}”? This cannot be undone.";
        _deleteConfirm.PopupCentered();
    }

    private void DoDelete(string slot)
    {
        try
        {
            SaveFiles.Delete(slot);
            _session.LogDiagnostic("save", $"DeleteSlot ok slot=\"{slot}\"");
            if (_selectedSlot.Equals(slot, StringComparison.OrdinalIgnoreCase)) _selectedSlot = string.Empty;
            if (_name.Text.Trim().Equals(slot, StringComparison.OrdinalIgnoreCase)) _name.Text = string.Empty;
            _status.Text = $"Deleted “{SaveFiles.DisplayName(slot)}”.";
            _status.Modulate = UiTheme.Muted;
            _needsList = true;
            Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            GD.PushWarning(ex.Message);
            _status.Text = $"Could not delete save: {ex.Message}";
            _status.Modulate = UiTheme.Negative;
        }
    }

    private void OpenRename(string slot)
    {
        _pendingRename = slot;
        _renameInput.Text = slot;
        ValidateRename();
        _renameDialog.PopupCentered();
        _renameInput.GrabFocus();
        _renameInput.SelectAll();
    }

    private bool ValidateRename()
    {
        if (_pendingRename is null) return false;
        string target = _renameInput.Text.Trim();
        string? err = SaveFiles.NameError(target);
        if (err is null && _summaries.Any(s => s.Name.Equals(target, StringComparison.OrdinalIgnoreCase)
            && !s.Name.Equals(_pendingRename, StringComparison.OrdinalIgnoreCase)))
        {
            err = $"A save named “{target}” already exists.";
        }

        _renameError.Text = err ?? string.Empty;
        _renameDialog.GetOkButton().Disabled = err is not null;
        return err is null;
    }

    private void DoRename()
    {
        if (_pendingRename is not { } oldName) return;
        _pendingRename = null;
        string newName = _renameInput.Text.Trim();
        try
        {
            SaveFiles.Rename(oldName, newName);
            _session.LogDiagnostic("save", $"RenameSlot ok from=\"{oldName}\" to=\"{newName}\"");
            _selectedSlot = newName;
            _name.Text = newName;
            _status.Text = $"Renamed to “{newName}”.";
            _status.Modulate = UiTheme.Positive;
            _needsList = true;
            Refresh();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            GD.PushWarning(ex.Message);
            _status.Text = $"Could not rename save: {ex.Message}";
            _status.Modulate = UiTheme.Negative;
        }
    }

    private void RefreshSelection()
    {
        var summary = SelectedSummary();
        if (summary is null)
        {
            _detail.Text = _summaries.Count == 0
                ? "No saved games yet. Enter a name above and click Save."
                : "Select a saved game to inspect, load, rename, or delete it.";
            _detail.Modulate = UiTheme.Muted;
            _loadBtn.Disabled = _renameBtn.Disabled = _deleteBtn.Disabled = true;
            return;
        }

        if (!summary.Readable)
        {
            _detail.Text = $"{SaveFiles.DisplayName(summary.Name)} ({summary.Kind})\nUnreadable save: {summary.Error}";
            _detail.Modulate = UiTheme.Negative;
        }
        else
        {
            string flags = (summary.Bankrupt ? " · BANKRUPT" : string.Empty) + (summary.Sandbox ? " · Sandbox" : string.Empty);
            string kb = summary.SizeBytes > 0 ? $" · {Math.Max(1, summary.SizeBytes / 1024):N0} KB" : string.Empty;
            _detail.Text = $"{SaveFiles.DisplayName(summary.Name)} ({summary.Kind})\n"
                + $"{summary.ScenarioName}{flags} · {summary.DateText}\n"
                + $"Cash: {Ui.Money(summary.Cash)} · Credit: {summary.CreditScore} · Cars: {summary.Cars}{kb}\n"
                + $"Saved {summary.SavedAtUtc:yyyy-MM-dd HH:mm} UTC";
            _detail.Modulate = Colors.White;
        }

        _loadBtn.Disabled = !summary.Readable;
        _renameBtn.Disabled = SaveFiles.IsReservedSlot(summary.Name);
        _deleteBtn.Disabled = false;
    }

    protected override void Refresh()
    {
        if (_liveAuctionBlock != _session.Sim.LiveAuctionBlock) UpdateInput();
        if (!_needsList)
        {
            RefreshSelection();
            return;
        }

        _needsList = false;
        _summaries = SaveFiles.ListSummaries(_session.Content);
        _suppressSelect = true;
        _list.Clear();
        var root = _list.CreateItem();
        TreeItem? selectedItem = null;
        foreach (var s in _summaries)
        {
            var row = _list.CreateItem(root);
            row.SetMetadata(0, s.Name);
            row.SetText(0, SaveFiles.DisplayName(s.Name));
            row.SetText(1, s.Readable ? s.ScenarioName : "Unreadable");
            row.SetText(2, s.DateText);
            row.SetText(3, s.Readable ? Ui.Money(s.Cash) : "—");
            row.SetText(4, s.SavedAtUtc > DateTime.MinValue ? s.SavedAtUtc.ToString("yyyy-MM-dd HH:mm") : "—");
            if (!s.Readable)
            {
                row.SetCustomColor(1, UiTheme.Negative);
            }
            else if (SaveFiles.IsReservedSlot(s.Name))
            {
                row.SetCustomColor(0, UiTheme.Accent);
            }

            if (s.Name.Equals(_selectedSlot, StringComparison.OrdinalIgnoreCase))
            {
                selectedItem = row;
            }
        }

        if (selectedItem is not null)
        {
            selectedItem.Select(0);
        }
        else if (!string.IsNullOrEmpty(_selectedSlot))
        {
            _selectedSlot = string.Empty;
        }

        _suppressSelect = false;
        RefreshSelection();
    }
}
