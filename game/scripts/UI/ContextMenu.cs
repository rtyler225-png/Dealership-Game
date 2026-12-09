using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>One popup for the whole HUD. The clicked screen supplies its available actions.</summary>
public partial class ContextMenu : PopupMenu
{
    private GameSession? _session;
    private IReadOnlyList<ContextOption> _options = [];
    private ConfirmationDialog _confirmation = null!;
    private Action? _confirmed;
    private string _confirmSummary = string.Empty;

    public void Bind(GameSession session)
    {
        _session = session;
        session.ContextMenuRequested += Open;
        session.ConfirmRequested += Confirm;
        session.SimulationReplaced += CancelAll;
        session.ModeChanged += CancelAll;
        IdPressed += Choose;
        _confirmation = new ConfirmationDialog { Title = "Confirm action", MinSize = new Vector2I(360, 0) };
        _confirmation.Confirmed += () =>
        {
            _session?.LogDiagnostic("ui", $"ConfirmAccepted text=\"{_confirmSummary}\"");
            var run = _confirmed;
            _confirmed = null;
            run?.Invoke();
        };
        _confirmation.Canceled += () =>
        {
            if (_confirmed is not null) _session?.LogDiagnostic("ui", $"ConfirmCanceled text=\"{_confirmSummary}\"");
            _confirmed = null;
        };
        GetParent().AddChild(_confirmation);
    }

    private void Open(Vector2 position, IReadOnlyList<ContextOption> options)
    {
        Hide();
        Clear();
        _options = options;
        for (int i = 0; i < options.Count; i++)
        {
            var option = options[i];
            if (ReferenceEquals(option, ContextOption.Separator))
            {
                AddSeparator(string.Empty, i);
                continue;
            }

            AddItem(option.Label, i);
            if (option.Unavailable is { } reason)
            {
                SetItemDisabled(i, true);
                SetItemTooltip(i, reason);
            }
        }

        if (options.Count > 0)
            PopupOnParent(new Rect2I((Vector2I)position, Vector2I.Zero));
    }

    private void Choose(long id)
    {
        if (id < 0 || id >= _options.Count || _options[(int)id] is not { Unavailable: null } option) return;
        Dismiss();
        if (option.Confirmation is not { } message)
        {
            option.Run();
            return;
        }

        Confirm(message, option.Run);
    }

    private void Confirm(string message, Action run)
    {
        _confirmed = run;
        _confirmSummary = message.Replace('\r', ' ').Replace('\n', ' ');
        if (_confirmSummary.Length > 100) _confirmSummary = _confirmSummary[..100] + "...";
        _session?.LogDiagnostic("ui", $"ConfirmShown text=\"{_confirmSummary}\"");
        _confirmation.DialogText = message;
        _confirmation.PopupCentered();
    }

    private void Dismiss()
    {
        _options = [];
        Hide();
    }

    private void CancelAll()
    {
        Dismiss();
        _confirmed = null;
        _confirmation.Hide();
    }
}
