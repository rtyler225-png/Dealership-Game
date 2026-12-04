using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.People;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Pick an employee or candidate; their needs, job and next action stay together.</summary>
public partial class StaffWindow : HudWindow
{
    private GameSession _session = null!;
    private Tree _list = null!;
    private Label _summary = null!, _name = null!, _role = null!, _advice = null!, _needs = null!, _traits = null!, _sales = null!;
    private Button _hire = null!, _actions = null!;
    private OptionButton _mode = null!;
    private int _selected;
    private bool _candidates;
    private string _roster = "";
    private readonly Dictionary<int, TreeItem> _items = [];

    public void Bind(GameSession session)
    {
        _session = session;
        _candidates = OS.GetCmdlineUserArgs().Contains("--staff-candidates");
        BuildFrame("Staff", new Vector2(970, 0));
        _summary = Ui.Text("", 930, UiTheme.Muted, 14);
        Body.AddChild(_summary);
        _mode = new OptionButton { FocusMode = FocusModeEnum.None };
        _mode.AddItem("Your employees"); _mode.AddItem("People you can hire"); _mode.Select(_candidates ? 1 : 0);
        _mode.ItemSelected += index => { _candidates = index == 1; _selected = 0; _roster = ""; Refresh(); };
        _list = Ui.List(["Name", "Job", "Daily pay", "Status"], [170, 115, 96, 130], new Vector2(515, 430));
        _list.ItemSelected += () => { if (_list.GetSelected() is { } item) { _selected = (int)item.GetMetadata(0); RefreshDetails(); } };
        Ui.OnRowContextClick(_list, OpenStaffMenu);
        Ui.OnRowDoubleClick(_list, id => _session.LocateStaff(id.AsInt32()));
        session.StaffRequested += id => { ShowPerson(id); session.ShowWindow("staff"); };
        _name = Ui.Label("", UiTheme.Accent, 20);
        _role = Ui.Text("", 370, null, 14);
        _advice = Ui.Text("", 340, null, 14);
        _hire = UiTheme.Primary(Ui.Button("Hire this person", () => _session.Issue(new HireCommand(_selected))));
        _actions = Ui.ActionsButton(position => OpenStaffMenu(_selected, position));
        _needs = Ui.Text("", 370, null, 14);
        _traits = Ui.Text("", 370, UiTheme.Muted, 13);
        _sales = Ui.Text("", 370, null, 13);
        var details = Ui.Column(8, Ui.Row(8, _name, _actions), _role, Ui.Callout(_advice, UiTheme.Accent), _hire, _needs, _sales);
        details.AddChild(Ui.Section("Personality and experience", false, out var extra));
        extra.AddChild(_traits);
        Body.AddChild(Ui.ListAndDetails(Ui.Column(8, _mode, _list), details, 400, 470));
        Body.AddChild(Ui.Text("New people apply on auction days; a bigger lot and more cars sold bring more of them. Employees need a restroom and a break room to stay productive.", 930, UiTheme.Muted, 13));
    }

    private void ShowPerson(int id)
    {
        var sim = _session.Sim;
        bool candidate = sim.State.Candidates.Any(c => c.Id == id);
        if (!candidate && sim.FindStaff(id) is null) return;

        _candidates = candidate;
        _mode.Select(candidate ? 1 : 0);
        _selected = id;
        if (_items.TryGetValue(id, out var row)) row.Select(0);
        Refresh();
    }

    private void OpenStaffMenu(int id, Vector2 position)
    {
        var sim = _session.Sim;
        var person = sim.FindStaff(id) ?? sim.State.Candidates.FirstOrDefault(c => c.Id == id);
        if (person is null) return;

        var options = new List<ContextOption>
        {
            new("View staff details", () => ShowPerson(id)),
            new("Open staff profile in Wiki", () => _session.ShowWikiPage("staff:" + id)),
        };
        if (sim.FindStaff(id) is null)
            options.Add(new($"Hire · {Ui.Money(person.DailyWage)}/day", () => _session.Issue(new HireCommand(id))));
        else
        {
            options.Add(new("Show on lot", () => _session.LocateStaff(id)));
            bool driving = sim.FindPerson(person.PersonId)?.Staff?.Task is StaffTask.TestDrive or StaffTask.Driving;
            options.Add(new("Let employee go…", () => _session.Issue(new FireCommand(id)),
                driving ? "Wait until they finish driving." : null,
                $"Let {person.Name} go? Their current work will stop."));
        }
        _session.ShowContextMenu(position, options);
    }

    protected override void Refresh()
    {
        var sim = _session.Sim;
        _summary.Text = $"{sim.Staff.Count} employees. Daily pay on open days: {Ui.Money(sim.Staff.Sum(s => s.DailyWage))}. {sim.State.Candidates.Count} people available to hire.";
        var people = (_candidates ? sim.State.Candidates : sim.Staff).ToList();
        string key = $"{_candidates}|" + string.Join(',', people.Select(s => s.Id));
        if (key != _roster)
        {
            _roster = key; _list.Clear(); _items.Clear(); var root = _list.CreateItem();
            if (people.All(s => s.Id != _selected)) _selected = people.FirstOrDefault()?.Id ?? 0;
            foreach (var person in people)
            {
                var item = _list.CreateItem(root); item.SetMetadata(0, person.Id); _items[person.Id] = item;
                if (person.Id == _selected) item.Select(0);
            }
        }
        foreach (var person in people)
        {
            var item = _items[person.Id];
            item.SetText(0, person.Name); item.SetTooltipText(0, person.Name);
            item.SetText(1, RoleName(person.Role)); item.SetText(2, Ui.Money(person.DailyWage));
            item.SetText(3, _candidates ? "Available" : Doing(person)); item.SetTooltipText(3, Doing(person));
        }
        RefreshDetails();
    }

    private void RefreshDetails()
    {
        var sim = _session.Sim;
        var person = (_candidates ? sim.State.Candidates : sim.Staff).FirstOrDefault(s => s.Id == _selected);
        _hire.Visible = person is not null && _candidates;
        _actions.Visible = person is not null;
        _needs.Visible = person is not null && !_candidates;
        _sales.Visible = person is not null && !_candidates && person.Role == "salesperson";
        if (person is null) { _name.Text = _candidates ? "No candidates available" : "No employees yet"; _role.Text = ""; _advice.Text = "Choose People you can hire to find help for your dealership."; _traits.Text = ""; return; }
        _name.Text = person.Name;
        _role.Text = $"{RoleName(person.Role)}. Pay: {Ui.Money(person.DailyWage)} per open day.\nSkill: {Math.Clamp((int)Math.Round(person.Skill * 5), 1, 5)} out of 5.";
        string job = person.Role switch { "salesperson" => "Helps customers, takes test drives and negotiates sales.", "porter" => "Moves cars between parking spaces and the shop.", _ => "Inspects, repairs and cleans cars in your repair shop." };
        bool needsHelp = Math.Min(person.Energy, Math.Min(person.Hunger, person.Bladder)) < 25;
        _advice.Text = _candidates ? $"{job} Hiring adds {Ui.Money(person.DailyWage)} to daily pay."
            : needsHelp ? "Needs a break. Check that a restroom and a break room are built and reachable." : $"{Doing(person)}. {job}";
        _needs.Text = $"Energy: {person.Energy:0}%\nFood: {person.Hunger:0}%\nRestroom comfort: {person.Bladder:0}%";
        _sales.Text = $"Cars sold: {person.CarsSold}. Sales profit: {Ui.Money(person.GrossProfit)}.";
        string specialty = person.Specialty == StaffSpecialty.None ? "No specialty" : person.Specialty == StaffSpecialty.BodyPaint ? "Body and paint" : person.Specialty.ToString();
        _traits.Text = $"Specialty: {specialty}.\n" + string.Join("\n", person.Traits.Select(t => _session.Content.Traits.TryGet(t, out var d) ? $"{d.Name}: {d.Description}" : t));
    }

    private string RoleName(string role) => _session.Content.Roles.TryGet(role, out var def) ? def.Name : role;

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
            StaffTask.ShowingCar => "Showing a car",
            StaffTask.TestDrive => "On a test drive",
            StaffTask.Negotiating => "Negotiating",
            StaffTask.GoingToOffice or StaffTask.Signing => "Signing a deal",
            StaffTask.GoingToCar or StaffTask.Driving => "Moving a car",
            StaffTask.GoingToLift or StaffTask.Inspecting => "Inspecting a car",
            StaffTask.Repairing => "Repairing",
            StaffTask.Detailing => "Cleaning a car",
            StaffTask.ReturningToJob => "Back to work",
            StaffTask.Leaving => "Going home",
            _ => mind.Task.ToString(),
        };
    }
}
