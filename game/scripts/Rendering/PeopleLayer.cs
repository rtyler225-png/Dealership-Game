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

    private static readonly Color HoverRing = new(1f, 0.92f, 0.45f, 0.95f);
    private static readonly Color CardBg = new(0.10f, 0.12f, 0.15f, 0.95f);
    private static readonly Color CardBorder = new(0.20f, 0.24f, 0.29f, 1f);

    private GameSession? _session;

    public void Bind(GameSession session) => _session = session;

    public override void _Process(double delta) => QueueRedraw();

    private static Person? PersonAt(GameSession session, Vector2 canvasPoint, double radiusM = 0.45)
    {
        var point = session.Projection.ToWorld(canvasPoint);
        double maxDistSq = radiusM * radiusM;
        return session.Sim.People.Values.LastOrDefault(p => p.OnMap && p.Position.DistanceSquaredTo(point) <= maxDistSq);
    }

    public override void _UnhandledInput(InputEvent input)
    {
        if (_session is not { Mode: InteractionMode.Play, ParkingMoveCars.Count: 0 } session
            || input is not InputEventMouseButton { Pressed: true } click) return;

        var canvasPoint = GetCanvasTransform().AffineInverse() * click.Position;
        var person = PersonAt(session, canvasPoint);
        if (person is null) return;

        if (click.ButtonIndex == MouseButton.Left)
        {
            if (session.Sim.OpenDeals.FirstOrDefault(d => d.CustomerPersonId == person.Id || d.SalespersonPersonId == person.Id) is { } deal)
                session.RequestDeal(deal.Id);
            else if (person.PrivateSeller is { } seller && session.Sim.FindPrivateOffer(seller.OfferId) is { Status: DealershipTycoon.Sim.Deals.PrivateOfferStatus.Open })
                session.RequestPrivateOffer(seller.OfferId);
            else if (person.Customer is not null)
                session.ShowSalesFloor(person.Id);
            else if (person.Staff is { } staff)
                session.ShowStaff(staff.StaffId);
            else
                return;

            GetViewport().SetInputAsHandled();
            return;
        }

        if (click.ButtonIndex != MouseButton.Right) return;

        var options = new List<ContextOption>();
        if (person.Staff is { } rightStaff)
        {
            options.Add(new("View employee", () => session.ShowStaff(rightStaff.StaffId)));
            if (session.Sim.State.PeopleRegistry.ContainsKey(rightStaff.StaffId))
                options.Add(new("Open Wiki dossier", () => session.ShowWikiPage("person:" + rightStaff.StaffId)));
        }
        if (person.Customer is { } customer)
        {
            options.Add(new("View on Sales floor", () => session.ShowSalesFloor(person.Id)));
            if (session.Sim.State.PeopleRegistry.ContainsKey(customer.PersonProfileId))
                options.Add(new($"Open Wiki dossier ({customer.Name})", () => session.ShowWikiPage("person:" + customer.PersonProfileId)));
        }
        if (person.PrivateSeller is { } rightSeller)
        {
            if (session.Sim.FindPrivateOffer(rightSeller.OfferId) is { Status: DealershipTycoon.Sim.Deals.PrivateOfferStatus.Open })
                options.Add(new("Meet seller (Appraise / Offer)", () => session.RequestPrivateOffer(rightSeller.OfferId)));
            if (session.Sim.State.PeopleRegistry.ContainsKey(rightSeller.PersonProfileId))
                options.Add(new($"Open Wiki dossier ({rightSeller.Name})", () => session.ShowWikiPage("person:" + rightSeller.PersonProfileId)));
            options.Add(new("View car in Wiki", () => session.ShowWikiPage("car:" + rightSeller.CarId)));
        }
        if (session.Sim.OpenDeals.FirstOrDefault(d => d.CustomerPersonId == person.Id || d.SalespersonPersonId == person.Id) is { } openDeal)
            options.Add(new(openDeal.PlayerControlled ? "Open deal" : "Take over deal", () => session.RequestDeal(openDeal.Id)));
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

        if (_session.Mode == InteractionMode.Play && _session.ParkingMoveCars.Count == 0
            && GetViewport().GuiGetHoveredControl() is null
            && PersonAt(_session, GetGlobalMousePosition()) is { } hovered)
        {
            var at = projection.ToCanvas(hovered.Position);
            DrawArc(at, radius + 5f, 0, MathF.Tau, 28, HoverRing, 2.4f);
            DrawHoverCard(font, sim, hovered, at + new Vector2(0, -radius - 10), zoom);
        }
    }

    private void DrawHoverCard(Font font, DealershipTycoon.Sim.Simulation sim, Person person, Vector2 anchor, float zoom)
    {
        string line1;
        string line2;
        Color line2Color;
        string line3;

        if (person.Customer is { } customer)
        {
            string name = string.IsNullOrEmpty(customer.Name) ? "Shopper" : customer.Name;
            string district = customer.CityCitizenId != 0
                && sim.State.City.FindCitizen(customer.CityCitizenId) is { } citizen
                && sim.State.City.FindDistrict(citizen.DistrictId) is { } d
                ? $" · {d.Name}" : string.Empty;
            line1 = $"{name}{district}";

            string stage = customer.State switch
            {
                CustomerState.Arriving => "Arriving",
                CustomerState.Browsing => "Browsing",
                CustomerState.Looking => "Looking at car",
                CustomerState.GoingToWait or CustomerState.WaitingForHelp => "Waiting for help",
                CustomerState.WithSalesperson => "With salesperson",
                CustomerState.Signing => "Signing paperwork",
                CustomerState.Leaving => "Leaving",
                _ => "Visiting",
            };
            string loanTag = customer.Credit is not null ? " · Store loan" : string.Empty;
            string moodWord = customer.Mood >= 0.65 ? "Happy" : customer.Mood >= 0.35 ? "Patient" : "Frustrated";
            line2 = $"{stage}{loanTag} · {moodWord}";
            line2Color = customer.Mood >= 0.65 ? UI.UiTheme.Positive : customer.Mood >= 0.35 ? UI.UiTheme.Mixed : UI.UiTheme.Negative;
            bool inDeal = sim.OpenDeals.Any(deal => deal.CustomerPersonId == person.Id);
            line3 = inDeal ? "Click to open deal · Right-click for menu" : "Click for Sales floor · Right-click for menu";
        }
        else if (person.Staff is { } staff)
        {
            var member = sim.Staff.FirstOrDefault(s => s.Id == staff.StaffId);
            string role = staff.Role switch
            {
                "salesperson" => "Salesperson",
                "porter" => "Porter",
                "recon_tech" => "Mechanic",
                _ => "Staff",
            };
            line1 = $"{member?.Name ?? "Staff"} · {role}";

            string task = staff.Task switch
            {
                StaffTask.GoingToPost or StaffTask.Idle => "Idle",
                StaffTask.GoingToNeed or StaffTask.UsingNeed => "On break",
                StaffTask.GoingToCustomer => "Greeting customer",
                StaffTask.Talking => "Talking",
                StaffTask.ShowingCar => "Showing car",
                StaffTask.TestDrive => "Test drive",
                StaffTask.Negotiating => "Negotiating",
                StaffTask.GoingToOffice or StaffTask.Signing => "Closing paperwork",
                StaffTask.GoingToCar or StaffTask.Driving => "Moving car",
                StaffTask.GoingToLift or StaffTask.Inspecting => "Inspecting",
                StaffTask.Repairing => "Repairing",
                StaffTask.Detailing => "Detailing",
                StaffTask.ReturningToJob => "Returning to job",
                StaffTask.Leaving => "Going home",
                _ => "Working",
            };
            bool lowNeed = member is { LowestNeed: < 35 };
            line2 = lowNeed ? $"{task} · Needs break" : task;
            line2Color = lowNeed ? UI.UiTheme.Negative : UI.UiTheme.TextPrimary;
            bool inDeal = sim.OpenDeals.Any(deal => deal.SalespersonPersonId == person.Id);
            line3 = inDeal ? "Click to open deal · Right-click for menu" : "Click for Staff · Right-click for menu";
        }
        else if (person.PrivateSeller is { } seller)
        {
            string name = string.IsNullOrEmpty(seller.Name) ? "Walk-in seller" : seller.Name;
            string district = string.IsNullOrEmpty(seller.Hometown) ? string.Empty : $" · {seller.Hometown}";
            line1 = $"{name}{district}";
            string carText = sim.FindAnyCar(seller.CarId) is { } car ? sim.Describe(car) : "Car";
            line2 = $"Walk-in seller · {carText}";
            line2Color = UI.UiTheme.Positive;
            line3 = "Click to appraise & make an offer";
        }
        else
        {
            return;
        }

        float scale = Math.Max(0.55f, zoom);
        int headSize = (int)Math.Round(13 / scale);
        int subSize = (int)Math.Round(12 / scale);
        int hintSize = (int)Math.Round(10 / scale);
        float padX = 8 / scale;
        float padY = 6 / scale;
        float gap = 3 / scale;

        var s1 = font.GetStringSize(line1, HorizontalAlignment.Left, -1, headSize);
        var s2 = font.GetStringSize(line2, HorizontalAlignment.Left, -1, subSize);
        var s3 = font.GetStringSize(line3, HorizontalAlignment.Left, -1, hintSize);
        float width = Math.Max(s1.X, Math.Max(s2.X, s3.X)) + padX * 2;
        float height = s1.Y + s2.Y + s3.Y + gap * 2 + padY * 2;

        var rect = new Rect2(anchor.X - width / 2, anchor.Y - height, width, height);
        DrawRect(rect, CardBg);
        DrawRect(rect, CardBorder, filled: false, width: Math.Max(1f, 1.2f / scale));

        float x = rect.Position.X + padX;
        float y1 = rect.Position.Y + padY + s1.Y * 0.82f;
        float y2 = y1 + gap + s2.Y;
        float y3 = y2 + gap + s3.Y;
        DrawString(font, new Vector2(x, y1), line1, HorizontalAlignment.Left, -1, headSize, UI.UiTheme.TextPrimary);
        DrawString(font, new Vector2(x, y2), line2, HorizontalAlignment.Left, -1, subSize, line2Color);
        DrawString(font, new Vector2(x, y3), line3, HorizontalAlignment.Left, -1, hintSize, UI.UiTheme.Muted);
    }

    private (Color Color, string Letter) Look(Person person, VisualTheme theme)
    {
        if (person.PrivateSeller is { } seller)
        {
            double mood = _session?.Sim.FindPrivateOffer(seller.OfferId)?.Mood ?? 0.7;
            var color = new Color(0.18f, 0.72f, 0.62f).Lerp(new Color(0.95f, 0.55f, 0.20f), (float)Math.Clamp(0.7 - mood, 0, 0.7) / 0.7f);
            return (color, "$");
        }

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
