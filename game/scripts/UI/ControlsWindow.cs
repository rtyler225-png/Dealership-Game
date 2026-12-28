using DealershipTycoon.Game.Core;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Every key and mouse control in one place (F1, or the ? button).</summary>
public partial class ControlsWindow : HudWindow
{
    private static readonly (string Group, (string Keys, string Action)[] Rows)[] Sections =
    [
        ("Camera", [
            ("WASD / arrow keys", "Pan"),
            ("Middle mouse drag", "Pan"),
            ("Mouse at the window edge", "Pan (turn off in the Menu)"),
            ("Mouse wheel  /  + -", "Zoom in and out"),
            ("Q  /  E", "Floor up / down"),
        ]),
        ("Time", [
            ("Space", "Pause / resume"),
            ("1  /  2  /  3  /  4", "1×, 2×, 4×, or 8× (back to Live from Build)"),
        ]),
        ("Play", [
            ("Left click a car", "Open its card (price, fix it up, sell it)"),
            ("Double-click a car's picture", "Show the car on the lot"),
            ("Double-click a person in a list", "Show them on the lot"),
            ("Hover a person on the lot", "Inspect name, district, mood, or current task"),
            ("Left click a person on the lot", "Open their deal, Sales floor row, or Staff card"),
            ("Left click a $ marker on the lot", "Meet a walk-in private seller (appraise & make a cash offer)"),
            ("Drag a car to a parking space", "Move it there"),
            ("Right-click an item or row", "Show actions for it"),
            ("Right-click a person on the lot", "View staff, open shopper on Sales floor, or open Wiki dossier"),
            ("Click the HUD City pill", "Jump straight to City & Demographics charts"),
            ("Drag on empty ground (or Shift-drag)", "Select the parking spaces and cars in a box"),
            ("Right-click inside the box", "Mark the spaces or act on the cars; Esc drops the box"),
            ("Right-click empty ground", "Close the car card or cancel a parking move"),
        ]),
        ("Build (the game pauses)", [
            ("Tab  (or B)", "Build mode on / off"),
            ("Left click / drag", "Place, paint, draw walls, drag a room or a row of parking spaces"),
            ("Click a parking space or object", "Pick it up to move it (free)"),
            ("Hold Ctrl", "Demolish (click, or drag a box)"),
            ("R", "Rotate (for rooms: which side the door is on)"),
            ("G", "Grid on / off"),
            ("Right-click", "Cancel a tool, or show options for a placed item"),
            ("Esc", "Cancel, then leave Build mode"),
        ]),
        ("Screens", [
            ("O", "Dealership Desk and recent trading"),
            ("I  U  K  H  F  Y  P  C  M", "Cars, Auction, Repairs, Staff, Money, Analytics, Policies, Wiki, Market"),
            ("Ctrl+F in Cars or Auction", "Search the list"),
            ("Ctrl+A in a table", "Select all matching rows"),
            ("Ctrl-click / Shift-click", "Toggle one row / select a range"),
            ("Drag a column title / edge", "Move / resize a column"),
            ("Right-click a column title", "Choose visible columns"),
            ("Drag a divider", "Resize adjacent panels"),
            ("Drag horizontal dividers or grips", "Resize tables & charts vertically (double-click a grip to reset)"),
            ("Click an underlined dock tab", "Close that open window (or unroll it if minimized)"),
            ("↑ / ↓ in a number field", "Change by 1, or by 5 with Shift"),
            ("Esc", "Close the front window, or open the Menu"),
            ("Ctrl+X", "Close every window"),
            ("Drag a title bar", "Move a window; – rolls it up, double-click too"),
            ("Drag the lower-right grip", "Resize a window"),
            ("F1", "This list"),
            ("F5  /  F9", "Quicksave / quickload"),
        ]),
        ("At the auction (a car on the block)", [
            ("Space  /  Enter", "Bid one step"),
            ("J", "Jump three steps (nervous dealers may fold)"),
            ("X", "Drop out"),
            ("Enter on a car in the list", "Put it on the block"),
        ]),
        ("Deals", [
            ("Enter in the price or offer box", "Send counter-offer or cash offer"),
        ]),
    ];

    public void Bind(GameSession session)
    {
        BuildFrame("Controls", new Vector2(640, 0));
        var columns = Ui.Row(28);
        var left = Ui.Column(10);
        var right = Ui.Column(10);
        columns.AddChild(left);
        columns.AddChild(right);
        Body.AddChild(columns);

        for (int i = 0; i < Sections.Length; i++)
        {
            var (group, rows) = Sections[i];
            var grid = new GridContainer { Columns = 2 };
            grid.AddThemeConstantOverride("h_separation", 14);
            grid.AddThemeConstantOverride("v_separation", 3);
            foreach (var (keys, action) in rows)
            {
                var keyLabel = Ui.Label(keys, UiTheme.Accent, 14);
                keyLabel.CustomMinimumSize = new Vector2(205, 0);
                keyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                grid.AddChild(keyLabel);
                grid.AddChild(Ui.Text(action, 355, null, 14));
            }

            (i < 4 ? left : right).AddChild(Ui.Column(3, Ui.Label(group, UiTheme.Muted, 14), grid));
        }
    }

    protected override void Refresh()
    {
    }
}
