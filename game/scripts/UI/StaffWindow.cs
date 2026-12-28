using DealershipTycoon.Game.Core;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.People;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>Pick an employee or candidate; their needs, job, interview status and skills stay together.</summary>
public partial class StaffWindow : HudWindow
{
    private GameSession _session = null!;
    private Tree _list = null!;
    private ColumnChooser _columns = null!;
    private Label _summary = null!, _name = null!, _role = null!, _advice = null!, _skill = null!, _subSkills = null!, _xpLabel = null!, _specialty = null!, _history = null!, _workRecord = null!;
    private ProgressBar _skillBar = null!, _energyBar = null!, _hungerBar = null!, _bladderBar = null!;
    private Label _energyPct = null!, _hungerPct = null!, _bladderPct = null!;
    private Control _needsBox = null!;
    private VBoxContainer _traitBox = null!;
    private Button _interview = null!, _hire = null!, _actions = null!, _wiki = null!;
    private Button _employeesTab = null!, _candidatesTab = null!;
    private int _selected;
    private bool _candidates;
    private string _roster = "";
    private readonly Dictionary<int, TreeItem> _items = [];

    public void Bind(GameSession session)
    {
        _session = session;
        _candidates = OS.GetCmdlineUserArgs().Contains("--staff-candidates");
        BuildFrame("Staff", new Vector2(1000, 0));
        _summary = Ui.Text("", 940, UiTheme.Muted, 14);
        Body.AddChild(_summary);
        var tabGroup = new ButtonGroup();
        _employeesTab = UiTheme.Tab(new Button { Text = "Your employees", TooltipText = "Current dealership staff", ButtonGroup = tabGroup });
        _candidatesTab = UiTheme.Tab(new Button { Text = "People you can hire", TooltipText = "Applicants available to interview and hire", ButtonGroup = tabGroup });
        _employeesTab.SetPressedNoSignal(!_candidates);
        _candidatesTab.SetPressedNoSignal(_candidates);
        _employeesTab.Pressed += () => SwitchView(false);
        _candidatesTab.Pressed += () => SwitchView(true);
        Body.AddChild(Ui.Row(2, _employeesTab, _candidatesTab));
        _list = Ui.DataList("staff", ["Name", "Job", "Skill", "Daily pay", "Status / notes"], [140, 100, 82, 78, 120],
            new Vector2(530, 430), () => { _roster = ""; Refresh(); }, out _columns);
        Ui.TableSelection(_list).Changed += () => { RefreshPayroll(); RefreshCandidateActions(); };
        _list.ItemSelected += () => { if (_list.GetSelected() is { } item) { _selected = (int)item.GetMetadata(0); RefreshDetails(); } };
        Ui.OnRowContextClick(_list, (id, position) => OpenStaffMenu(id, position, Ui.TableSelection(_list).Picked.Contains(id.ToString())));
        Ui.OnRowDoubleClick(_list, id => _session.LocateStaff(id.AsInt32()));
        session.StaffRequested += id => { ShowPerson(id); session.ShowWindow("staff"); };
        session.StaffCandidatesRequested += () => { ShowCandidates(); session.ShowWindow("staff"); };
        _name = Ui.Text("", 120, UiTheme.Accent, 20);
        _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _role = Ui.Text("", 370, null, 14);
        _advice = Ui.Text("", 340, null, 14);
        _interview = UiTheme.Primary(Ui.Button("Interview candidate", () => Interview(CandidateTargets()),
            "Meet this applicant to uncover their exact 0–100 skills and any hidden trait"));
        _hire = Ui.Button("Hire this person", () => Hire(CandidateTargets()));
        _wiki = Ui.Button("View in Wiki", () => _session.FollowLink("staff", "catalog", () => _session.ShowWikiPage("person:" + _selected), _selected));
        _actions = Ui.ActionsButton(position => OpenStaffMenu(_selected, position, useSelection: true));
        _skill = Ui.Label("", null, 16);
        _skillBar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(220, 10), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        _xpLabel = Ui.Text("", 370, UiTheme.Muted, 12);
        _subSkills = Ui.Text("", 370, null, 13);
        _specialty = Ui.Text("", 370, null, 14);
        _history = Ui.Text("", 370, null, 13);
        _traitBox = Ui.Column(4);
        _workRecord = Ui.Text("", 370, null, 13);
        var needsGrid = new GridContainer { Columns = 3 };
        needsGrid.AddThemeConstantOverride("h_separation", 8);
        needsGrid.AddThemeConstantOverride("v_separation", 4);
        (ProgressBar Bar, Label Pct) NeedRow(string caption)
        {
            var cap = Ui.Label(caption, UiTheme.Muted, 13);
            cap.CustomMinimumSize = new Vector2(78, 0);
            var bar = new ProgressBar { MinValue = 0, MaxValue = 100, ShowPercentage = false, CustomMinimumSize = new Vector2(90, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var pct = Ui.Label("100%", UiTheme.Muted, 13);
            pct.CustomMinimumSize = new Vector2(44, 0);
            pct.HorizontalAlignment = HorizontalAlignment.Right;
            needsGrid.AddChild(cap);
            needsGrid.AddChild(bar);
            needsGrid.AddChild(pct);
            return (bar, pct);
        }
        (_energyBar, _energyPct) = NeedRow("Energy");
        (_hungerBar, _hungerPct) = NeedRow("Food");
        (_bladderBar, _bladderPct) = NeedRow("Restroom");
        _needsBox = needsGrid;
        // Skill, traits and history are always on show: a hiring choice is made from them.
        var details = Ui.Column(8, Ui.Row(8, _name, _actions), _role, _skill, _skillBar, _xpLabel, _subSkills, _specialty, UiTheme.Caption("Personality"), _traitBox,
            Ui.Callout(_advice, UiTheme.Accent), Ui.WrappingRow(8, _interview, _hire, _wiki), UiTheme.Caption("Experience"), _history, _needsBox, _workRecord);
        Body.AddChild(Ui.ListAndDetails(_list, details, 405, 470));
        Body.AddChild(Ui.Text("New people apply on auction days; a bigger lot and more cars sold bring more of them. Employees need a restroom and a break room to stay productive and grow more skilled as they work.", 940, UiTheme.Muted, 13));
    }

    private void SwitchView(bool candidates)
    {
        _candidates = candidates;
        SyncTabs();
        _selected = 0;
        _roster = "";
        Refresh();
    }

    private void SyncTabs()
    {
        _employeesTab.SetPressedNoSignal(!_candidates);
        _candidatesTab.SetPressedNoSignal(_candidates);
    }

    private void ShowPerson(int id)
    {
        var sim = _session.Sim;
        bool candidate = sim.State.Candidates.Any(c => c.Id == id);
        if (!candidate && sim.FindStaff(id) is null) return;

        _candidates = candidate;
        SyncTabs();
        _selected = id;
        Ui.TableSelection(_list).Set([id.ToString()]);
        if (_items.TryGetValue(id, out var row)) row.Select(0);
        Refresh();
    }

    public void ShowCandidates()
    {
        _candidates = true;
        SyncTabs();
        _selected = 0;
        _roster = "";
        Refresh();
    }

    public override Action CaptureReturn(int? sourceRow)
    {
        bool candidates = _candidates;
        int selected = _selected;
        var restoreList = Ui.CaptureTableReturn(_list);
        return () =>
        {
            _candidates = candidates;
            SyncTabs();
            _selected = selected;
            _roster = "";
            Refresh();
            restoreList();
        };
    }

    private StaffMember[] CandidateTargets()
    {
        var picks = Ui.TableSelection(_list).Picked;
        return _session.Sim.State.Candidates
            .Where(c => picks.Count == 0 ? c.Id == _selected : picks.Contains(c.Id.ToString()))
            .ToArray();
    }

    private void RefreshCandidateActions()
    {
        StaffMember[] targets = _candidates ? CandidateTargets() : [];
        int pending = targets.Count(c => !c.Interviewed);
        bool group = targets.Length > 1;
        bool other = targets.Length == 1 && targets[0].Id != _selected;
        _interview.Visible = pending > 0;
        _interview.Text = group ? $"Interview selected ({pending})" : other ? $"Interview {targets[0].Name}" : "Interview candidate";
        _hire.Visible = targets.Length > 0;
        _hire.Text = group ? $"Hire selected ({targets.Length})…" : other ? $"Hire {targets[0].Name}" : "Hire this person";
        _interview.TooltipText = group
            ? "Reveal exact skills and hidden traits for selected applicants who still need interviews."
            : "Meet this applicant to uncover their exact 0–100 skills and any hidden trait";
    }

    private void Interview(StaffMember[] targets)
    {
        foreach (var candidate in targets.Where(c => !c.Interviewed))
            _session.Issue(new InterviewCandidateCommand(candidate.Id));
    }

    private void Hire(StaffMember[] targets)
    {
        void Submit()
        {
            foreach (var candidate in targets)
                _session.Issue(new HireCommand(candidate.Id));
        }

        if (targets.Length <= 1) { Submit(); return; }
        long pay = targets.Sum(c => c.DailyWage);
        long total = _session.Sim.Staff.Sum(s => s.DailyWage) + pay;
        _session.RequestConfirm($"Hire {targets.Length} selected applicants?\nPayroll increases by {Ui.Money(pay)} to {Ui.Money(total)} per open day.", Submit);
    }

    private void OpenStaffMenu(int id, Vector2 position, bool useSelection)
    {
        var sim = _session.Sim;
        var person = sim.FindStaff(id) ?? sim.State.Candidates.FirstOrDefault(c => c.Id == id);
        if (person is null) return;

        var options = new List<ContextOption>
        {
            new("View staff details", () => ShowPerson(id)),
            new("Open staff profile in Wiki", () => _session.FollowLink("staff", "catalog", () => _session.ShowWikiPage("staff:" + id))),
        };
        if (sim.FindStaff(id) is null)
        {
            StaffMember[] targets = useSelection ? CandidateTargets() : [person];
            if (targets.Length == 0) return;
            bool other = targets.Length == 1 && targets[0].Id != id;
            int pending = targets.Count(c => !c.Interviewed);
            if (pending > 0)
                options.Add(new(targets.Length > 1 ? $"Interview selected ({pending})" : other ? $"Interview {targets[0].Name}" : "Interview candidate", () => Interview(targets)));
            options.Add(new(targets.Length > 1 ? $"Hire selected ({targets.Length})…" : other ? $"Hire {targets[0].Name}" : $"Hire · {Ui.Money(targets[0].DailyWage)}/day",
                () => Hire(targets)));
        }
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

    private void RefreshPayroll()
    {
        var sim = _session.Sim;
        long payroll = sim.Staff.Sum(s => s.DailyWage);
        var picks = Ui.TableSelection(_list).Picked;
        string text = $"{sim.Staff.Count} employees · {Ui.Money(payroll)} per open day · {sim.State.Candidates.Count} available to hire";
        if (picks.Count > 0)
        {
            var people = _candidates ? sim.State.Candidates : sim.Staff;
            long pay = people.Where(s => picks.Contains(s.Id.ToString())).Sum(s => s.DailyWage);
            text += _candidates
                ? $"\n{picks.Count} selected · {Ui.Money(pay)} extra per open day · {Ui.Money(payroll + pay)} total if hired"
                : $"\n{picks.Count} selected · {Ui.Money(pay)} per open day";
        }
        else if (_candidates) text += "\nCtrl-click or Shift-click to interview or hire several applicants. Ctrl+A selects everyone.";
        else text += "\nCtrl-click or Shift-click to compare daily pay. Ctrl+A selects the whole list.";
        _summary.Text = text;
    }

    protected override void Refresh()
    {
        SyncTabs();
        var sim = _session.Sim;
        var people = (_candidates ? sim.State.Candidates : sim.Staff).ToList();
        string key = $"{_candidates}|" + string.Join(',', people.Select(s => $"{s.Id}:{(s.Interviewed ? 1 : 0)}:{s.SkillScore}"));
        if (key != _roster)
        {
            _roster = key; _list.Clear(); _items.Clear(); var root = _list.CreateItem();
            if (people.All(s => s.Id != _selected)) _selected = people.FirstOrDefault()?.Id ?? 0;
            foreach (var person in people)
            {
                var item = _list.CreateItem(root); item.SetMetadata(0, person.Id); _items[person.Id] = item;
                if (person.Id == _selected) item.Select(0);
            }
            Ui.RestoreTableSelection(_list);
        }
        RefreshPayroll();
        foreach (var person in people)
        {
            var item = _items[person.Id];
            bool exact = !_candidates || person.Interviewed;
            _columns.Set(item, 0, person.Name, tip: person.Name);
            _columns.Set(item, 1, RoleName(person.Role));
            double sortSkill = exact ? person.SkillScore : (person.ResumeEstimateLow + person.ResumeEstimateHigh) / 2.0;
            _columns.Set(item, 2, exact ? $"{person.SkillScore} / 100" : $"~{person.ResumeEstimateLow}–{person.ResumeEstimateHigh}",
                exact ? UiTheme.Rate(person.Skill) : UiTheme.Muted, exact
                ? "Overall skill from 1 to 100. Staff gain skill by completing work."
                : "Estimated skill range from their resume. Interview to uncover exact 0–100 skills.", sortSkill);
            _columns.Set(item, 3, Ui.Money(person.DailyWage), sortValue: person.DailyWage);
            string candNote = person.Role == "recon_tech" ? SpecialtyName(person) : TraitSummary(person, exact);
            _columns.Set(item, 4, _candidates ? candNote : Doing(person), _candidates ? TraitTone(person, exact) : UiTheme.TextPrimary,
                _candidates ? TraitSummary(person, exact) : Doing(person));
        }
        RefreshDetails();
    }

    private void RefreshDetails()
    {
        var sim = _session.Sim;
        var person = (_candidates ? sim.State.Candidates : sim.Staff).FirstOrDefault(s => s.Id == _selected);
        RefreshCandidateActions();
        _wiki.Visible = person is not null && sim.State.PeopleRegistry.ContainsKey(person.Id);
        _actions.Visible = person is not null;
        _needsBox.Visible = person is not null && !_candidates;
        _workRecord.Visible = person is not null && !_candidates;
        if (person is null)
        {
            _name.Text = _candidates ? "No candidates available" : "No employees yet";
            _role.Text = ""; _advice.Text = "Choose People you can hire to find help for your dealership.";
            _skill.Text = ""; _skillBar.Visible = false; _xpLabel.Visible = false;
            _subSkills.Text = ""; _specialty.Text = ""; _history.Text = "";
            FillTraits(null, showAll: true);
            return;
        }

        bool exact = !_candidates || person.Interviewed;
        _name.Text = person.Name;
        _role.Text = $"{RoleName(person.Role)}. Pay: {Ui.Money(person.DailyWage)} per open day.";

        if (exact)
        {
            _skill.Text = $"Skill  {person.SkillScore} / 100 · {SkillWord(person.SkillScore)}";
            _skill.AddThemeColorOverride("font_color", UiTheme.Rate(person.Skill));
            _skillBar.Visible = true;
            _skillBar.Value = person.SkillScore;
            _skillBar.Modulate = UiTheme.Rate(person.Skill);
            _xpLabel.Visible = !_candidates;
            if (!_candidates)
            {
                int pct = Math.Clamp((int)Math.Round(person.SkillProgress * 100), 0, 99);
                _xpLabel.Text = person.SkillScore >= 100 ? "Mastered (100/100)" : $"Progress to next skill point: {pct}%";
            }
            _subSkills.Text = SubSkillText(person);
            _subSkills.Modulate = UiTheme.TextPrimary;
        }
        else
        {
            _skill.Text = $"Estimated skill: {person.ResumeEstimateLow}–{person.ResumeEstimateHigh} / 100";
            _skill.AddThemeColorOverride("font_color", UiTheme.Muted);
            _skillBar.Visible = false;
            _xpLabel.Visible = false;
            _subSkills.Text = "Exact skills hidden until interviewed.";
            _subSkills.Modulate = UiTheme.Muted;
        }

        string job = person.Role switch
        {
            "salesperson" => "Helps customers, takes test drives and negotiates sales.",
            "porter" => "Moves cars around the lot, refills open For sale spaces, and keeps batteries charged.",
            _ => "Inspects, repairs and cleans cars in your repair shop.",
        };
        bool needsHelp = Math.Min(person.Energy, Math.Min(person.Hunger, person.Bladder)) < 25;
        _advice.Text = _candidates
            ? (person.Interviewed ? $"{job} Interview complete. Hiring adds {Ui.Money(person.DailyWage)} to daily pay."
                : $"Interview {person.Name.Split(' ')[0]} to check exact skills and hidden traits before hiring.") + HiringWarning(person)
            : needsHelp ? "Needs a break. Check that a restroom and a break room are built and reachable." : $"{Doing(person)}. {job}";

        static void UpdateNeed(ProgressBar bar, Label pct, double val)
        {
            double clamped = Math.Clamp(val, 0, 100);
            bar.Value = clamped;
            var color = UiTheme.Rate(clamped / 100.0);
            bar.Modulate = color;
            pct.Text = $"{clamped:0}%";
            pct.Modulate = color;
        }
        UpdateNeed(_energyBar, _energyPct, person.Energy);
        UpdateNeed(_hungerBar, _hungerPct, person.Hunger);
        UpdateNeed(_bladderBar, _bladderPct, person.Bladder);

        _workRecord.Text = person.Role switch
        {
            "salesperson" => $"Cars sold: {person.CarsSold}. Sales profit: {Ui.Money(person.GrossProfit)}.",
            "recon_tech" => $"Cars repaired: {person.CarsRepaired}.",
            _ => $"Cars moved: {person.CarsMoved}.",
        };

        _specialty.Visible = person.Role == "recon_tech" || person.Specialty != StaffSpecialty.None;
        _specialty.Text = $"Specialty: {SpecialtyName(person)}";
        _specialty.AddThemeColorOverride("font_color", person.Specialty == StaffSpecialty.None ? UiTheme.Muted : UiTheme.Positive);

        string years = person.ExperienceYears == 1 ? "1 year in the trade" : $"{person.ExperienceYears} years in the trade";
        _history.Text = _candidates ? years : $"{years} · Hired on day {person.HiredDay} ({Math.Max(0, sim.Today - person.HiredDay)} days with you).";
        FillTraits(person, exact);
    }

    private static string SubSkillText(StaffMember person) => person.Role switch
    {
        "salesperson" => $"Selling {person.SellingSkill}/100  ·  Negotiation {person.NegotiationSkill}/100",
        "recon_tech" => $"Diagnostics {person.DiagnosticsSkill}/100  ·  Repairs {person.RepairSkill}/100",
        _ => $"Driving & lot care {person.DrivingSkill}/100",
    };

    /// <summary>One line per trait, tinted by what it does: green helps, red hurts, yellow does both.</summary>
    private void FillTraits(StaffMember? person, bool showAll)
    {
        foreach (var child in _traitBox.GetChildren()) { _traitBox.RemoveChild(child); child.QueueFree(); }
        if (person is null) return;
        if (person.Traits.Count == 0) { _traitBox.AddChild(Ui.Text("Nothing stands out about them.", 140, UiTheme.Muted, 13)); return; }

        int visibleCount = showAll ? person.Traits.Count : 1;
        for (int i = 0; i < visibleCount; i++)
        {
            string id = person.Traits[i];
            bool known = _session.Content.Traits.TryGet(id, out var def);
            _traitBox.AddChild(Ui.Text(known ? $"{def!.Name}: {def.Description}" : id, 140, known ? ToneOf(def!) : UiTheme.Muted, 14));
        }

        if (!showAll && person.Traits.Count > visibleCount)
        {
            int hidden = person.Traits.Count - visibleCount;
            _traitBox.AddChild(Ui.Text($"+ {hidden} hidden trait{(hidden == 1 ? "" : "s")} (interview to uncover)", 140, UiTheme.Muted, 13));
        }
    }

    private static bool IsHelpfulModifier(string key, double value) =>
        key is TraitModifiers.NeedDrain or TraitModifiers.WageDemand ? value < 0 : value > 0;

    private static Color ToneOf(TraitDef trait)
    {
        bool up = trait.Modifiers.Any(kv => kv.Value != 0 && IsHelpfulModifier(kv.Key, kv.Value));
        bool down = trait.Modifiers.Any(kv => kv.Value != 0 && !IsHelpfulModifier(kv.Key, kv.Value));
        return up && down ? UiTheme.Mixed : down ? UiTheme.Negative : up ? UiTheme.Positive : UiTheme.Muted;
    }

    /// <summary>The overall tone of a person's visible traits, for a list cell.</summary>
    private Color TraitTone(StaffMember person, bool showAll)
    {
        var visible = showAll ? person.Traits : person.Traits.Take(1);
        var tones = visible.Where(t => _session.Content.Traits.TryGet(t, out _)).Select(t => { _session.Content.Traits.TryGet(t, out var d); return ToneOf(d!); }).ToList();
        if (tones.Count == 0) return UiTheme.TextPrimary;
        bool good = tones.Contains(UiTheme.Positive), bad = tones.Contains(UiTheme.Negative);
        return good && bad || tones.Contains(UiTheme.Mixed) ? UiTheme.Mixed : bad ? UiTheme.Negative : good ? UiTheme.Positive : UiTheme.TextPrimary;
    }

    private string TraitSummary(StaffMember person, bool showAll)
    {
        var visible = (showAll ? person.Traits : person.Traits.Take(1))
            .Select(t => _session.Content.Traits.TryGet(t, out var d) ? d.Name : t);
        string text = string.Join(", ", visible);
        if (!showAll && person.Traits.Count > 1) text += $" (+{person.Traits.Count - 1} hidden)";
        return text;
    }

    internal static string SpecialtyName(StaffMember person) => person.Specialty switch
    {
        StaffSpecialty.None => "None",
        StaffSpecialty.BodyPaint => "Body and paint",
        var other => other.ToString(),
    };

    private static string SkillWord(int score) => score switch { >= 85 => "excellent", >= 65 => "good", >= 45 => "average", >= 25 => "weak", _ => "poor" };

    /// <summary>
    /// A new owner can pay a mechanic to wait for a repair bay that doesn't exist, or a porter to move cars on a lot of
    /// three spaces (measured: on the starter lot a mechanic with no bay turns +$3,700 into -$2,400 over six months).
    /// </summary>
    private string HiringWarning(StaffMember person)
    {
        var sim = _session.Sim;
        var warnings = new List<string>();
        if (person.Role == "recon_tech" && sim.ReconLiftCount == 0)
            warnings.Add("you have no repair bay yet, so a mechanic would be paid to wait — build a bay first");
        if (person.Role == "porter" && sim.ReconLiftCount == 0 && sim.SaleSpaces < 6)
            warnings.Add("on a lot this small there is little to move, so a porter mostly waits on pay");

        var rooms = sim.RoomsOn(0);
        bool HasFacility(string tag, string roomType) => sim.World.Ground.Objects.Any(o =>
            _session.Content.Objects.TryGet(o.DefId, out var def) && def.Tags.Contains(tag)
            && rooms.RoomAt(new DealershipTycoon.Sim.Grid.TileCoord(o.Footprint.X, o.Footprint.Y))?.TypeId == roomType);
        bool hasRestroom = HasFacility("toilet", "restroom");
        bool hasBreakRoom = HasFacility("table", "break_room") && HasFacility("coffee_machine", "break_room");
        if (!hasRestroom && !hasBreakRoom)
            warnings.Add("you have no restroom or break room yet, so staff will burn out and quit");
        else if (!hasRestroom)
            warnings.Add("you have no restroom yet, so staff needs will drop and they may quit");
        else if (!hasBreakRoom)
            warnings.Add("you have no break room with a table and coffee machine yet, so staff will tire out and may quit");

        return warnings.Count == 0 ? string.Empty : " Warning: " + string.Join("; ", warnings) + ".";
    }

    private string RoleName(string role) => _session.Content.Roles.TryGet(role, out var def) ? def.Name : role;

    private string Doing(StaffMember staff) => Activity(_session.Sim, staff);

    internal static string Activity(DealershipTycoon.Sim.Simulation sim, StaffMember staff)
    {
        if (sim.FindPerson(staff.PersonId)?.Staff is not { } mind)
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
            StaffTask.MeetingSeller => "Meeting a walk-in seller",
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
