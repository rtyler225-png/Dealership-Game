using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Manual named checkpoints. The F5 quicksave has its own slot.</summary>
public partial class SaveWindow : HudWindow
{
    private GameSession _session = null!;
    private LineEdit _name = null!;
    private OptionButton _existing = null!;
    private Button _save = null!;
    private Label _status = null!;
    private ConfirmationDialog _replace = null!;
    private string? _pending;
    private string? _liveAuctionBlock;
    private IReadOnlyList<string> _names = [];
    private bool _needsList = true;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Save game", new Vector2(445, 0));
        _name = new LineEdit { PlaceholderText = "Save name", ClearButtonEnabled = true, MaxLength = 48 };
        _existing = new OptionButton { FocusMode = FocusModeEnum.None };
        _existing.ItemSelected += item =>
        {
            if (item <= 0 || item > _names.Count) return;
            _name.Text = _names[(int)item - 1];
            UpdateInput();
        };
        _save = UiTheme.Primary(Ui.Button("Save", ConfirmOrWrite));
        _name.TextChanged += _ => UpdateInput();
        _name.TextSubmitted += _ => ConfirmOrWrite();
        _status = Ui.Text(string.Empty, 405, UiTheme.Muted, 14);
        Body.AddChild(Ui.Column(8, _name, _existing, Ui.Row(8, _save), _status));

        _replace = new ConfirmationDialog
        {
            Title = "Replace saved game?",
            OkButtonText = "Replace save",
            MinSize = new Vector2I(360, 0),
        };
        AddChild(_replace);
        _replace.Confirmed += () =>
        {
            if (_pending is { } target) Write(target, overwrite: true);
            _pending = null;
        };
        _replace.Canceled += () => _pending = null;
        Closed += () => { _replace.Hide(); _pending = null; _needsList = true; };
        session.SimulationReplaced += () =>
        {
            _name.Text = string.Empty;
            _pending = null;
            _needsList = true;
            _replace.Hide();
            UpdateInput();
        };
        UpdateInput();
    }

    private void UpdateInput()
    {
        string name = _name.Text.Trim();
        _liveAuctionBlock = _session.Sim.LiveAuctionBlock;
        var error = _liveAuctionBlock ?? SaveFiles.NameError(name);
        _save.Disabled = error is not null;
        _status.Text = _liveAuctionBlock ?? (name.Length == 0 ? string.Empty : error ?? string.Empty);
        _status.Modulate = UiTheme.Negative;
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

        _pending = existing;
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

    protected override void Refresh()
    {
        if (_liveAuctionBlock != _session.Sim.LiveAuctionBlock) UpdateInput();
        // Poll only when opening the window or after a write, not on each HUD refresh.
        if (!_needsList) return;
        _needsList = false;
        _names = SaveFiles.ListNames().Where(name => SaveFiles.NameError(name) is null).ToArray();
        _existing.Clear();
        _existing.AddItem("Choose an existing save");
        foreach (string name in _names) _existing.AddItem(name);
        _existing.Select(0);
        _existing.Visible = _names.Count > 0;
    }
}
