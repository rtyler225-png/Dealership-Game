using DealershipTycoon.Sim;
using DealershipTycoon.Sim.People;
using Godot;

namespace DealershipTycoon.Game.UI;

public sealed partial class DeskWindow
{
    private sealed record Visitor(int Id, string LookingFor, string Stage, string Salesperson, int StaffId, int CarId, int DealId);

    private Tree _visitors = null!;
    private Label _visitorSubject = null!, _visitorDetail = null!, _salesEmpty = null!, _departures = null!;
    private readonly Dictionary<string, int> _leftToday = [];
    private long _leftDay = -1;
    private Control _visitorCard = null!;
    private Button _findSalesperson = null!, _openVisitorDeal = null!;
    private Visitor[] _shownVisitors = [];
    private int _visitorId;
    private HBoxContainer _finds = null!;
    private string _findsShown = string.Empty;

    private void BuildSalesPage()
    {
        _visitors = Ui.List(["Shopping for", "Progress", "Salesperson"], [145, 145, 163], new Vector2(490, 300));
        _visitors.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _visitors.ItemSelected += () =>
        {
            if (_rebuilding || _visitors.GetSelected() is not { } item) return;
            _visitorId = item.GetMetadata(0).AsInt32();
            RefreshVisitorDetail();
        };
        Ui.OnRowDoubleClick(_visitors, id => _session.LocatePerson(id.AsInt32()));
        Ui.OnRowContextClick(_visitors, (id, at) =>
        {
            if (_shownVisitors.FirstOrDefault(row => row.Id == id) is not { } visitor) return;
            var options = new List<Core.ContextOption> { new("Find customer", () => _session.LocatePerson(id)) };
            if (visitor.StaffId != 0) options.Add(new("Find salesperson", () => _session.LocateStaff(visitor.StaffId)));
            if (visitor.DealId != 0) options.Add(new("Open deal", () => OpenVisitorDeal(visitor.DealId)));
            _session.ShowContextMenu(at, options);
        });

        _visitorSubject = Ui.Text(string.Empty, 235, UiTheme.TextPrimary, 20);
        _visitorDetail = Ui.Text(string.Empty, 235, UiTheme.Muted, 15);
        _findSalesperson = Ui.Button("Find salesperson", () =>
        {
            if (SelectedVisitor() is { StaffId: not 0 } visitor) _session.LocateStaff(visitor.StaffId);
        });
        _openVisitorDeal = UiTheme.Primary(Ui.Button("Open deal", () =>
        {
            if (SelectedVisitor() is { DealId: not 0 } visitor) OpenVisitorDeal(visitor.DealId);
        }));
        _visitorCard = Ui.Callout(Ui.Column(8, _visitorSubject, _visitorDetail, _openVisitorDeal,
            Ui.Button("Find customer", () => _session.LocatePerson(_visitorId)), _findSalesperson), UiTheme.Accent);
        _visitorCard.SizeFlagsVertical = SizeFlags.ShrinkBegin;

        _salesEmpty = Ui.Text("No active shoppers on the lot.", 450, UiTheme.Muted, 15);
        _salesEmpty.CustomMinimumSize = new Vector2(450, 200);
        var row = Ui.Row(12, _visitors, _visitorCard);
        row.SizeFlagsVertical = SizeFlags.ExpandFill;
        _departures = Ui.Text(string.Empty, 740, UiTheme.Muted, 15);
        _finds = Ui.Row(8);
        var page = Ui.Column(8, _departures, _finds, _salesEmpty, row);
        page.Name = "Sales floor";
        _pages.AddChild(page);
    }

    /// <summary>Counts why shoppers went home empty-handed. Kept for the day, and not saved.</summary>
    private void CountDeparture(DealershipTycoon.Sim.Events.SimEvent simEvent)
    {
        if (simEvent is not DealershipTycoon.Sim.Events.CustomerLeft { Bought: false } left) return;
        long day = left.Tick / DealershipTycoon.Sim.Core.SimTime.TicksPerDay;
        if (day != _leftDay) _leftToday.Clear();
        _leftDay = day;
        _leftToday[left.Reason] = _leftToday.GetValueOrDefault(left.Reason) + 1;
    }

    private void RefreshDepartures()
    {
        _departures.Visible = _leftDay == _session.Sim.Today && _leftToday.Count > 0;
        RefreshFinds();
        if (!_departures.Visible) return;
        _departures.Text = $"Left without buying today: {_leftToday.Values.Sum()}\n" + string.Join(",  ",
            _leftToday.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key)
                .Select(entry => $"{entry.Key.ToLowerInvariant()} ({entry.Value})"));
    }

    /// <summary>A shortcut to the auction for each kind of car shoppers came for today and didn't find.</summary>
    private void RefreshFinds()
    {
        // The reason is the sim's "No family car for sale"; match it against the demographics rather than pick it apart.
        var missing = !_departures.Visible ? [] : _session.Content.Segments
            .Select(demographic => (demographic.Car, Count: _leftToday.GetValueOrDefault($"No {demographic.Car} for sale")))
            .Where(demographic => demographic.Count > 0)
            .OrderByDescending(demographic => demographic.Count).Take(3).Select(demographic => demographic.Car).ToList();
        _finds.Visible = missing.Count > 0;

        // Rebuild only when the list changes, so a button can't vanish from under the mouse.
        string shown = string.Join('|', missing);
        if (shown == _findsShown) return;
        _findsShown = shown;
        foreach (var child in _finds.GetChildren())
        {
            _finds.RemoveChild(child);
            child.QueueFree();
        }

        foreach (string car in missing)
        {
            _finds.AddChild(Ui.Button($"Find a {car} at auction", () => Follow("auction", () =>
            {
                _session.SearchAuction(car);
                _session.ShowWindow("auction");
            }), "Open the auction showing only cars these buyers want"));
        }
    }

    private void ResetSalesPage()
    {
        _visitorId = 0;
        _shownVisitors = [];
        _visitors.Clear();
    }

    private void RefreshSales()
    {
        var sim = _session.Sim;
        RefreshDepartures();
        var visitors = sim.People.Values.Where(p => p.Customer is { State: not CustomerState.Leaving })
            .Select(p => ReadVisitor(sim, p, p.Customer!)).OrderBy(p => p.Id).ToArray();
        if (_shownVisitors.SequenceEqual(visitors) && _visitors.GetRoot() is not null) return;
        _shownVisitors = visitors;
        var anchor = Ui.CaptureListPosition(_visitors);
        _rebuilding = true;
        _visitors.Clear();
        var root = _visitors.CreateItem();
        TreeItem? selected = null;
        foreach (var visitor in visitors)
        {
            var item = AddRow(_visitors, root, visitor.LookingFor, visitor.Stage, visitor.Salesperson);
            item.SetMetadata(0, visitor.Id);
            if (visitor.Id == _visitorId) selected = item;
        }
        selected ??= root.GetFirstChild();
        selected?.Select(0);
        _visitorId = selected?.GetMetadata(0).AsInt32() ?? 0;
        _rebuilding = false;
        _visitors.Visible = visitors.Length > 0;
        _salesEmpty.Visible = visitors.Length == 0;
        Ui.RestoreListPosition(_visitors, anchor);
        RefreshVisitorDetail();
    }

    private static Visitor ReadVisitor(Simulation sim, Person person, CustomerMind customer)
    {
        var seller = sim.FindPerson(customer.SalespersonId)?.Staff;
        string sought = customer.WantedDemographic is { } wanted && sim.Content.Segments.TryGet(wanted, out var demographic)
            ? char.ToUpperInvariant(demographic.Car[0]) + demographic.Car[1..] : "Anything";
        if (customer.Credit is not null) sought += " (loan)";
        string stage = seller?.Task switch
        {
            StaffTask.GoingToCustomer => "Approaching",
            StaffTask.Talking => "Talking",
            StaffTask.ShowingCar => "Being shown a car",
            StaffTask.TestDrive => "On a test drive",
            StaffTask.Negotiating => "Negotiating",
            StaffTask.GoingToOffice or StaffTask.Signing => "Signing paperwork",
            _ => customer.State switch
            {
                CustomerState.Arriving => "Arriving",
                CustomerState.GoingToWait or CustomerState.WaitingForHelp => "Waiting for help",
                CustomerState.Signing => "Signing paperwork",
                _ => "Browsing",
            },
        };
        int deal = seller is not null && sim.FindDeal(seller.DealId) is { Status: DealershipTycoon.Sim.Deals.DealStatus.Open } ? seller.DealId : 0;
        return new(person.Id, sought, stage, seller is null ? "—" : sim.FindStaff(seller.StaffId)?.Name ?? "—",
            seller?.StaffId ?? 0, customer.TargetCarId, deal);
    }

    private Visitor? SelectedVisitor() => _shownVisitors.FirstOrDefault(visitor => visitor.Id == _visitorId);

    private void RefreshVisitorDetail()
    {
        var visitor = SelectedVisitor();
        _visitorCard.Visible = visitor is not null;
        if (visitor is null) return;
        var sim = _session.Sim;
        _visitorSubject.Text = visitor.LookingFor;
        _visitorDetail.Text = visitor.Stage + (sim.FindCar(visitor.CarId) is { } car ? $"\n{sim.Describe(car)}" : string.Empty)
            + (sim.FindPerson(visitor.Id)?.Customer?.Credit is { } credit ? $"\nNeeds a store loan · {credit} credit" : string.Empty);
        _findSalesperson.Visible = visitor.StaffId != 0;
        _openVisitorDeal.Visible = visitor.DealId != 0;
    }

    private void OpenVisitorDeal(int id)
    {
        if (_session.Sim.FindDeal(id) is { Status: DealershipTycoon.Sim.Deals.DealStatus.Open }) Follow("deal", () => _session.RequestDeal(id));
        else _session.Notify("That deal has finished.");
    }
}
