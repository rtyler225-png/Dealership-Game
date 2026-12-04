using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>One popup for the whole HUD. The clicked screen supplies its available actions.</summary>
public partial class ContextMenu : PopupMenu
{
    private IReadOnlyList<ContextOption> _options = [];

    public void Bind(GameSession session)
    {
        session.ContextMenuRequested += Open;
        session.SimulationReplaced += Dismiss;
        session.ModeChanged += Dismiss;
        IdPressed += Choose;
    }

    private void Open(Vector2 position, IReadOnlyList<ContextOption> options)
    {
        Hide();
        Clear();
        _options = options;
        for (int i = 0; i < options.Count; i++)
        {
            var option = options[i];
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
        option.Run();
    }

    private void Dismiss()
    {
        _options = [];
        Hide();
    }
}
