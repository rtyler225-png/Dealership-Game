using System.Text;
using DealershipTycoon.Sim.Catalog;

namespace DealershipTycoon.Game.UI;

public sealed partial class WikiPages
{
    private string RelatedHistory(string modelId = "", string makerId = "", string rivalId = "",
        int limit = 10, string heading = "Recent history")
    {
        var events = new WikiDatabase(sim).Timeline().Where(e =>
            (modelId.Length == 0 || e.ModelId == modelId) && (makerId.Length == 0 || e.MakerId == makerId) && (rivalId.Length == 0 || e.RivalId == rivalId)).ToList();
        var b = new StringBuilder(Heading(heading));
        b.Append(events.Count == 0 ? "No events recorded yet.\n" : Table(["Date", "Event"], events.Take(limit)
            .Select(e => new[] { e.YearOnly ? sim.Calendar.DateOf(e.Day).Year.ToString() : sim.Calendar.DateOf(e.Day).FormatMonthYear(),
                Link("log:" + e.Id, e.Headline) })));
        string query = modelId.Length > 0 ? Catalog.FindModel(modelId)?.Name ?? "" : makerId.Length > 0 ? Catalog.FindManufacturer(makerId)?.Name ?? "" : sim.State.RivalDealers.FirstOrDefault(d => d.Id == rivalId)?.Name ?? "";
        b.AppendLine(Link("db:WorldLog:" + Uri.EscapeDataString(query), "Browse the full world log"));
        return b.ToString();
    }

    private string Specification(string id)
    {
        var s = Catalog.FindSpec(id);
        if (s is null || s.Year > Year) return Missing();
        var m = Catalog.FindModel(s.ModelId)!;
        var b = new StringBuilder(Title($"{s.Year} {MakerName(s.ManufacturerId)} {m.Name} {TrimLabel(s)}"));
        b.AppendLine(MakerLink(s.ManufacturerId) + " | " + ModelLink(m));
        var siblings = Catalog.TrimsOf(s.ModelId, s.Year).ToList();
        b.Append(Heading("Trim and equipment"));
        b.AppendLine(siblings.Count == 1
            ? "The only trim this year."
            : $"Trim {siblings.IndexOf(s) + 1} of {siblings.Count}{(s.SportTrim ? ", the sporty one" : s.TrimLevel == 0 ? ", the base car" : siblings[^1] == s ? ", the top of the range" : "")}.");
        b.AppendLine("Standard equipment: " + Escape(EquipmentText(s)));
        if (siblings.Count > 1)
        {
            b.AppendLine("Other trims this year: " + string.Join(", ", siblings.Where(o => o != s).Select(o => $"{Link("spec:" + o.Id, TrimLabel(o))} ({Money(o.Msrp)})")));
        }

        b.Append(Heading("Factory specification"));
        b.Append(Facts(("Body style", Escape(m.BodyType)), ("Curb weight", $"{s.CurbWeightLbs:N0} lb"),
            ("Power", $"{s.Horsepower} hp"), ("Torque", $"{s.PeakTorqueLbFt} lb-ft"),
            ("0–60 mph", $"{s.ZeroToSixtySec:0.0} seconds"), ("Combined fuel economy", $"{s.CombinedMpg:0.0} mpg"),
            ("Original new price", Money(s.Msrp)), ("Annual sales", $"{s.AnnualSalesVolume:N0} cars")));
        b.AppendLine("Used prices depend on condition and today's market; the original new price is not a current valuation.");
        b.Append(Heading("Shared hardware"));
        b.AppendLine(Link("engine:" + s.EngineId, Catalog.FindEngine(s.EngineId)?.Name ?? s.EngineId));
        b.AppendLine(Link("trans:" + s.TransmissionId, Catalog.FindTransmission(s.TransmissionId)?.Name ?? s.TransmissionId));
        b.AppendLine(Link("chassis:" + s.ChassisId, Catalog.FindChassis(s.ChassisId)?.Name ?? s.ChassisId));
        if (s.MarketSegmentId.Length > 0 && sim.Content.Segments.TryGet(s.MarketSegmentId, out var segment)) b.AppendLine("Bought by: " + Link("market:" + segment.Id, segment.Name + " buyers"));
        b.Append(Heading("Known recurring problems for this year"));
        b.Append(Problems(Catalog.QuirksForSpec(s)));
        b.Append(RelatedHistory(modelId: m.Id));
        return b.ToString();
    }

    private string MakerName(string id) => Catalog.FindManufacturer(id)?.Name ?? "";

    private static string TrimLabel(ModelYearSpec s) => s.TrimName.Length > 0 ? s.TrimName : "Base";

    private string EquipmentText(ModelYearSpec s) => s.Equipment.Count == 0
        ? "nothing beyond the basics."
        : string.Join(", ", s.Equipment.Select(e => sim.Content.Equipment.TryGet(e, out var def) ? def.Name : e)) + ".";

    private string Chassis(string id)
    {
        var c = Catalog.FindChassis(id);
        if (c is null || c.FirstYear > Year) return Missing();
        return Title(c.Name) + MakerLink(c.ManufacturerId) + $" | {Years(c.FirstYear, c.LastYear, c.ManufacturerId)}\n"
            + Heading("Platform specifications")
            + Facts(("Body style", Escape(c.BodyType)), ("Drive", WikiDatabase.DriveName(c.Drivetrain)),
                ("Length", $"{c.LengthM:0.00} m"), ("Width", $"{c.WidthM:0.00} m"),
                ("Base weight", $"{c.BaseCurbWeightLbs:N0} lb"))
            + Heading("Models using this platform") + ModelsUsing(s => s.ChassisId == id)
            + Heading("Known recurring problems") + Problems(Catalog.Quirks.Where(q => q.TargetFamilyId == id));
    }

    private string Vehicle(string id)
    {
        if (PublicCar(id) is not { } c) return Missing();
        var b = new StringBuilder(Title(sim.Describe(c)));
        var m = Catalog.FindModel(c.ModelId);
        if (m is not null) b.AppendLine(ModelLink(m) + " | " + MakerLink(m.ManufacturerId));
        string vinLine = string.IsNullOrEmpty(c.Vin)
            ? $"Vehicle record {c.Id}"
            : $"VIN {Escape(c.Vin)} ({DealershipTycoon.Sim.Inventory.VinGenerator.FormatLabel(c.Vin, c.Year)})";
        b.AppendLine(vinLine);
        var sheet = DealershipTycoon.Sim.Inventory.WindowSheetBuilder.Build(sim, c);
        string stickerSummary = sheet.OriginalSticker.State switch
        {
            DealershipTycoon.Sim.Inventory.OriginalStickerState.Pristine => $"Preserved original ({Money(sheet.OriginalSticker.TotalOriginalMsrp)} MSRP)",
            DealershipTycoon.Sim.Inventory.OriginalStickerState.Weathered => $"Weathered glovebox copy ({Money(sheet.OriginalSticker.TotalOriginalMsrp)} MSRP)",
            _ => "Missing — " + sheet.OriginalSticker.MissingReason,
        };
        List<string[]> details =
        [
            ["VIN", string.IsNullOrEmpty(c.Vin) ? "—" : Escape(c.Vin)],
            ["Model year", c.Year.ToString()],
            ["Odometer", Miles(c.DisplayedMileage)],
            ["Title status", Escape(c.TitleBrand)],
            ["Original sticker", Escape(stickerSummary)],
            ["Location", Escape(new WikiDatabase(sim).VehicleLocation(c))],
            ["Guide price", Money(sim.Guide.Retail(c))],
        ];
        if (sim.Cars.ContainsKey(c.Id))
        {
            details.Add(["Asking price", Money(c.StickerPrice)]);
            details.Add(["Total invested", Money(c.TotalInvested)]);
            details.Add(["Days in stock", c.DaysInStock(sim.Today).ToString()]);
        }
        else if (sim.State.Auction.Lots.FirstOrDefault(l => l.CarId == c.Id) is { Status: DealershipTycoon.Sim.Inventory.LotStatus.Lost } lot)
            details.Add(["Recorded auction price", Money(lot.SoldFor)]);
        b.Append(Heading("Vehicle details"));
        b.Append(Table(["Detail", "Value"], details));
        b.Append(Heading("What your dealership knows"));
        var defects = c.KnownDefects.Select(d => sim.Content.Defects.TryGet(d.DefectId, out var def) ? def.Name : d.DefectId);
        b.AppendLine(Escape(string.Join(", ", defects.DefaultIfEmpty("No known problems recorded; this does not rule out hidden problems."))));
        foreach (string symptom in c.ObservedSymptoms)
            b.AppendLine(Escape(sim.Content.Symptoms.TryGet(symptom, out var known) ? known.Name : symptom) + " (noticed; cause unknown)");
        if (c.ModelYearSpecId.Length > 0 && Catalog.FindSpec(c.ModelYearSpecId) is { } carSpec)
            b.AppendLine($"{Escape(TrimLabel(carSpec))} trim. Factory equipment: {Escape(EquipmentText(carSpec))}");
        if (c.ModelYearSpecId.Length > 0) b.AppendLine(Link("spec:" + c.ModelYearSpecId, "Factory specifications for this model year"));

        b.Append(Heading("Ownership & title history"));
        if (c.TitleHistory.Count == 0)
        {
            b.AppendLine(c.IsFactoryNew ? "Direct from manufacturer; no prior private owners." : "No ownership transfers recorded.");
        }
        else
        {
            b.Append(Table(["Owner", "Background", "Years", "Miles driven", "End odo", "Event & incidents", "Amount"],
                c.TitleHistory.Select(t =>
                {
                    string incident = !string.IsNullOrEmpty(t.IncidentSummary) ? Escape(t.IncidentSummary) : Escape(t.Event);
                    string badge = t.TitleStatus != "Clean" ? $"[color=#E8A33D]{Escape(t.TitleStatus)}[/color] — " : "";
                    string eventCell = !string.IsNullOrEmpty(t.IncidentSummary) && t.Event != "Original buyer" && t.Event != "Prior private owner"
                        ? $"{Escape(t.Event)}: {badge}{incident}"
                        : $"{badge}{incident}";
                    return new[]
                    {
                        t.PersonId > 0 && sim.State.PeopleRegistry.ContainsKey(t.PersonId)
                            ? Link("person:" + t.PersonId, t.OwnerName)
                            : Escape(t.OwnerName),
                        Escape(t.RoleNote),
                        t.ToYear is { } to ? $"{t.FromYear}–{to}" : $"{t.FromYear}–present",
                        t.MilesDriven > 0 ? "+" + Miles(t.MilesDriven) : "—",
                        t.OdometerAtEnd > 0 ? Miles(t.OdometerAtEnd) : "—",
                        eventCell,
                        t.Price > 0 ? Money(t.Price) : "—",
                    };
                })));
        }

        return b.ToString();
    }

    private string Staff(string id)
    {
        if (!int.TryParse(id, out int staffId)) return Missing();
        var p = sim.Staff.Concat(sim.State.Candidates).FirstOrDefault(p => p.Id == staffId);
        if (p is null) return Missing();
        bool hired = sim.Staff.Any(s => s.Id == p.Id);
        bool exact = hired || p.Interviewed;
        var b = new StringBuilder(Title(p.Name));
        List<string[]> profile =
        [
            ["Role", Escape(sim.Content.Roles.Get(p.Role).Name)],
            ["Pay per open day", Money(p.DailyWage)],
            ["Experience", $"{p.ExperienceYears} year{(p.ExperienceYears == 1 ? "" : "s")}"],
            ["Overall skill", exact ? $"{p.SkillScore} / 100" : $"~{p.ResumeEstimateLow}–{p.ResumeEstimateHigh} / 100 (not interviewed)"],
        ];
        if (exact)
        {
            if (p.Role == "salesperson") profile.Add(["Sales skills", $"Selling {p.SellingSkill}/100, Negotiation {p.NegotiationSkill}/100"]);
            else if (p.Role == "recon_tech") profile.Add(["Shop skills", $"Diagnostics {p.DiagnosticsSkill}/100, Repairs {p.RepairSkill}/100"]);
            else profile.Add(["Lot skill", $"Driving & handling {p.DrivingSkill}/100"]);
        }
        profile.Add(["Specialty", p.Specialty.ToString()]);
        if (hired)
        {
            profile.Add(["Hired", sim.Calendar.DateOf(p.HiredDay).FormatMonthYear()]);
            if (p.Role == "salesperson")
            {
                profile.Add(["Cars sold", p.CarsSold.ToString()]);
                profile.Add(["Sales profit", Money(p.GrossProfit)]);
            }
            else if (p.Role == "recon_tech")
                profile.Add(["Cars repaired", p.CarsRepaired.ToString()]);
            else
                profile.Add(["Cars moved", p.CarsMoved.ToString()]);
        }
        else profile.Add(["Status", p.Interviewed ? "Interviewed · available to hire" : "Available to hire"]);
        b.Append(Table(["Profile", "Details"], profile));
        if (sim.State.PeopleRegistry.TryGetValue(p.Id, out var bio))
        {
            b.Append(Heading("Personal background"));
            b.Append(Table(["Detail", "Value"],
            [
                ["Age", $"{bio.Age(Year)} (born {bio.BirthYear})"],
                ["Hometown", Escape(bio.Hometown)],
                ["Annual wage income", Money(bio.AnnualIncome)],
                ["Personal credit score", $"{bio.CreditScore} / 850"],
            ]));
            b.AppendLine(Link("person:" + bio.Id, "Open full person dossier & car history"));
        }

        b.Append(Heading("Personality"));
        var visibleTraits = exact ? p.Traits : p.Traits.Take(1);
        foreach (string trait in visibleTraits)
            if (sim.Content.Traits.TryGet(trait, out var t))
                b.AppendLine($"{Escape(t.Name)}: {Escape(t.Description)}");
        if (!exact && p.Traits.Count > 1)
            b.AppendLine($"+ {p.Traits.Count - 1} hidden trait{(p.Traits.Count > 2 ? "s" : "")} (interview in Staff to uncover).");
        return b.ToString();
    }

    private string Person(string id)
    {
        if (!int.TryParse(id, out int personId) || !sim.State.PeopleRegistry.TryGetValue(personId, out var bio))
        {
            return Missing();
        }

        var b = new StringBuilder(Title(bio.Name));
        b.AppendLine($"{Escape(WikiDatabase.RoleLabel(bio.Role))} · {Escape(bio.Occupation)} · {Escape(bio.Hometown)}");

        b.Append(Heading("Personal profile"));
        List<string[]> profileRows =
        [
            ["Age", $"{bio.Age(Year)} years old (born {bio.BirthYear})"],
            ["Occupation", Escape(bio.Occupation)],
            ["Hometown", Escape(bio.Hometown)],
            ["Annual income", Money(bio.AnnualIncome)],
            ["Credit score", $"{bio.CreditScore} / 850 ({DealershipTycoon.Sim.Systems.BankLoans.CreditRating(bio.CreditScore)})"],
        ];
        if (sim.City.FindCitizenByProfile(bio.Id) is { } citizen)
        {
            string districtName = sim.City.FindDistrict(citizen.DistrictId)?.Name ?? citizen.DistrictId;
            string carDesc = citizen.VehicleStatus == DealershipTycoon.Sim.City.CitizenVehicleStatus.NoCar
                ? "No vehicle"
                : $"{citizen.VehicleStatus} ({citizen.VehicleYear} · {Miles(citizen.VehicleMileage)} · {citizen.VehicleCondition}% cond)";
            profileRows.Add(["City district", Escape(districtName)]);
            profileRows.Add(["Daily commute", $"{citizen.CommuteMilesPerDay:0.0} mi / day"]);
            profileRows.Add(["Household vehicle", Escape(carDesc)]);
            profileRows.Add(["Dealership sentiment", $"{citizen.DealershipSentiment * 100:+0;-0;0} / 100"]);
        }
        b.Append(Table(["Attribute", "Details"], profileRows));

        if (sim.Staff.Concat(sim.State.Candidates).Any(s => s.Id == bio.Id))
        {
            b.AppendLine(Link("staff:" + bio.Id, "View employee / applicant record"));
        }

        if (!string.IsNullOrEmpty(bio.RivalDealerId) && sim.State.RivalDealers.FirstOrDefault(d => d.Id == bio.RivalDealerId) is { } rival)
        {
            b.AppendLine("Dealership: " + Link("rival:" + rival.Id, rival.Name));
        }

        b.Append(Heading("Vehicle ownership & dealership transactions"));
        if (bio.OwnershipHistory.Count == 0)
        {
            b.AppendLine("No vehicle purchases or trade-ins recorded at your dealership yet.");
        }
        else
        {
            b.Append(Table(["Vehicle", "Date", "Transaction", "Status / ended", "Price"],
                bio.OwnershipHistory.Select(h => new[]
                {
                    PublicCar(h.CarId.ToString()) is not null
                        ? Link("car:" + h.CarId, h.CarDescription)
                        : !string.IsNullOrEmpty(h.ModelId) && Catalog.FindModel(h.ModelId) is not null
                            ? Link("model:" + h.ModelId, h.CarDescription)
                            : Escape(h.CarDescription),
                    sim.Calendar.DateOf(h.AcquiredDay).FormatMonthYear(),
                    Escape(h.How),
                    h.DisposedDay is { } end ? sim.Calendar.DateOf(end).FormatMonthYear() : "Active / current",
                    Money(h.Price),
                })));
        }

        var borrowerLoans = sim.Loans.Where(l => l.BuyerPersonId == bio.Id).ToList();
        if (borrowerLoans.Count > 0)
        {
            b.Append(Heading("Store loans"));
            b.Append(Table(["Vehicle", "Financed", "Payments", "Status"],
                borrowerLoans.Select(l => new[]
                {
                    Escape(l.CarDescription),
                    Money(l.Financed),
                    $"{l.PaymentsMade} of {l.PaymentsDue}",
                    l.Status switch
                    {
                        DealershipTycoon.Sim.Economy.LoanStatus.PaidOff => "Paid off",
                        DealershipTycoon.Sim.Economy.LoanStatus.Repossessed => "Repossessed",
                        DealershipTycoon.Sim.Economy.LoanStatus.Lost => "Car not found",
                        DealershipTycoon.Sim.Economy.LoanStatus.Towing => "Being towed",
                        _ => l.PaymentsMissed > 0 ? $"Missed {l.PaymentsMissed}" : "Paying",
                    },
                })));
        }

        b.AppendLine("\n" + Link("db:People", "Back to People directory"));
        return b.ToString();
    }

    private string Part(string id)
    {
        if (!sim.Content.PartCategories.TryGet(id, out var def)) return Missing();
        var s = sim.PartsMarket.FindCategory(id);
        return Title(def.Name) + $"Stock unit price: {Money((long)Math.Round(def.StockUnitCost * (s?.PriceIndex ?? 1)))}.\nOrder wait: {s?.LeadDays ?? def.BaseLeadDays} days. In stock: {sim.PartsMarket.StockCount(id)}.\n"
            + "Stocked parts are used automatically during repairs and avoid the order wait.\n"
            + (s?.ActiveShockHeadline is { } shock ? $"Supply shortage: {Escape(shock)}. About {Math.Max(1, s.ShockEndsDay - sim.Today)} days remaining.\n" : "Supply is normal.\n")
            + Heading("Supply history") + Link("db:WorldLog:" + Uri.EscapeDataString(def.Name), "Search the world log for this part category");
    }

    private string Market(string id)
    {
        if (!sim.Content.Segments.TryGet(id, out var def)) return Missing();
        var s = sim.Market.FindSegment(id);
        return Title(def.Name + " buyers") + $"{Escape(def.Wants)}\nDealers pay{(s?.WholesaleIndex ?? 1):0.00} times normal. Price guide {(s?.PublishedBookIndex ?? 1):0.00} times normal.\n"
            + $"{Escape(s?.DriverSummary ?? "Balanced demand")}\n"
            + Heading("Published guide history") + "Oldest to newest: " + string.Join(" -> ", s?.MonthlyBookHistory.Select(v => v.ToString("0.00")) ?? [])
            + "\n1.00 is normal; 1.10 means 10% higher. Individual car age and known condition still affect actual prices.\n"
            + Link("db:WorldLog", "Open market and world history");
    }

    private string Issue(string id)
    {
        var q = Catalog.FindQuirk(id);
        if (q is null || !(Catalog.IsKnownIssue(id) || Published.Any(n => n.QuirkId == id))) return Missing();
        var b = new StringBuilder(Title(q.Name));
        b.Append(Problems([q]));
        b.Append(Heading("Affected models and years"));
        foreach (var group in Catalog.ModelYearSpecs.Where(s => s.Year <= Year && Catalog.QuirksForSpec(s).Any(x => x.Id == id)).GroupBy(s => s.ModelId))
            b.AppendLine(ModelLink(Catalog.FindModel(group.Key)!) + $" - {group.Min(s => s.Year)} to {group.Max(s => s.Year)}");
        return b.ToString();
    }

    private string Log(string id)
    {
        var e = new WikiDatabase(sim).Timeline().FirstOrDefault(e => e.Id == id);
        if (e is null) return Missing();
        var date = sim.Calendar.DateOf(e.Day);
        var b = new StringBuilder(Title(e.Headline));
        b.AppendLine($"{(e.YearOnly ? date.Year.ToString() : date.FormatMonthYear() + ", day " + date.DayOfMonth)} | {Escape(e.Category)}\n{Escape(e.Detail)}");
        if (e.ModelId.Length > 0 && Catalog.FindModel(e.ModelId) is { } model) b.AppendLine(ModelLink(model));
        if (e.MakerId.Length > 0) b.AppendLine(MakerLink(e.MakerId));
        if (e.RivalId.Length > 0) b.AppendLine(Link("rival:" + e.RivalId, sim.State.RivalDealers.First(d => d.Id == e.RivalId).Name));
        if (e.RelatedAddress.Length > 0) b.AppendLine(Link(e.RelatedAddress, "Open related page"));
        b.AppendLine("\n" + Link("db:WorldLog", "Back to the world log"));
        return b.ToString();
    }
}
