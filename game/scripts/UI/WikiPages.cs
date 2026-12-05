using System.Text;
using DealershipTycoon.Sim;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Game.UI;

/// <summary>Read-only wiki pages. All fault descriptions pass through the same visibility check.</summary>
public sealed partial class WikiPages(Simulation sim)
{
    private static readonly System.Globalization.CultureInfo Culture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
    private static string Money(long value) => value < 0 ? "-$" + (-value).ToString("N0", Culture) : "$" + value.ToString("N0", Culture);
    private static string Miles(int value) => value.ToString("N0", Culture) + " mi";
    private WorldCatalog Catalog => sim.State.Catalog;
    private int Year => sim.Clock.CurrentDate.Year;
    private IEnumerable<IndustryNotice> Published => IndustryNotices.Generate(Catalog).Where(n => n.IsPublished(sim.Clock.CurrentDate));
    private static string Escape(string value) => value.Replace("[", "[lb]");
    private static string Link(string address, string text) => $"[url={address}]{Escape(text)}[/url]";
    private static string Title(string text) => $"[font_size=23][b]{Escape(text)}[/b][/font_size]\n\n";
    private static string Heading(string text) => $"\n[b]{Escape(text)}[/b]\n";
    private string MakerLink(string id) => Link("maker:" + id, Catalog.FindManufacturer(id)?.Name ?? id);
    private string ModelName(VehicleModel model) => Catalog.GenerationsOf(model).Count(m => m.FirstYear <= Year) > 1
        ? $"{model.Name} ({GenerationLabels.OrdinalNumber(model.Generation)} gen.)" : model.Name;
    private string ModelLink(VehicleModel model) => Link("model:" + model.Id, ModelName(model));
    private string Years(int first, int last, string makerId = "")
    {
        int? closed = Catalog.FindManufacturer(makerId)?.DefunctYear;
        bool current = last >= Year && !(closed <= Year);
        return $"{first} to {(current ? "present" : Math.Min(last, closed ?? Year).ToString())}";
    }

    public IReadOnlyList<(string Address, string Name)> Search(string query)
    {
        var entries = new List<(string Address, string Name)>();
        var published = Published.Select(n => n.QuirkId).ToHashSet(StringComparer.Ordinal);
        entries.AddRange(Catalog.Manufacturers.Where(m => m.FoundedYear <= Year).Select(m => ("maker:" + m.Id, m.Name)));
        entries.AddRange(Catalog.Models.Where(m => m.FirstYear <= Year).Select(m => ("model:" + m.Id, $"{Catalog.FindManufacturer(m.ManufacturerId)?.Name} {ModelName(m)}")));
        entries.AddRange(Catalog.Engines.Values.Where(e => e.FirstYear <= Year).Select(e => ("engine:" + e.Id, e.Name + " engine")));
        entries.AddRange(Catalog.Transmissions.Values.Where(t => t.FirstYear <= Year).Select(t => ("trans:" + t.Id, t.Name + " transmission")));
        entries.AddRange(sim.State.RivalDealers.Select(d => ("rival:" + d.Id, d.Name)));
        entries.AddRange(Catalog.Chassis.Values.Where(c => c.FirstYear <= Year).Select(c => ("chassis:" + c.Id, c.Name)));
        entries.AddRange(Catalog.ModelYearSpecs.Where(s => s.Year <= Year).Select(s => ("spec:" + s.Id, $"{s.Year} {Catalog.FindManufacturer(s.ManufacturerId)?.Name} {Catalog.FindModel(s.ModelId)?.Name} {TrimLabel(s)}")));
        entries.AddRange(sim.Cars.Values.Concat(sim.State.AuctionCars.Values).Select(c => ("car:" + c.Id, sim.Describe(c) + " (individual car)")));
        entries.AddRange(sim.Staff.Concat(sim.State.Candidates).Select(p => ("staff:" + p.Id, p.Name)));
        entries.AddRange(sim.Content.PartCategories.Select(p => ("part:" + p.Id, p.Name)));
        entries.AddRange(sim.Content.Segments.Select(p => ("market:" + p.Id, p.Name + " buyers")));
        entries.AddRange(Catalog.Quirks.Where(q => Catalog.IsKnownIssue(q.Id) || published.Contains(q.Id)).Select(q => ("issue:" + q.Id, q.Name)));
        entries.Add(("notices", "Recalls & bulletins"));
        entries.Add(("findings", "Your shop's findings"));
        var matches = entries.Where(e => e.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
        var logMatches = new WikiDatabase(sim).Timeline()
            .Where(e => e.Headline.Contains(query, StringComparison.OrdinalIgnoreCase) || e.Detail.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(e => (Address: "log:" + e.Id, Name: (e.YearOnly ? sim.Calendar.DateOf(e.Day).Year.ToString() : sim.Calendar.DateOf(e.Day).FormatMonthYear()) + ": " + e.Headline));
        return matches.Concat(logMatches).OrderBy(e => e.Name).ToList();
    }

    public string Build(string address)
    {
        string[] parts = address.Split(':', 2);
        string id = parts.Length > 1 ? parts[1] : "";
        return parts[0] switch
        {
            "maker" => Maker(id), "model" => Model(id), "engine" => Engine(id), "trans" => Transmission(id),
            "rival" => Rival(id), "rivals" => Rival(""), "notices" => Notices(), "findings" => Findings(),
            "search" => SearchPage(id), "spec" => Specification(id), "chassis" => Chassis(id),
            "car" => Vehicle(id), "staff" => Staff(id), "part" => Part(id), "market" => Market(id),
            "issue" => Issue(id), "log" => Log(id), _ => Home(),
        };
    }

    private string Home()
    {
        var b = new StringBuilder(Title("World Wiki"));
        b.AppendLine($"Your guide to the car world in {sim.Clock.CurrentDate.FormatMonthYear()}. Follow the underlined links or search for a maker, model, engine or dealer.");
        b.Append(Heading("The live world database"));
        b.AppendLine($"{Catalog.Models.Count(m => m.FirstYear <= Year)} models, {Catalog.ModelYearSpecs.Count(s => s.Year <= Year)} model-year specifications, {Catalog.Engines.Values.Count(e => e.FirstYear <= Year)} engines and {Catalog.Transmissions.Values.Count(t => t.FirstYear <= Year)} transmissions.");
        b.AppendLine("Choose a database above. Type to search, filter by maker, body and years, and click a column heading to sort. Models show their latest available specification; Model years lists each year's version.");
        b.AppendLine(Link("db:Models", "Browse all vehicle models") + " | " + Link("db:ModelYears", "Compare model years") + " | " + Link("db:WorldLog", "Read the world log"));
        b.AppendLine("The database refreshes while open. New launches, notices, findings and career events appear as they happen. Future events and undiscovered faults are hidden.");
        b.AppendLine("Industry history and saved car sales are backfilled. Detailed career events are kept from this update onward; older careers can only show what their saves retained.");
        b.Append(Heading("Latest world events"));
        foreach (var e in new WikiDatabase(sim).Timeline().Take(5))
            b.AppendLine($"{(e.YearOnly ? sim.Calendar.DateOf(e.Day).Year.ToString() : sim.Calendar.DateOf(e.Day).FormatMonthYear())} - {Link("log:" + e.Id, e.Headline)}");
        b.Append(Heading("Car makers"));
        foreach (var m in Catalog.Manufacturers.Where(m => m.FoundedYear <= Year).OrderBy(m => m.Name))
            b.AppendLine($"• {MakerLink(m.Id)} — {Escape(m.Origin)}{(m.DefunctYear <= Year ? "; no longer in business" : "")}");
        b.Append(Heading("Around your dealership"));
        b.AppendLine(Link("rivals", "Rival dealers") + " — owners, towns and your auction history.");
        b.AppendLine(Link("notices", "Recalls & bulletins") + " — problems made public by the industry.");
        b.AppendLine(Link("findings", "Your shop's findings") + " — recurring problems your mechanics have seen.");
        return b.ToString();
    }

    private string Maker(string id)
    {
        var m = Catalog.FindManufacturer(id);
        if (m is null || m.FoundedYear > Year) return Missing();
        var models = Catalog.Models.Where(v => v.ManufacturerId == id && v.FirstYear <= Year).OrderBy(v => v.Name).ToList();
        var b = new StringBuilder(Title(m.Name));
        b.AppendLine($"{Escape(sim.Content.Nations.Get(m.NationId).Name)} • {Escape(m.Origin)} • Founded {m.FoundedYear}{(m.DefunctYear <= Year ? $" • Closed {m.DefunctYear}" : " • In business")}");
        b.AppendLine($"Standing: {(m.Reputation >= .72 ? "Respected" : m.Reputation >= .5 ? "Established" : "Mixed")}. Engineering: {(m.EngineeringBudget >= .72 ? "Advanced" : m.EngineeringBudget >= .48 ? "Solid" : "Conventional")}. Approach: {(m.CostCuttingBias >= .52 ? "Built to a low price" : m.CostCuttingBias <= .3 ? "Built to last" : "Balanced cost and quality")}.");
        b.Append(Heading("Lineup now"));
        foreach (var v in models.Where(v => v.LastYear >= Year && !(m.DefunctYear <= Year))) b.AppendLine($"• {ModelLink(v)} — {Escape(v.BodyType)}, since {v.FirstYear}");
        if (!models.Any(v => v.LastYear >= Year && !(m.DefunctYear <= Year))) b.AppendLine("No models in production.");
        b.Append(Heading("Past models"));
        foreach (var v in models.Where(v => v.LastYear < Year || m.DefunctYear <= Year)) b.AppendLine($"• {ModelLink(v)} — {Years(v.FirstYear, v.LastYear, v.ManufacturerId)}");
        b.Append(Heading("Hardware families"));
        foreach (var e in Catalog.Engines.Values.Where(e => e.ManufacturerId == id && e.FirstYear <= Year)) b.AppendLine(Link("engine:" + e.Id, e.Name));
        foreach (var t in Catalog.Transmissions.Values.Where(t => t.ManufacturerId == id && t.FirstYear <= Year)) b.AppendLine(Link("trans:" + t.Id, t.Name));
        foreach (var c in Catalog.Chassis.Values.Where(c => c.ManufacturerId == id && c.FirstYear <= Year)) b.AppendLine(Link("chassis:" + c.Id, c.Name));
        b.Append(RelatedHistory(makerId: id));
        b.Append(Heading("Timeline"));
        var events = new List<(int Year, string Text)> { (m.FoundedYear, "Company founded.") };
        foreach (var v in models)
        {
            events.Add((v.FirstYear, $"{ModelLink(v)} launched."));
            if (v.LastYear < Year) events.Add((v.LastYear, $"Last model year for {ModelLink(v)}."));
        }
        foreach (var n in Published.Where(n => n.ManufacturerId == id)) events.Add((n.Year, Notice(n)));
        if (m.DefunctYear is int end && end <= Year) events.Add((end, "Company went out of business. Parts may be harder to find."));
        foreach (var e in events.OrderBy(e => e.Year)) b.AppendLine($"{e.Year} — {e.Text}");
        return b.ToString();
    }

    private string Model(string id)
    {
        var m = Catalog.FindModel(id);
        if (m is null || m.FirstYear > Year) return Missing();
        var specs = Catalog.ModelYearSpecs.Where(s => s.ModelId == id && s.Year <= Year).OrderByDescending(s => s.Year).ToList();
        var b = new StringBuilder(Title(m.Name));
        b.AppendLine(Escape(GenerationLabels.Label(m, Year, Catalog.FindManufacturer(m.ManufacturerId)?.DefunctYear)));
        b.AppendLine($"{MakerLink(m.ManufacturerId)} • {Escape(m.BodyType)}");
        b.Append(Heading("Generations"));
        foreach (var generation in Catalog.GenerationsOf(m).Where(g => g.FirstYear <= Year))
            b.AppendLine(Link("model:" + generation.Id, GenerationLabels.Label(generation, Year,
                Catalog.FindManufacturer(generation.ManufacturerId)?.DefunctYear)));
        b.Append(Heading("Your history with this model"));
        var sold = sim.Ledger.Disposals.Where(d => d.ModelId == id && d.Kind is DisposalKind.Retail or DisposalKind.Wholesale or DisposalKind.Auction).ToList();
        b.AppendLine(sold.Count == 0 ? "You have not recorded any sales of this model." : $"{sold.Count} sold • Average profit {Money((long)sold.Average(d => d.Profit))} • Average days to sell {sold.Average(d => d.DaysInStock):0.0}");
        b.AppendLine("Includes customer, dealer and auction sales. Older saves may have sales without a model recorded.");
        b.Append(Heading("Recalls, bulletins and shop findings"));
        b.Append(Problems(specs.SelectMany(Catalog.QuirksForSpec).DistinctBy(q => q.Id)));
        b.Append(Heading("Platform and size"));
        b.AppendLine(Link("chassis:" + m.ChassisId, Catalog.FindChassis(m.ChassisId)?.Name ?? "Platform") + $". {m.LengthM:0.00} m long, {m.WidthM:0.00} m wide.");
        b.Append(RelatedHistory(modelId: id));
        if (specs.Count > 0)
        {
            int latest = specs[0].Year;
            var current = Catalog.TrimsOf(id, latest).ToList();
            b.Append(Heading($"Trims ({latest})"));
            b.AppendLine(current.Count == 1
                ? "Sold in one trim only."
                : $"{current.Count} trims, from {Money(current.Min(s => s.Msrp))} to {Money(current.Max(s => s.Msrp))} new. Higher trims carry more equipment and are worth more used.");
            foreach (var s in current)
            {
                b.AppendLine($"\n[b]{Link("spec:" + s.Id, TrimLabel(s))}[/b] — new price {Money(s.Msrp)} • {s.Horsepower} hp{(s.SportTrim ? " • sporty trim" : "")}");
                b.AppendLine("Standard: " + EquipmentText(s));
            }
        }

        b.Append(Heading("Specifications by model year"));
        b.AppendLine("New price is the original sticker price, before used-car wear and changes in the market.");
        foreach (var year in specs.GroupBy(s => s.Year))
        {
            b.AppendLine($"\n[b]{year.Key}[/b]");
            foreach (var s in year.OrderBy(s => s.TrimLevel))
            {
                b.AppendLine($"{Link("spec:" + s.Id, TrimLabel(s))} — {Link("engine:" + s.EngineId, Catalog.FindEngine(s.EngineId)?.Name ?? s.EngineId)}, "
                    + $"{Link("trans:" + s.TransmissionId, Catalog.FindTransmission(s.TransmissionId)?.Name ?? s.TransmissionId)} • {s.Horsepower} hp • "
                    + $"{s.CombinedMpg:0.0} mpg • 0–60 mph in {s.ZeroToSixtySec:0.0} seconds • New price {Money(s.Msrp)}");
            }
        }

        return b.ToString();
    }

    private string Engine(string id)
    {
        var e = Catalog.FindEngine(id);
        if (e is null || e.FirstYear > Year) return Missing();
        return Title(e.Name) + $"{MakerLink(e.ManufacturerId)} • {Years(e.FirstYear, e.LastYear, e.ManufacturerId)}\n{e.DisplacementL:0.0} litres • {e.Layout} • {e.Horsepower} hp • {e.PeakTorqueLbFt} lb-ft of pulling force\n"
            + $"Materials: {Material(e.BlockMaterial)} block, {Material(e.HeadMaterial)} head. Valvetrain: {Valvetrain(e.Valvetrain)}. Timing drive: {e.TimingDrive}.\nAspiration: {(e.Aspiration == AspirationKind.Turbo ? "Turbocharged" : "Naturally aspirated")}. Fuel system: {Fuel(e.FuelDelivery)}. Compression ratio: {e.CompressionRatio:0.0}:1. Redline: {e.RedlineRpm:N0} rpm.\n"
            + Heading("Models using this engine") + ModelsUsing(s => s.EngineId == id)
            + Heading("Known recurring problems") + Problems(Catalog.Quirks.Where(q => q.TargetFamilyId == id));
    }

    private static string Material(EngineMaterial value) => value == EngineMaterial.CastIron ? "Cast iron" : "Aluminum";
    private static string Valvetrain(ValvetrainKind value) => value switch { ValvetrainKind.Ohv => "Pushrod (OHV)", ValvetrainKind.Sohc => "Single overhead cam", _ => "Dual overhead cam" };
    private static string Fuel(FuelDeliveryKind value) => value switch { FuelDeliveryKind.Carb => "Carburetor", FuelDeliveryKind.Tbi => "Throttle-body injection", FuelDeliveryKind.Mpfi => "Multi-point injection", _ => "Diesel" };

    private string Transmission(string id)
    {
        var t = Catalog.FindTransmission(id);
        if (t is null || t.FirstYear > Year) return Missing();
        string kind = t.Kind == TransmissionKind.Manual ? "Manual" : t.Kind == TransmissionKind.OverdriveAuto ? "Automatic with a cruising gear" : "Automatic";
        return Title(t.Name) + $"{MakerLink(t.ManufacturerId)} • {Years(t.FirstYear, t.LastYear, t.ManufacturerId)}\n{kind} • {t.Gears} gears • {(t.HasExternalCooler ? "Extra cooling fitted" : "Standard cooling")}\n"
            + $"Rated torque capacity: {t.TorqueCapacityLbFt:N0} lb-ft.\n"
            + Heading("Models using this transmission") + ModelsUsing(s => s.TransmissionId == id)
            + Heading("Known recurring problems") + Problems(Catalog.Quirks.Where(q => q.TargetFamilyId == id));
    }

    private string ModelsUsing(Func<ModelYearSpec, bool> predicate) => string.Join("\n", Catalog.ModelYearSpecs.Where(s => s.Year <= Year).Where(predicate).GroupBy(s => s.ModelId).Select(g => $"• {ModelLink(Catalog.FindModel(g.Key)!)} — {g.Min(s => s.Year)}–{g.Max(s => s.Year)}")) + "\n";

    private string Notice(IndustryNotice n)
    {
        var q = Catalog.FindQuirk(n.QuirkId)!;
        return $"{new DealershipTycoon.Sim.Core.GameDate(n.Year, n.Month, 1).FormatMonthYear()} {(n.Kind == IndustryNoticeKind.Recall ? "recall" : "trade bulletin")}: {Escape(q.Name)}. Affected years {q.StartYear}–{Math.Min(q.EndYear, Year)}. {FamilyLink(q)}";
    }

    private string FamilyLink(CatalogQuirk q) => q.Scope switch
    {
        QuirkScope.Engine => Link("engine:" + q.TargetFamilyId, Catalog.FindEngine(q.TargetFamilyId)?.Name ?? "Engine"),
        QuirkScope.Transmission => Link("trans:" + q.TargetFamilyId, Catalog.FindTransmission(q.TargetFamilyId)?.Name ?? "Transmission"),
        _ => MakerLink(IndustryNotices.ManufacturerId(Catalog, q)),
    };

    private string Problems(IEnumerable<CatalogQuirk> candidates)
    {
        var published = Published.ToDictionary(n => n.QuirkId);
        var b = new StringBuilder();
        foreach (var q in candidates.Where(q => Catalog.IsKnownIssue(q.Id) || published.ContainsKey(q.Id)))
        {
            b.AppendLine($"\n[b]{Escape(q.Name)}[/b] — {(q.Severity == QuirkSeverity.Major ? "Serious" : q.Severity == QuirkSeverity.Moderate ? "Moderate" : "Minor")} • {FamilyLink(q)}");
            b.AppendLine($"Affected model years {q.StartYear}–{Math.Min(q.EndYear, Year)}. Part: {Escape(sim.Content.VehicleParts[(int)q.TargetPartId].Name)}. Often appears around {Miles(q.TriggerMileageStart)}–{Miles(q.TriggerMileageEnd)}.");
            if (published.TryGetValue(q.Id, out var n)) b.AppendLine(Notice(n));
            if (Catalog.KnownIssues.TryGetValue(q.Id, out var k) && k.ObservedCases > 0) b.AppendLine($"Shop observations: {k.ObservedCases} • Known since {sim.Calendar.DateOf(k.DiscoveredDay).FormatMonthYear()}.");
        }
        return b.Length == 0 ? "No published problems or shop findings recorded. This does not guarantee a trouble-free car.\n" : b.ToString();
    }

    private string Notices()
    {
        var b = new StringBuilder(Title("Recalls & bulletins"));
        b.AppendLine("A recall is a maker's public response to a serious fault. A trade bulletin is repair advice shared with shops. Both help your mechanics diagnose recurring problems. Recall repairs are not available yet.");
        var notices = Published.OrderByDescending(n => n.Year).ThenByDescending(n => n.Month).ToList();
        if (notices.Count == 0) b.AppendLine("No notices have been published yet.");
        foreach (var n in notices) b.AppendLine("\n" + MakerLink(n.ManufacturerId) + " — " + Notice(n));
        return b.ToString();
    }

    private string Findings() => Title("Your shop's findings")
        + $"Your mechanics get +{DiagnosticEngine.KnownIssueAccuracyBonus:P0} diagnosis accuracy for known recurring faults. Published notices help too.\n"
        + Problems(Catalog.Quirks.Where(q => Catalog.KnownIssues.TryGetValue(q.Id, out var k) && k.ObservedCases > 0));

    private string Rival(string id)
    {
        if (id.Length == 0) return Title("Rival dealers") + string.Join("\n", sim.State.RivalDealers.Select(d => Link("rival:" + d.Id, d.Name)));
        var d = sim.State.RivalDealers.FirstOrDefault(d => d.Id == id);
        if (d is null) return Missing();
        var r = sim.State.RivalRecords[id];
        var b = new StringBuilder(Title(d.Name));
        b.AppendLine($"Owner: {Escape(d.Owner)} • {Escape(d.Town)} • Founded {d.FoundedYear}\n{Escape(d.Blurb)}");
        b.Append(Heading("Auction track record"));
        b.AppendLine($"Cars bought: {r.CarsBought} • Spent: {Money(r.TotalSpent)}\nTimes they beat you: {r.TimesBeatYou} • Times you beat them: {r.TimesYouBeatThem}\nCars bought from you: {r.CarsBoughtFromYou}");
        b.AppendLine("Records begin with this wiki update. Winning a car counts against each dealer in that lot; a rival win counts when you enter or leave a max bid. Unplayed lots count as purchases only.");
        b.Append(RelatedHistory(rivalId: id));
        b.Append(Heading("Recent buys"));
        if (r.RecentBuys.Count == 0) b.AppendLine("No purchases recorded yet.");
        foreach (var buy in r.RecentBuys)
            b.AppendLine($"{sim.Calendar.DateOf(buy.Day).FormatMonthYear()} — {Link("model:" + buy.ModelId, buy.Description)} for {Money(buy.Price)}{(buy.FromPlayer ? " (from your store)" : "")}");
        return b.ToString();
    }

    private string SearchPage(string query)
    {
        var results = Search(query);
        return Title("Search: " + query) + (results.Count == 0 ? "No matching pages." : string.Join("\n", results.Select(e => Link(e.Address, e.Name))));
    }

    private static string Missing() => Title("Page unavailable") + "This page is not part of the world yet. " + Link("home", "Go home");
}
