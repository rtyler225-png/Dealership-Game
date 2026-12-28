using DealershipTycoon.Sim;
using DealershipTycoon.Sim.People;
using Godot;

namespace DealershipTycoon.Game.UI;

public sealed partial class DeskWindow
{
    private sealed record Visitor(int Id, string LookingFor, string District, string Stage, string Mood, string Salesperson, int StaffId, int CarId, int DealId, int PrivateOfferId = 0);

    private Tree _visitors = null!;
    private ColumnChooser _visitorColumns = null!;
    private Label _visitorSubject = null!, _visitorDetail = null!, _salesEmpty = null!, _departures = null!;
    private OptionButton _departurePeriod = null!;
    private ScrollContainer _visitorCard = null!;
    private Button _findSalesperson = null!, _openVisitorDeal = null!, _openVisitorWiki = null!;
    private Visitor[] _shownVisitors = [];
    private int _visitorId;
    private HBoxContainer _finds = null!;
    private string _findsShown = string.Empty;

    private void BuildSalesPage()
    {
        _visitors = Ui.DataList("desk-sales", ["Shopping for", "District", "Progress", "Mood", "Salesperson"], [120, 88, 125, 74, 118],
            new Vector2(540, 300), RefreshSales, out _visitorColumns);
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
            if (_session.Sim.FindPerson(id)?.Customer is { } customer
                && _session.Sim.State.PeopleRegistry.ContainsKey(customer.PersonProfileId))
                options.Add(new("View buyer in Wiki", () => _session.FollowLink("desk", "catalog",
                    () => _session.ShowWikiPage("person:" + customer.PersonProfileId))));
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
            if (SelectedVisitor() is { } visitor && (visitor.DealId != 0 || visitor.PrivateOfferId != 0))
                OpenVisitorDeal(visitor.DealId);
        }));
        _openVisitorWiki = Ui.Button("View buyer in Wiki", () =>
        {
            if (_session.Sim.FindPerson(_visitorId)?.Customer is { } cm
                && _session.Sim.State.PeopleRegistry.ContainsKey(cm.PersonProfileId))
                _session.FollowLink("desk", "catalog", () => _session.ShowWikiPage("person:" + cm.PersonProfileId));
        });
        var card = Ui.Callout(Ui.Column(8, _visitorSubject, _visitorDetail, _openVisitorDeal,
            Ui.Button("Find customer", () => _session.LocatePerson(_visitorId)), _findSalesperson, _openVisitorWiki), UiTheme.Accent);

        _salesEmpty = Ui.Text("No active shoppers on the lot.", 450, UiTheme.Muted, 15);
        _salesEmpty.CustomMinimumSize = new Vector2(450, 200);
        var row = Ui.ListAndDetails(_visitors, card, 265, 0, out _visitorCard);
        _departurePeriod = new OptionButton { FocusMode = FocusModeEnum.None };
        _departurePeriod.AddItem("Today");
        _departurePeriod.AddItem($"Last {Simulation.ShopperHistoryDays} days");
        _departurePeriod.ItemSelected += _ => RefreshDepartures();
        _departures = Ui.Text(string.Empty, 740, UiTheme.Muted, 15);
        _finds = Ui.Row(8);
        var page = Ui.Column(8, Ui.Row(8, Ui.Label("Left without buying"), _departurePeriod), _departures, _finds, _salesEmpty, row);
        page.Name = "Sales floor";
        _pages.AddChild(page);
    }

    private void RefreshDepartures()
    {
        var reasons = _session.Sim.ShopperDepartureReasons(includePreviousDays: _departurePeriod.Selected == 1);
        RefreshFinds(reasons);
        _departures.Text = reasons.Count == 0 ? "No departures recorded for this period."
            : $"{reasons.Values.Sum()} shoppers · " + string.Join(",  ",
            reasons.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key)
                .Select(entry => $"{entry.Key.ToLowerInvariant()} ({entry.Value})"));
    }

    /// <summary>A shortcut to the auction for each kind of car recent shoppers came for and didn't find.</summary>
    private void RefreshFinds(IReadOnlyDictionary<string, int> reasons)
    {
        // The reason is the sim's "No family car for sale"; match it against the demographics rather than pick it apart.
        var missing = _session.Content.Segments
            .Select(demographic => (demographic.Car, Count: reasons.GetValueOrDefault($"No {demographic.Car} for sale")))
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

    private void ShowSalesFloor(int personId)
    {
        _shownVisitors = [];
        if (personId != 0) _visitorId = personId;
        _pages.CurrentTab = 2;
        Refresh();
        if (personId != 0) Ui.RevealListRow(_visitors, personId);
    }

    private void ResetSalesPage()
    {
        _departurePeriod.Select(0);
        _visitorId = 0;
        _shownVisitors = [];
        _visitors.Clear();
    }

    private void RefreshSales()
    {
        var sim = _session.Sim;
        RefreshDepartures();
        var visitors = sim.People.Values.Where(p => p.Customer is { State: not CustomerState.Leaving })
            .Select(p => ReadVisitor(sim, p, p.Customer!))
            .Concat(sim.People.Values.Where(p => p.PrivateSeller is { State: not PrivateSellerState.Leaving })
                .Select(p => ReadSellerVisitor(sim, p, p.PrivateSeller!)))
            .OrderBy(p => p.Id).ToArray();
        if (_shownVisitors.SequenceEqual(visitors) && _visitors.GetRoot() is not null) return;
        _shownVisitors = visitors;
        var anchor = Ui.CaptureListPosition(_visitors);
        _rebuilding = true;
        _visitors.Clear();
        var root = _visitors.CreateItem();
        TreeItem? selected = null;
        foreach (var visitor in visitors)
        {
            var item = AddRow(_visitors, _visitorColumns, root, visitor.LookingFor, visitor.District, visitor.Stage, visitor.Mood, visitor.Salesperson);
            item.SetMetadata(0, visitor.Id);
            if (_visitorColumns.Slot("Progress") is int progressSlot and >= 0)
            {
                if (visitor.Stage is "Negotiating" or "Signing paperwork")
                    item.SetCustomColor(progressSlot, UiTheme.Accent);
                else if (visitor.Stage == "Waiting for help" && visitor.StaffId == 0)
                    item.SetCustomColor(progressSlot, UiTheme.Negative);
            }
            if (_visitorColumns.Slot("Mood") is int moodSlot and >= 0)
            {
                Color moodColor = visitor.Mood switch
                {
                    "Delighted" or "Pleased" => UiTheme.Positive,
                    "Cautious" => UiTheme.Mixed,
                    _ => UiTheme.Negative,
                };
                item.SetCustomColor(moodSlot, moodColor);
            }
            if (visitor.Id == _visitorId) selected = item;
        }
        selected ??= root.GetFirstChild();
        selected?.Select(0);
        _visitorId = selected?.GetMetadata(0).AsInt32() ?? 0;
        _rebuilding = false;
        _visitors.Visible = visitors.Length > 0;
        _salesEmpty.Visible = visitors.Length == 0;
        Ui.RestoreTableSelection(_visitors);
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
        string district = !string.IsNullOrEmpty(customer.Hometown) ? customer.Hometown : "Crossroads";
        string mood = customer.Mood >= 0.8 ? "Delighted" : customer.Mood >= 0.6 ? "Pleased" : customer.Mood >= 0.4 ? "Cautious" : "Impatient";
        int deal = seller is not null && sim.FindDeal(seller.DealId) is { Status: DealershipTycoon.Sim.Deals.DealStatus.Open } ? seller.DealId : 0;
        return new(person.Id, sought, district, stage, mood, seller is null ? "—" : sim.FindStaff(seller.StaffId)?.Name ?? "—",
            seller?.StaffId ?? 0, customer.TargetCarId, deal);
    }

    private static Visitor ReadSellerVisitor(Simulation sim, Person person, PrivateSellerMind seller)
    {
        var offer = sim.FindPrivateOffer(seller.OfferId);
        string carName = sim.FindAnyCar(seller.CarId) is { } car ? sim.Describe(car) : "Car";
        string district = string.IsNullOrEmpty(seller.Hometown) ? "Local" : seller.Hometown;
        double moodVal = offer?.Mood ?? 0.7;
        string mood = moodVal >= 0.8 ? "Delighted" : moodVal >= 0.6 ? "Pleased" : moodVal >= 0.4 ? "Cautious" : "Impatient";
        var staff = offer is null ? null : sim.FindStaff(offer.SalespersonId);
        bool automatic = sim.State.Rules.AutoBuyPrivateCars && sim.HasSalesStaffOnShift && offer?.PlayerControlled == false;
        return new(person.Id, $"Selling: {carName}", district, staff is null ? "Waiting to sell" : "Negotiating",
            mood, staff?.Name ?? (automatic ? "Waiting for staff" : "Owner"), staff?.Id ?? 0, seller.CarId, 0, seller.OfferId);
    }

    private Visitor? SelectedVisitor() => _shownVisitors.FirstOrDefault(visitor => visitor.Id == _visitorId);

    private void RefreshVisitorDetail()
    {
        var visitor = SelectedVisitor();
        _visitorCard.Visible = visitor is not null;
        if (visitor is null) return;
        var sim = _session.Sim;
        var cm = sim.FindPerson(visitor.Id)?.Customer;
        string bioLine = string.Empty;
        bool hasWiki = false;
        if (cm is not null)
        {
            int age = Math.Max(18, sim.Clock.CurrentDate.Year - cm.BirthYear);
            hasWiki = sim.State.PeopleRegistry.TryGetValue(cm.PersonProfileId, out var profile);
            string returning = profile is { OwnershipHistory.Count: > 0 } ? " · Returning buyer" : string.Empty;
            bioLine = $"\n{cm.Name}, age {age} · {cm.Occupation} ({cm.Hometown}) · {Ui.Money(cm.AnnualIncome)}/yr · Credit {cm.CreditScore}{returning}";
        }
        _visitorSubject.Text = visitor.LookingFor;
        _visitorDetail.Text = visitor.Stage
            + (sim.FindCar(visitor.CarId) is { } car ? $"\n{sim.Describe(car)}" : string.Empty)
            + (cm?.Credit is { } credit ? $"\nNeeds a store loan · {credit} credit" : string.Empty)
            + bioLine;
        _findSalesperson.Visible = visitor.StaffId != 0;
        _openVisitorDeal.Visible = visitor.DealId != 0 || visitor.PrivateOfferId != 0;
        _openVisitorDeal.Text = visitor.PrivateOfferId != 0 ? "Meet seller" : "Open deal";
        _openVisitorWiki.Visible = hasWiki || (sim.FindPerson(visitor.Id)?.PrivateSeller is { } seller && sim.State.PeopleRegistry.ContainsKey(seller.PersonProfileId));
    }

    private void OpenVisitorDeal(int id)
    {
        if (SelectedVisitor() is { PrivateOfferId: > 0 and var offerId })
        {
            if (_session.Sim.FindPrivateOffer(offerId) is { Status: DealershipTycoon.Sim.Deals.PrivateOfferStatus.Open })
                Follow("private_offer", () => _session.RequestPrivateOffer(offerId));
            else _session.Notify("That seller has left.");
            return;
        }
        if (_session.Sim.FindDeal(id) is { Status: DealershipTycoon.Sim.Deals.DealStatus.Open }) Follow("deal", () => _session.RequestDeal(id));
        else _session.Notify("That deal has finished.");
    }
}
