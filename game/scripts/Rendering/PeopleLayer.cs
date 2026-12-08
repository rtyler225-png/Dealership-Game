using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.People;
using Godot;

namespace DealershipTycoon.Game.Rendering;

/// <summary>
/// Draws people as colored circles with a role letter (colors and shadow style from the Gemini Edition's
/// palette in visual_theme.json), and their thoughts in bubbles above them.
/// Text is sized against the camera zoom so bubbles stay readable when zoomed out.
/// </summary>
public partial class PeopleLayer : Node2D, ISessionView
{
    private static readonly Color Shadow = new(0, 0, 0, 0.28f);
    private static readonly Color Outline = new(0.05f, 0.05f, 0.08f);
    private static readonly Color BubbleColor = new(1f, 1f, 1f, 0.95f);
    private static readonly Color BubbleGood = new(0.85f, 1f, 0.85f, 0.95f);
    private static readonly Color BubbleBad = new(1f, 0.86f, 0.84f, 0.95f);
    private static readonly Color BubbleText = new(0.1f, 0.1f, 0.12f);

    private GameSession? _session;

    public void Bind(GameSession session) => _session = session;

    public override void _Process(double delta) => QueueRedraw();

    public override void _UnhandledInput(InputEvent input)
    {
        if (_session is not { Mode: InteractionMode.Play, ParkingMoveCars.Count: 0 } session
            || input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } click) return;

        var point = session.Projection.ToWorld(GetCanvasTransform().AffineInverse() * click.Position);
        var person = session.Sim.People.Values.LastOrDefault(p => p.OnMap && p.Position.DistanceSquaredTo(point) <= 0.38 * 0.38);
        if (person is null) return;

        var options = new List<ContextOption>();
        if (person.Staff is { } staff)
        {
            options.Add(new("View employee", () => session.ShowStaff(staff.StaffId)));
            if (session.Sim.State.PeopleRegistry.ContainsKey(staff.StaffId))
                options.Add(new("Open Wiki dossier", () => session.ShowWikiPage("person:" + staff.StaffId)));
        }
        if (person.Customer is { } customer)
        {
            options.Add(new("View on Sales floor", () => session.ShowSalesFloor(person.Id)));
            if (session.Sim.State.PeopleRegistry.ContainsKey(customer.PersonProfileId))
                options.Add(new($"Open Wiki dossier ({customer.Name})", () => session.ShowWikiPage("person:" + customer.PersonProfileId)));
        }
        if (session.Sim.OpenDeals.FirstOrDefault(d => d.CustomerPersonId == person.Id || d.SalespersonPersonId == person.Id) is { } deal)
            options.Add(new(deal.PlayerControlled ? "Open deal" : "Take over deal", () => session.RequestDeal(deal.Id)));
        if (options.Count == 0) return;

        session.ShowContextMenu(click.Position, options);
        GetViewport().SetInputAsHandled();
    }

    public override void _Draw()
    {
        if (_session is null)
        {
            return;
        }

        var sim = _session.Sim;
        var projection = _session.Projection;
        float zoom = GetViewport().GetCamera2D()?.Zoom.X ?? 1f;
        float radius = WorldProjection.PixelsPerMeter * 0.38f;
        var font = ThemeDB.FallbackFont;
        long now = sim.Clock.Tick;

        foreach (var person in sim.People.Values)
        {
            if (!person.OnMap)
            {
                continue;
            }

            var at = projection.ToCanvas(person.Position);
            var (color, letter) = Look(person, _session.Theme);
            DrawCircle(at + new Vector2(1.5f, 2f), radius, Shadow);
            DrawCircle(at, radius, color);
            DrawArc(at, radius, 0, MathF.Tau, 20, Colors.White, 1.8f);
            if (person.Customer is { PersonProfileId: > 0 and var pid }
                && sim.State.PeopleRegistry.TryGetValue(pid, out var profile)
                && profile.OwnershipHistory.Count > 0)
            {
                DrawArc(at, radius + 3f, 0, MathF.Tau, 24, Colors.Gold, 1.8f);
            }

            // A small nose dot shows which way they face.
            var facing = new Vector2(Mathf.Sin((float)person.Heading), -Mathf.Cos((float)person.Heading));
            DrawCircle(at + facing * (radius - 3), 2.5f, Colors.White);

            if (zoom >= 1f)
            {
                const int size = 11;
                var textSize = font.GetStringSize(letter, HorizontalAlignment.Left, -1, size);
                DrawString(font, at + new Vector2(-textSize.X / 2, textSize.Y / 3), letter, HorizontalAlignment.Left, -1, size, Colors.White);
            }
        }

        // Bubbles last, so they sit on top of everyone.
        foreach (var person in sim.People.Values)
        {
            if (!person.OnMap || person.Thought is not { } thought || now > person.ThoughtUntil)
            {
                continue;
            }

            DrawBubble(font, projection.ToCanvas(person.Position) + new Vector2(0, -radius - 4), thought, person.ThoughtPositive, zoom);
        }

        if (_session.SpotlightActive)
        {
            var spot = _session.SpotlightCarId != 0 ? _session.CarSpot(_session.SpotlightCarId) : _session.PersonSpot(_session.SpotlightPersonId);
            if (spot is { } marker && marker.Floor == _session.CurrentFloor)
            {
                float baseRadius = _session.SpotlightCarId != 0 ? 88 : 27;
                float pulse = 4 * MathF.Sin(Time.GetTicksMsec() / 135f);
                DrawArc(projection.ToCanvas(marker.Position), baseRadius + pulse, 0, MathF.Tau, 48, Colors.Gold, 3 / zoom, true);
            }
        }
    }

    private static (Color Color, string Letter) Look(Person person, VisualTheme theme)
    {
        if (person.Customer is { } customer)
        {
            // Customers fade toward red as they lose patience.
            var color = theme.Role("customer", new Color(0.61f, 0.42f, 0.91f)).Lerp(new Color(0.95f, 0.4f, 0.35f), (float)Math.Clamp(0.7 - customer.Mood, 0, 0.7) / 0.7f);
            return (color, "C");
        }

        return person.Staff?.Role switch
        {
            "salesperson" => (theme.Role("salesperson", new Color(0.23f, 0.51f, 0.96f)), "S"),
            "porter" => (theme.Role("porter", new Color(0.95f, 0.66f, 0.23f)), "P"),
            "recon_tech" => (theme.Role("recon_tech", new Color(0.88f, 0.35f, 0.28f)), "T"),
            _ => (Colors.White, "?"),
        };
    }

    private void DrawBubble(Font font, Vector2 anchor, string text, bool? positive, float zoom)
    {
        int size = (int)Math.Round(13 / Math.Max(0.5f, zoom));
        var textSize = font.GetStringSize(text, HorizontalAlignment.Left, -1, size);
        float pad = 5 / Math.Max(0.5f, zoom);
        var rect = new Rect2(anchor.X - textSize.X / 2 - pad, anchor.Y - textSize.Y - pad * 2, textSize.X + pad * 2, textSize.Y + pad * 1.5f);
        var fill = positive switch { true => BubbleGood, false => BubbleBad, _ => BubbleColor };
        DrawRect(rect, fill);
        DrawRect(rect, Outline, filled: false, width: 1f);
        var tail = new[] { new Vector2(anchor.X - pad, rect.End.Y), new Vector2(anchor.X + pad, rect.End.Y), anchor };
        DrawColoredPolygon(tail, fill);
        DrawString(font, new Vector2(rect.Position.X + pad, rect.End.Y - pad * 0.9f), text, HorizontalAlignment.Left, -1, size, BubbleText);
    }
}
