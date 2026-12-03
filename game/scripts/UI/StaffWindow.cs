using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.People;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Your staff (needs, what they're doing, sales) and this week's candidates to hire.</summary>
public partial class StaffWindow : HudWindow
{
    private GameSession _session = null!;
    private GridContainer _staffGrid = null!;
    private GridContainer _candidateGrid = null!;
    private Label _summary = null!;
    private string _signature = string.Empty;

    public void Bind(GameSession session)
    {
        _session = session;
        BuildFrame("Staff", new Vector2(900, 520));

        _summary = Ui.Label(string.Empty, UiTheme.Muted);
        Body.AddChild(_summary);

        Body.AddChild(Ui.Label("Your staff", UiTheme.Accent));
        _staffGrid = new GridContainer { Columns = 8 };
        _staffGrid.AddThemeConstantOverride("h_separation", 16);
        Body.AddChild(_staffGrid);

        Body.AddChild(new HSeparator());
        Body.AddChild(Ui.Label("Looking for work this week (new list every Monday)", UiTheme.Accent));
        _candidateGrid = new GridContainer { Columns = 6 };
        _candidateGrid.AddThemeConstantOverride("h_separation", 16);
        Body.AddChild(_candidateGrid);

        var help = Ui.Label(
            "Salespeople help waiting customers, take test drives and haggle. Porters drive cars when you move them. "
            + "Mechanics fix up and clean cars in your repair shop. Everyone needs a restroom and a break room, or they slow down and quit.",
            UiTheme.Muted);
        help.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        help.CustomMinimumSize = new Vector2(860, 0);
        Body.AddChild(help);
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        var content = _session.Content;

        long payroll = sim.Staff.Sum(s => s.DailyWage);
        _summary.Text = $"{sim.Staff.Count} on staff  ·  payroll {Ui.Money(payroll)} per open day";

        string signature = string.Join(';', sim.Staff.Select(s => $"{s.Id}:{Doing(s)}:{(int)s.Energy / 10}{(int)s.Hunger / 10}{(int)s.Bladder / 10}:{s.CarsSold}"))
                           + "|" + string.Join(';', sim.State.Candidates.Select(c => c.Id));
        if (signature == _signature)
        {
            return;
        }

        _signature = signature;
        Clear(_staffGrid);
        Clear(_candidateGrid);

        foreach (string header in new[] { "Name", "Role", "Skill", "Traits", "Wage/day", "Needs (energy, food, restroom)", "Doing", "" })
        {
            _staffGrid.AddChild(Ui.Label(header, UiTheme.Muted));
        }

        foreach (var staff in sim.Staff)
        {
            _staffGrid.AddChild(Ui.Label(staff.Name));
            _staffGrid.AddChild(Ui.Label(FormatRoleWithSpecialty(staff)));
            _staffGrid.AddChild(Ui.Label(Stars(staff.Skill)));
            _staffGrid.AddChild(Ui.Label(TraitNames(staff)));
            _staffGrid.AddChild(Ui.Label(Ui.Money(staff.DailyWage)));
            _staffGrid.AddChild(NeedBars(staff));
            var doing = Ui.Label(staff.Role == "salesperson" ? $"{Doing(staff)}  ·  {staff.CarsSold} sold" : Doing(staff));
            _staffGrid.AddChild(doing);
            int id = staff.Id;
            _staffGrid.AddChild(Ui.Button("Let go", () => _session.Issue(new FireCommand(id))));
        }

        if (sim.Staff.Count == 0)
        {
            _staffGrid.AddChild(Ui.Label("Nobody yet: you're running the place alone.", UiTheme.Muted));
        }

        foreach (string header in new[] { "Name", "Role", "Skill", "Traits", "Wage/day", "" })
        {
            _candidateGrid.AddChild(Ui.Label(header, UiTheme.Muted));
        }

        foreach (var candidate in sim.State.Candidates)
        {
            _candidateGrid.AddChild(Ui.Label(candidate.Name));
            _candidateGrid.AddChild(Ui.Label(FormatRoleWithSpecialty(candidate)));
            _candidateGrid.AddChild(Ui.Label(Stars(candidate.Skill)));
            var traits = Ui.Label(TraitNames(candidate));
            traits.TooltipText = string.Join("\n", candidate.Traits.Select(t => content.Traits.TryGet(t, out var def) ? $"{def.Name}: {def.Description}" : t));
            traits.MouseFilter = MouseFilterEnum.Pass;
            _candidateGrid.AddChild(traits);
            _candidateGrid.AddChild(Ui.Label(Ui.Money(candidate.DailyWage)));
            int id = candidate.Id;
            _candidateGrid.AddChild(UiTheme.Primary(Ui.Button("Hire", () => _session.Issue(new HireCommand(id)))));
        }
    }

    private static void Clear(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            node.RemoveChild(child);
            child.QueueFree();
        }
    }

    private string RoleName(string role) => _session.Content.Roles.TryGet(role, out var def) ? def.Name : role;

    private string FormatRoleWithSpecialty(StaffMember staff) =>
        staff.Specialty == StaffSpecialty.None
            ? RoleName(staff.Role)
            : $"{RoleName(staff.Role)} · {SpecialtyName(staff.Specialty)}";

    private static string SpecialtyName(StaffSpecialty specialty) => specialty switch
    {
        StaffSpecialty.BodyPaint => "Body & Paint",
        _ => specialty.ToString(),
    };

    private string TraitNames(StaffMember staff) =>
        string.Join(", ", staff.Traits.Select(t => _session.Content.Traits.TryGet(t, out var def) ? def.Name : t));

    private static string Stars(double skill)
    {
        int stars = Math.Clamp((int)Math.Round(skill * 5), 1, 5);
        return new string('*', stars) + new string('-', 5 - stars);
    }

    private static Control NeedBars(StaffMember staff)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        foreach (double value in new[] { staff.Energy, staff.Hunger, staff.Bladder })
        {
            var bar = new ProgressBar
            {
                MinValue = 0,
                MaxValue = 100,
                Value = value,
                ShowPercentage = false,
                CustomMinimumSize = new Vector2(48, 12),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
            };
            bar.Modulate = value < 25 ? UiTheme.Negative : value < 50 ? UiTheme.Accent : UiTheme.Positive;
            row.AddChild(bar);
        }

        return row;
    }

    private string Doing(StaffMember staff)
    {
        if (_session.Sim.FindPerson(staff.PersonId)?.Staff is not { } mind)
        {
            return "Off shift";
        }

        return mind.Task switch
        {
            StaffTask.GoingToPost => "Heading to post",
            StaffTask.Idle => "Waiting for work",
            StaffTask.GoingToNeed or StaffTask.UsingNeed => mind.Need switch
            {
                NeedKind.Bladder => "Restroom break",
                NeedKind.Hunger => "Lunch",
                _ => "Coffee break",
            },
            StaffTask.GoingToCustomer or StaffTask.Talking => "With a customer",
            StaffTask.TestDrive => "On a test drive",
            StaffTask.Negotiating => "Negotiating",
            StaffTask.GoingToOffice or StaffTask.Signing => "Signing a deal",
            StaffTask.GoingToCar or StaffTask.Driving => "Moving a car",
            StaffTask.GoingToLift or StaffTask.Inspecting => "Inspecting a car",
            StaffTask.Repairing => "Repairing",
            StaffTask.Detailing => "Cleaning a car",
            StaffTask.Leaving => "Going home",
            _ => mind.Task.ToString(),
        };
    }
}
