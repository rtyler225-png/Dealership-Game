using System.Globalization;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;

using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Game.UI;

public enum WikiCategory { Models, ModelYears, Makers, Engines, Transmissions, Chassis, Rivals, Vehicles, Staff, People, Parts, Markets, Notices, Findings, WorldLog }
public enum WikiProduction { All, Current, Historical }
public sealed record WikiQuery(WikiCategory Category, string Search = "", string MakerId = "", string Body = "",
    WikiProduction Production = WikiProduction.All, int FromYear = 0, int ToYear = 9999, int SortColumn = 0, bool Descending = false, string RoleFilter = "");
public sealed record WikiRow(string Address, IReadOnlyList<string> Cells, IReadOnlyList<double?> Numbers,
    string MakerId = "", string Body = "", int FirstYear = 0, int LastYear = 9999, bool Current = true, string SearchText = "");
public sealed record WikiLogItem(string Id, int Day, string Category, string Headline, string Detail,
    string ModelId = "", string MakerId = "", string RivalId = "", string RelatedAddress = "", bool YearOnly = false, long Tick = 0, long Sequence = 0);

/// <summary>Read-only, engine-independent queries. No catalog mutation, hidden fault state or random draws.</summary>
public sealed class WikiDatabase(Simulation sim)
{
    private WorldCatalog Catalog => sim.State.Catalog;
    private int Year => sim.Clock.CurrentDate.Year;
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");
    public static string Money(long value) => value.ToString("C0", Culture);
    public static string CategoryName(WikiCategory category) => category switch
    {
        WikiCategory.ModelYears => "Model years and trims", WikiCategory.Makers => "Car makers", WikiCategory.Rivals => "Rival dealers",
        WikiCategory.Vehicles => "Cars in your world", WikiCategory.People => "People directory", WikiCategory.Parts => "Parts and supply", WikiCategory.Markets => "Car markets",
        WikiCategory.Notices => "Recalls and bulletins", WikiCategory.Findings => "Shop findings", WikiCategory.WorldLog => "World log", _ => category.ToString(),
    };
    public static string[] Columns(WikiCategory c) => c switch
    {
        WikiCategory.Models => ["Model", "Maker", "First year", "HP", "MPG", "New price"],
        WikiCategory.ModelYears => ["Model / trim", "Maker", "Year", "HP", "MPG", "New price"],
        WikiCategory.Makers => ["Maker", "Region", "Founded", "Status", "Models", "Notices"],
        WikiCategory.Engines => ["Engine", "Maker", "Litres", "Layout", "HP", "First year"],
        WikiCategory.Transmissions => ["Transmission", "Maker", "Gears", "Type", "Models", "Since"],
        WikiCategory.Chassis => ["Platform", "Maker", "Body", "Drive", "Weight lb", "Since"],
        WikiCategory.Rivals => ["Dealer", "Town", "Since", "Bought", "Spent", "Beat you"],
        WikiCategory.Vehicles => ["Car", "Year", "Miles", "Where", "Guide", "Problems"],
        WikiCategory.Staff => ["Person", "Job", "Skill / 100", "Daily pay", "Specialty", "Status"],
        WikiCategory.People => ["Name", "Role", "Age", "Income", "Credit", "Cars"],
        WikiCategory.Parts => ["Part type", "Unit price", "Stock", "Order days", "Supply", "Price x"],
        WikiCategory.Markets => ["Buyers", "Looking for", "Dealers", "Guide", "Change", "Yours"],
        WikiCategory.Notices => ["Notice", "Maker", "Year", "Mo.", "Type", "Models"],
        WikiCategory.Findings => ["Problem", "Maker", "First seen", "Cases", "Severity", "Area"],
        _ => ["Date", "Event", "Category", "Model", "Maker", "Dealer"],
    };
    public static bool HasMaker(WikiCategory c) => c is WikiCategory.Models or WikiCategory.ModelYears or WikiCategory.Engines or WikiCategory.Transmissions or WikiCategory.Chassis or WikiCategory.Notices or WikiCategory.Findings or WikiCategory.WorldLog or WikiCategory.Vehicles;
    public static bool HasBody(WikiCategory c) => c is WikiCategory.Models or WikiCategory.ModelYears or WikiCategory.Chassis or WikiCategory.Vehicles;
    public static bool HasProduction(WikiCategory c) => c is WikiCategory.Models or WikiCategory.Makers or WikiCategory.Engines or WikiCategory.Transmissions or WikiCategory.Chassis;
    public static bool HasYears(WikiCategory c) => c is not (WikiCategory.Staff or WikiCategory.People or WikiCategory.Parts or WikiCategory.Markets);
    public static bool HasPeopleRole(WikiCategory c) => c == WikiCategory.People;

    public static string RowsToTsv(WikiCategory category, IEnumerable<WikiRow> rows, IReadOnlyList<int> columns)
    {
        var titles = Columns(category);
        string Line(IReadOnlyList<string> cells) => string.Join('\t', columns.Select(column =>
            cells[column].Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')));
        return string.Join('\n', rows.Select(row => Line(row.Cells)).Prepend(Line(titles)));
    }

    public bool IsCurrent(int lastYear, string makerId) => lastYear >= Year && !(Catalog.FindManufacturer(makerId)?.DefunctYear <= Year);
    private string Maker(string id) => Catalog.FindManufacturer(id)?.Name ?? "";
    private string ModelName(VehicleModel model) => Catalog.GenerationsOf(model).Count(m => m.FirstYear <= Year) > 1
        ? $"{model.Name} ({GenerationLabels.OrdinalNumber(model.Generation)} gen.)" : model.Name;
    private static string N(double value) => value.ToString("0.0", Culture);
    private WikiRow Row(string address, string[] cells, double?[] numbers, string maker = "", string body = "", int first = 0, int last = 9999, bool current = true, string terms = "") =>
        new(address, cells, numbers, maker, body, first, Math.Min(last, Year), current, terms);

    public IReadOnlyList<WikiRow> Query(WikiQuery query)
    {
        if (HasYears(query.Category) && query.FromYear > query.ToYear) return [];
        IEnumerable<WikiRow> rows = Rows(query.Category, Math.Min(Year, query.ToYear));
        if (HasMaker(query.Category) && query.MakerId.Length > 0) rows = rows.Where(r => r.MakerId == query.MakerId);
        if (HasBody(query.Category) && query.Body.Length > 0) rows = rows.Where(r => r.Body == query.Body);
        if (HasPeopleRole(query.Category) && query.RoleFilter.Length > 0) rows = rows.Where(r => r.Cells[1].Equals(query.RoleFilter, StringComparison.OrdinalIgnoreCase));
        if (HasProduction(query.Category) && query.Production != WikiProduction.All) rows = rows.Where(r => r.Current == (query.Production == WikiProduction.Current));
        if (HasYears(query.Category)) rows = rows.Where(r => r.FirstYear <= query.ToYear && r.LastYear >= query.FromYear);
        var words = query.Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        rows = rows.Where(r => words.All(w => (string.Join(" ", r.Cells) + " " + r.Body + " " + r.SearchText).Contains(w, StringComparison.OrdinalIgnoreCase)));
        int col = Math.Clamp(query.SortColumn, 0, Columns(query.Category).Length - 1);
        var matches = rows.ToList();
        bool numericColumn = matches.Any(row => row.Numbers[col].HasValue);
        bool Missing(WikiRow row) => numericColumn ? !row.Numbers[col].HasValue : string.IsNullOrWhiteSpace(row.Cells[col]);
        var comparer = Comparer<WikiRow>.Create((a, b) =>
        {
            bool missingA = Missing(a);
            bool missingB = Missing(b);
            if (missingA != missingB) return missingA ? 1 : -1;
            int result = a.Numbers[col] is double an && b.Numbers[col] is double bn ? an.CompareTo(bn)
                : StringComparer.OrdinalIgnoreCase.Compare(a.Cells[col], b.Cells[col]);
            if (query.Descending) result = -result;
            return result != 0 ? result : StringComparer.Ordinal.Compare(a.Address, b.Address);
        });
        matches.Sort(comparer);
        return matches;
    }

    private IEnumerable<WikiRow> Rows(WikiCategory category, int throughYear)
    {
        switch (category)
        {
            case WikiCategory.Models:
            case WikiCategory.ModelYears:
                foreach (var model in Catalog.Models.Where(m => m.FirstYear <= Year))
                {
                    var specs = Catalog.ModelYearSpecs.Where(s => s.ModelId == model.Id && s.Year <= (category == WikiCategory.Models ? throughYear : Year)).OrderByDescending(s => s.Year).ThenBy(s => s.TrimLevel);
                    foreach (var s in category == WikiCategory.Models ? specs.Take(1) : specs)
                        yield return Row(category == WikiCategory.Models ? "model:" + model.Id : "spec:" + s.Id,
                            [category == WikiCategory.Models ? ModelName(model) : ModelName(model) + " " + (s.TrimName.Length > 0 ? s.TrimName : "Base"), Maker(model.ManufacturerId), (category == WikiCategory.Models ? model.FirstYear : s.Year).ToString(), s.Horsepower.ToString(), N(s.CombinedMpg), Money(s.Msrp)],
                            [null, null, category == WikiCategory.Models ? model.FirstYear : s.Year, s.Horsepower, s.CombinedMpg, s.Msrp], model.ManufacturerId, model.BodyType,
                            category == WikiCategory.Models ? model.FirstYear : s.Year, category == WikiCategory.Models ? model.LastYear : s.Year, IsCurrent(model.LastYear, model.ManufacturerId),
                            $"{Catalog.FindEngine(s.EngineId)?.Name} {Catalog.FindTransmission(s.TransmissionId)?.Name} {Catalog.FindChassis(s.ChassisId)?.Drivetrain}");
                }
                break;
            case WikiCategory.Makers:
                foreach (var m in Catalog.Manufacturers.Where(m => m.FoundedYear <= Year))
                {
                    int models = Catalog.Models.Count(v => v.ManufacturerId == m.Id && v.FirstYear <= Year);
                    int notices = IndustryNotices.Generate(Catalog).Count(n => n.ManufacturerId == m.Id && n.IsPublished(sim.Clock.CurrentDate));
                    yield return Row("maker:" + m.Id, [m.Name, sim.Content.Nations.Get(m.NationId).Name, m.FoundedYear.ToString(), m.DefunctYear <= Year ? "Closed" : "In business", models.ToString(), notices.ToString()],
                        [null, null, m.FoundedYear, null, models, notices], first: m.FoundedYear, last: m.DefunctYear ?? Year, current: !(m.DefunctYear <= Year), terms: m.Origin);
                }
                break;
            case WikiCategory.Engines:
                foreach (var e in Catalog.Engines.Values.Where(e => e.FirstYear <= Year))
                    yield return Row("engine:" + e.Id, [e.Name, Maker(e.ManufacturerId), N(e.DisplacementL), e.Layout.ToString(), e.Horsepower.ToString(), e.FirstYear.ToString()],
                        [null, null, e.DisplacementL, null, e.Horsepower, e.FirstYear], e.ManufacturerId, first: e.FirstYear, last: e.LastYear, current: IsCurrent(e.LastYear, e.ManufacturerId), terms: $"{e.Aspiration} {e.FuelDelivery}");
                break;
            case WikiCategory.Transmissions:
                foreach (var t in Catalog.Transmissions.Values.Where(t => t.FirstYear <= Year))
                {
                    int models = Catalog.ModelYearSpecs.Where(s => s.Year <= Year && s.TransmissionId == t.Id).Select(s => s.ModelId).Distinct().Count();
                    int speeds = t.Name.IndexOf($" {t.Gears}-Speed", StringComparison.Ordinal);
                    string kind = t.Kind == TransmissionKind.OverdriveAuto ? "Overdrive auto" : TransmissionName(t.Kind);
                    yield return Row("trans:" + t.Id, [speeds > 0 ? t.Name[..speeds] : t.Name, Maker(t.ManufacturerId), t.Gears.ToString(), kind, models.ToString(), t.FirstYear.ToString()],
                        [null, null, t.Gears, null, models, t.FirstYear], t.ManufacturerId, first: t.FirstYear, last: t.LastYear, current: IsCurrent(t.LastYear, t.ManufacturerId),
                        terms: t.Name + " " + TransmissionName(t.Kind));
                }
                break;
            case WikiCategory.Chassis:
                foreach (var c in Catalog.Chassis.Values.Where(c => c.FirstYear <= Year))
                    yield return Row("chassis:" + c.Id, [c.Name, Maker(c.ManufacturerId), c.BodyType, DriveName(c.Drivetrain), c.BaseCurbWeightLbs.ToString("N0", Culture), c.FirstYear.ToString()],
                        [null, null, null, null, c.BaseCurbWeightLbs, c.FirstYear], c.ManufacturerId, c.BodyType, c.FirstYear, c.LastYear, IsCurrent(c.LastYear, c.ManufacturerId));
                break;
            case WikiCategory.Rivals:
                foreach (var d in sim.State.RivalDealers)
                {
                    var r = sim.State.RivalRecords[d.Id];
                    yield return Row("rival:" + d.Id, [d.Name, d.Town, d.FoundedYear.ToString(), r.CarsBought.ToString(), Money(r.TotalSpent), r.TimesBeatYou.ToString()],
                        [null, null, d.FoundedYear, r.CarsBought, r.TotalSpent, r.TimesBeatYou], first: d.FoundedYear, terms: d.Owner);
                }
                break;
            case WikiCategory.Vehicles:
                foreach (var c in sim.Cars.Values.Concat(sim.State.AuctionCars.Values).DistinctBy(c => c.Id))
                {
                    var m = Catalog.FindModel(c.ModelId);
                    string where = VehicleLocation(c), full = sim.Describe(c);
                    where = where.StartsWith("Sold to ", StringComparison.Ordinal) ? "Rival bought" : where == "Auction listing" ? "For auction" : where;
                    string name = full.StartsWith($"{c.Year} ", StringComparison.Ordinal) ? full[(c.Year.ToString().Length + 1)..] : full;
                    int known = c.KnownDefects.Count();
                    int? problemCount = known > 0 || c.ReconInspected ? known : null;
                    yield return Row("car:" + c.Id, [name, c.Year.ToString(), c.DisplayedMileage.ToString("N0", Culture), where, Money(sim.Guide.Retail(c)), known > 0 ? known.ToString() : c.ReconInspected ? "None found" : "Not checked"],
                        [null, c.Year, c.DisplayedMileage, null, sim.Guide.Retail(c), problemCount], m?.ManufacturerId ?? "", m?.BodyType ?? "", c.Year, c.Year, terms: $"{full} {c.Vin} {c.TitleBrand}");
                }
                break;
            case WikiCategory.Staff:
                foreach (var s in sim.Staff.Concat(sim.State.Candidates))
                {
                    bool hired = sim.Staff.Any(x => x.Id == s.Id);
                    bool exact = hired || s.Interviewed;
                    string job = sim.Content.Roles.Get(s.Role).Name;
                    string skillText = exact ? s.SkillScore.ToString() : $"{s.ResumeEstimateLow}–{s.ResumeEstimateHigh}?";
                    double skillSort = exact ? s.SkillScore : (s.ResumeEstimateLow + s.ResumeEstimateHigh) / 2.0;
                    var visibleTraits = exact ? s.Traits : s.Traits.Take(1);
                    yield return Row("staff:" + s.Id, [s.Name, job, skillText, Money(s.DailyWage), s.Specialty.ToString(), hired ? "Employee" : s.Interviewed ? "Interviewed" : "Candidate"],
                        [null, null, skillSort, s.DailyWage, null, null], terms: string.Join(' ', visibleTraits));
                }
                break;
            case WikiCategory.People:
                foreach (var p in sim.State.PeopleRegistry.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Id))
                {
                    int age = p.Age(Year);
                    int cars = p.OwnershipHistory.Count;
                    string role = RoleLabel(p.Role);
                    yield return Row("person:" + p.Id, [p.Name, role, age.ToString(), Money(p.AnnualIncome), p.CreditScore.ToString(), cars.ToString()],
                        [null, null, age, p.AnnualIncome, p.CreditScore, cars], terms: $"{p.Occupation} {p.Hometown}");
                }
                break;
            case WikiCategory.Parts:
                foreach (var d in sim.Content.PartCategories)
                {
                    var p = sim.PartsMarket.FindCategory(d.Id); double price = p?.PriceIndex ?? 1; int days = p?.LeadDays ?? d.BaseLeadDays;
                    long cost = (long)Math.Round(d.StockUnitCost * price); int stock = sim.PartsMarket.StockCount(d.Id);
                    yield return Row("part:" + d.Id, [d.Name, Money(cost), stock.ToString(), days.ToString(), p?.ActiveShockHeadline is null ? "Normal" : "Shortage", N(price)],
                        [null, cost, stock, days, null, price], terms: p?.ActiveShockHeadline ?? "");
                }
                break;
            case WikiCategory.Markets:
                foreach (var d in sim.Content.Segments)
                {
                    var s = sim.Market.FindSegment(d.Id); double price = s?.WholesaleIndex ?? 1, guide = s?.PublishedBookIndex ?? 1;
                    double change = 100 * (guide / Math.Max(.01, s?.PreviousBookIndex ?? 1) - 1); int cars = sim.Cars.Values.Count(c => sim.Guide.SegmentIdFor(c) == d.Id);
                    yield return Row("market:" + d.Id, [d.Name, d.Car, "×" + N(price), "×" + N(guide), N(change) + "%", cars.ToString()],
                        [null, null, price, guide, change, cars], terms: $"{d.Wants} {s?.DriverSummary}");
                }
                break;
            case WikiCategory.Notices:
                foreach (var n in IndustryNotices.Generate(Catalog).Where(n => n.IsPublished(sim.Clock.CurrentDate)))
                {
                    var q = Catalog.FindQuirk(n.QuirkId)!;
                    int count = Catalog.ModelYearSpecs.Where(s => s.Year <= Year && Catalog.QuirksForSpec(s).Any(v => v.Id == q.Id)).Select(s => s.ModelId).Distinct().Count();
                    yield return Row("issue:" + q.Id, [q.Name, Maker(n.ManufacturerId), n.Year.ToString(), n.Month.ToString(), n.Kind == IndustryNoticeKind.Recall ? "Recall" : "Bulletin", count.ToString()],
                        [null, null, n.Year, n.Month, null, count], n.ManufacturerId, first: n.Year, last: n.Year);
                }
                break;
            case WikiCategory.Findings:
                foreach (var k in Catalog.KnownIssues.Values.Where(k => k.ObservedCases > 0))
                {
                    var q = Catalog.FindQuirk(k.QuirkId); if (q is null) continue;
                    string maker = IndustryNotices.ManufacturerId(Catalog, q); var date = sim.Calendar.DateOf(k.DiscoveredDay);
                    yield return Row("issue:" + q.Id, [q.Name, Maker(maker), date.FormatMonthYear(), k.ObservedCases.ToString(), q.Severity.ToString(), q.Scope.ToString()],
                        [null, null, k.DiscoveredDay, k.ObservedCases, (int)q.Severity, null], maker, first: date.Year, last: Year);
                }
                break;
            case WikiCategory.WorldLog:
                foreach (var e in Timeline())
                {
                    var date = sim.Calendar.DateOf(e.Day);
                    yield return Row("log:" + e.Id, [e.YearOnly ? date.Year.ToString() : $"{date.FormatMonthYear()} d{date.DayOfMonth}", e.Headline, e.Category, Catalog.FindModel(e.ModelId)?.Name ?? "", Maker(e.MakerId), sim.State.RivalDealers.FirstOrDefault(d => d.Id == e.RivalId)?.Name ?? ""],
                        [e.Day * (double)SimTime.TicksPerDay + e.Tick % SimTime.TicksPerDay + e.Sequence * 1e-9, null, null, null, null, null], e.MakerId, first: date.Year, last: date.Year, terms: e.Detail);
                }
                break;
        }
    }

    public IReadOnlyList<WikiLogItem> Timeline()
    {
        var events = new List<WikiLogItem>();
        int Day(int year, int month = 1) => ((year - sim.Calendar.EpochYear) * 12 + month - sim.Calendar.EpochMonth) * sim.Calendar.DaysPerMonth;
        foreach (var m in Catalog.Manufacturers.Where(m => m.FoundedYear <= Year))
        {
            events.Add(new("founded:" + m.Id, Day(m.FoundedYear), "Industry", m.Name + " founded", "The car maker entered the industry.", MakerId: m.Id, RelatedAddress: "maker:" + m.Id, YearOnly: true));
            if (m.DefunctYear is int end && end <= Year) events.Add(new("closed:" + m.Id, Day(end), "Industry", m.Name + " closed", "The maker went out of business.", MakerId: m.Id, RelatedAddress: "maker:" + m.Id, YearOnly: true));
        }
        foreach (var d in sim.State.RivalDealers.Where(d => d.FoundedYear <= Year))
            events.Add(new("dealer-founded:" + d.Id, Day(d.FoundedYear), "Rival dealers", d.Name + " founded", $"{d.Owner} established the dealership in {d.Town}.", RivalId: d.Id, RelatedAddress: "rival:" + d.Id, YearOnly: true));
        foreach (var m in Catalog.Models.Where(m => m.FirstYear <= Year))
        {
            events.Add(new("launch:" + m.Id, Day(m.FirstYear), "Model launches", $"{Maker(m.ManufacturerId)} {m.Name} launched", "First model year of this vehicle.", m.Id, m.ManufacturerId, RelatedAddress: "model:" + m.Id, YearOnly: true));
            if (m.LastYear < Year) events.Add(new("ended:" + m.Id, Day(m.LastYear + 1), "Industry", m.Name + " production ended", $"Last model year: {m.LastYear}.", m.Id, m.ManufacturerId, RelatedAddress: "model:" + m.Id, YearOnly: true));
        }
        foreach (var n in IndustryNotices.Generate(Catalog).Where(n => n.IsPublished(sim.Clock.CurrentDate)))
        {
            var q = Catalog.FindQuirk(n.QuirkId)!;
            events.Add(new("notice:" + q.Id, Day(n.Year, n.Month), "Recalls and bulletins", (n.Kind == IndustryNoticeKind.Recall ? "Recall: " : "Bulletin: ") + q.Name,
                $"Affected model years {q.StartYear} to {Math.Min(q.EndYear, Year)}.", MakerId: n.ManufacturerId, RelatedAddress: "issue:" + q.Id));
        }
        foreach (var s in Catalog.ModelYearSpecs.Where(s => s.Year <= Year && s.Year > Catalog.FindModel(s.ModelId)!.FirstYear && s.TrimLevel == 0))
        {
            var model = Catalog.FindModel(s.ModelId)!;
            events.Add(new("year:" + s.Id, Day(s.Year), "Model-year updates", $"{s.Year} {Maker(s.ManufacturerId)} {model.Name}",
                $"{s.Horsepower} horsepower, {s.CombinedMpg:0.0} mpg, new price {Money(s.Msrp)}.", s.ModelId, s.ManufacturerId, RelatedAddress: "spec:" + s.Id, YearOnly: true));
        }
        foreach (var e in Catalog.Engines.Values.Where(e => e.FirstYear <= Year))
            events.Add(new("engine:" + e.Id, Day(e.FirstYear), "Hardware launches", e.Name + " engine introduced", $"{e.DisplacementL:0.0} litres, {e.Layout}, {e.Horsepower} horsepower.", MakerId: e.ManufacturerId, RelatedAddress: "engine:" + e.Id, YearOnly: true));
        foreach (var t in Catalog.Transmissions.Values.Where(t => t.FirstYear <= Year))
            events.Add(new("trans:" + t.Id, Day(t.FirstYear), "Hardware launches", t.Name + " transmission introduced", $"{t.Gears} gears. {TransmissionName(t.Kind)}.", MakerId: t.ManufacturerId, RelatedAddress: "trans:" + t.Id, YearOnly: true));
        foreach (var c in Catalog.Chassis.Values.Where(c => c.FirstYear <= Year))
            events.Add(new("chassis:" + c.Id, Day(c.FirstYear), "Hardware launches", c.Name + " introduced", $"{c.BodyType}. {DriveName(c.Drivetrain)} drive.", MakerId: c.ManufacturerId, RelatedAddress: "chassis:" + c.Id, YearOnly: true));
        for (int i = 0; i < sim.State.WorldHistory.Count; i++)
        {
            var e = sim.State.WorldHistory[i];
            events.Add(new("event:" + i, e.Day, e.Category, e.Headline, e.Detail, e.ModelId, e.ManufacturerId, e.RivalId, Tick: e.Tick, Sequence: i));
        }
        for (int i = 0; i < sim.Ledger.Disposals.Count; i++)
        {
            var d = sim.Ledger.Disposals[i];
            string kind = d.IsNoteSale ? "store loan note sold" : DisposalName(d.Kind.ToString());
            events.Add(new("disposal:" + i, d.DayIndex, "Your dealership", $"{d.Description}: {kind}",
                d.IsNoteSale ? $"Received {Money(d.Price)} for a {Money(d.Invested)} balance. Discount {Money(-d.Profit)}."
                    : d.Kind == DisposalKind.WriteOff ? $"{Money(d.Invested)} was still owed. "
                        + (d.Price > 0 ? $"You took the car back, worth {Money(d.Price)}." : "The car couldn't be found.")
                    : d.OnStoreLoan ? $"Sold on a store loan for {Money(d.Price)} in all. Invested {Money(d.Invested)}. {d.DaysInStock} days on your lot."
                    : $"Received {Money(d.Price)}. Invested {Money(d.Invested)}. Profit/loss {Money(d.Profit)}. {d.DaysInStock} days on your lot.", d.ModelId, Catalog.FindModel(d.ModelId)?.ManufacturerId ?? ""));
        }
        // Old saves retain the rolling headlines they still have. Archive them until new journal entries take over.
        foreach (var n in sim.Market.News.Where(n => !sim.State.WorldHistory.Any(e => e.Day == n.DayIndex && e.Headline == n.Headline)))
            if (n.Category != "industry") events.Add(new("oldnews:" + n.DayIndex + ":" + n.Headline, n.DayIndex, "Market news", n.Headline, n.Summary));
        return events.Where(e => e.Day <= sim.Today).OrderByDescending(e => e.Day).ThenByDescending(e => e.Tick).ThenByDescending(e => e.Sequence).ThenBy(e => e.Id, StringComparer.Ordinal).ToList();
    }

    public static string TransmissionName(TransmissionKind kind) => kind == TransmissionKind.Manual ? "Manual" : kind == TransmissionKind.OverdriveAuto ? "Automatic with overdrive" : "Automatic";
    public string VehicleLocation(Car car)
    {
        if (sim.Cars.ContainsKey(car.Id)) return CarStatusName(car.Status);
        var lot = sim.State.Auction.Lots.FirstOrDefault(l => l.CarId == car.Id);
        return lot?.Status == LotStatus.Lost ? lot.SoldTo is { } buyer ? "Sold to " + buyer : "Auction passed" : "Auction listing";
    }
    public static string DriveName(DrivetrainKind kind) => kind == DrivetrainKind.Fwd ? "Front-wheel" : kind == DrivetrainKind.Rwd ? "Rear-wheel" : "Four-wheel";
    public static string CarStatusName(CarStatus status) => status switch { CarStatus.OnStall => "On your lot", CarStatus.InRecon => "In your shop", CarStatus.Sublet => "At specialist", CarStatus.Consigned => "At auction", CarStatus.OnTestDrive => "Test drive", CarStatus.Moving => "Moving", _ => "Needs parking" };
    private static string DisposalName(string kind) => kind switch { "Retail" => "sold to customer", "Wholesale" => "sold to dealer", "Auction" => "sold at auction", "Stolen" => "stolen", "Returned" => "returned", "WriteOff" => "store loan written off", _ => kind };
    public static string RoleLabel(PersonRoleTag tag) => tag switch
    {
        PersonRoleTag.Staff => "Employee",
        PersonRoleTag.Candidate => "Applicant",
        PersonRoleTag.RivalOwner => "Rival owner",
        PersonRoleTag.PriorOwner => "Prior owner",
        _ => "Customer",
    };
}
