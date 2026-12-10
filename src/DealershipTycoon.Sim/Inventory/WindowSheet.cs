using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Inventory;

/// <summary>Survival condition of a vehicle's original new-car Monroney factory window sticker.</summary>
public enum OriginalStickerState
{
    Pristine = 0,
    Weathered = 1,
    Missing = 2,
}

/// <summary>Single line-item option on a Monroney window sticker.</summary>
public sealed record WindowSheetOption(string Name, long Price);

/// <summary>Reconstructed original factory purchase sticker (Monroney label) for an individual car.</summary>
public sealed record OriginalWindowSticker(
    OriginalStickerState State,
    string MissingReason,
    int ModelYear,
    string ManufacturerName,
    string ModelAndTrim,
    string BodyStyle,
    string Origin,
    string Vin,
    string PaintName,
    string PaintHex,
    string InteriorTrim,
    string AssemblyNote,
    string EngineSummary,
    string TransmissionSummary,
    string DrivetrainSummary,
    int CurbWeightLbs,
    double ZeroToSixtySec,
    int CityMpg,
    int HighwayMpg,
    int CombinedMpg,
    IReadOnlyList<string> StandardEquipment,
    long BaseMsrp,
    IReadOnlyList<WindowSheetOption> OptionalEquipment,
    long DestinationCharge,
    long TotalOriginalMsrp);

/// <summary>Current lot sales window sheet (with 1985 FTC Buyers Guide disclosure) plus attached original sticker.</summary>
public sealed record DealershipSalesSheet(
    string DealershipName,
    string StockNumber,
    bool IsOwnedByStore,
    bool IsForSale,
    bool IsFactoryNew,
    bool IsServiceVehicle,
    long AskingPrice,
    long GuideRetail,
    int ModelYear,
    string VehicleTitle,
    string TrimName,
    string BodyStyle,
    string Vin,
    string PaintName,
    string PaintHex,
    int DisplayedMileage,
    bool HasFiveDigitOdometer,
    string TitleBrand,
    int PriorOwnerCount,
    string EngineSummary,
    string TransmissionSummary,
    string DrivetrainSummary,
    int CityMpg,
    int HighwayMpg,
    int CombinedMpg,
    IReadOnlyList<string> Highlights,
    BuyersGuide BuyersGuide,
    bool DiscloseProblems,
    IReadOnlyList<string> DisclosedIssues,
    bool HasUndisclosedKnownIssues,
    OriginalWindowSticker OriginalSticker);

/// <summary>
/// Deterministically builds dealership lot window sales sheets and original factory purchase window stickers
/// from live simulation state and world catalog data without consuming simulation RNG.
/// </summary>
public static class WindowSheetBuilder
{
    private static readonly string[] DomesticPlants =
    [
        "Detroit Final Assembly, MI",
        "Lorain Assembly Plant, OH",
        "Flint Assembly, MI",
        "Lansing Car Assembly, MI",
        "Fremont Assembly, CA",
    ];

    private static readonly string[] EuroPlants =
    [
        "Bremen Works, West Germany",
        "Stuttgart-Sindelfingen, West Germany",
        "Gothenburg Assembly, Sweden",
        "Lyons-Vénissieux Works, France",
    ];

    private static readonly string[] JapanPlants =
    [
        "Takaoka Plant, Aichi, Japan",
        "Oppama Assembly, Kanagawa, Japan",
        "Hiroshima Ujina Works, Japan",
        "Suzuka Assembly, Mie, Japan",
    ];

    public static DealershipSalesSheet Build(Simulation sim, Car car)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(car);

        uint hash = StableHash(car);
        string dealershipName = sim.Content.Scenarios.TryGet(sim.State.ScenarioId, out var sc) && !string.IsNullOrWhiteSpace(sc.Name)
            ? sc.Name
            : "Used & New Motor Co.";
        string stockNo = $"DT-{car.Year % 100:00}-{car.Id:D4}";
        bool isOwned = sim.Cars.ContainsKey(car.Id);
        bool isForSale = isOwned && sim.IsForSale(car);

        var modelInfo = sim.GetModelInfo(car.ModelId);
        string bodyName = sim.Content.BodyTypes.TryGet(modelInfo.BodyType, out var bodyDef)
            ? bodyDef.Name
            : modelInfo.BodyType;
        string paintName = sim.Content.PaintColors.TryGet(car.PaintId, out var paintDef)
            ? paintDef.Name
            : car.PaintId;
        string paintHex = paintDef?.Hex ?? "#8793A0";

        var spec = !string.IsNullOrEmpty(car.ModelYearSpecId) ? sim.State.Catalog.FindSpec(car.ModelYearSpecId) : null;
        var model = sim.State.Catalog.FindModel(car.ModelId);
        var maker = model is not null ? sim.State.Catalog.FindManufacturer(model.ManufacturerId) : null;
        var engine = spec is not null ? sim.State.Catalog.FindEngine(spec.EngineId) : null;
        var trans = spec is not null ? sim.State.Catalog.FindTransmission(spec.TransmissionId) : null;
        var chassis = spec is not null ? sim.State.Catalog.FindChassis(spec.ChassisId) : null;

        string makerName = maker?.Name
            ?? (sim.Content.CarModels.TryGet(car.ModelId, out var fixedModel) && sim.Content.Brands.TryGet(fixedModel.BrandId, out var brand)
                ? brand.Name
                : "Independent");
        string trimName = spec is not null && !string.IsNullOrWhiteSpace(spec.TrimName) ? spec.TrimName : "Base";
        string modelAndTrim = spec is not null && !string.IsNullOrWhiteSpace(spec.TrimName)
            ? $"{model?.Name ?? modelInfo.Name} {spec.TrimName}"
            : model?.Name ?? modelInfo.Name;
        string origin = maker?.Origin ?? "Domestic";

        string engineSummary = engine is not null
            ? $"{engine.DisplacementL:0.0}L {FormatLayout(engine.Layout)} ({engine.Horsepower} hp, {FormatFuel(engine.FuelDelivery)})"
            : modelInfo.BodyType is "truck" or "utility" or "offroad" ? "4.1L Inline-6 / OHV" : "2.0L Overhead Cam I4";
        string transSummary = trans is not null
            ? $"{trans.Gears}-Speed {FormatTransmission(trans.Kind)}"
            : "4-Speed Manual / Auto";
        string driveSummary = chassis is not null
            ? FormatDrive(chassis.Drivetrain)
            : modelInfo.BodyType == "offroad" ? "Four-Wheel Drive" : "Rear-Wheel Drive";

        int curbWeight = spec?.CurbWeightLbs ?? (modelInfo.BodyType == "truck" ? 3_850 : 2_650);
        double zeroToSixty = spec?.ZeroToSixtySec ?? 12.4;
        double combinedRaw = spec?.CombinedMpg ?? (modelInfo.BodyType == "commuter" ? 27.0 : modelInfo.BodyType == "truck" ? 16.0 : 21.0);
        int combinedMpg = Math.Max(8, (int)Math.Round(combinedRaw));
        int cityMpg = Math.Max(6, (int)Math.Round(combinedRaw * 0.86));
        int hwyMpg = Math.Max(cityMpg + 2, (int)Math.Round(combinedRaw * 1.18));

        var equipNames = ResolveEquipmentNames(sim, spec);
        var (baseMsrp, options, destCharge, totalMsrp) = BuildOriginalPricing(sim, spec, modelInfo.BodyType, origin, equipNames, hash);

        var (stickerState, missingReason) = ResolveOriginalStickerState(sim, car, hash);
        string interiorTrim = ResolveInteriorTrim(spec, paintName, hash);
        string assemblyNote = ResolveAssemblyPlant(origin, hash);

        var stdEquipment = new List<string>();
        if (equipNames.Count == 0)
        {
            stdEquipment.Add("AM/FM Stereo Radio");
            stdEquipment.Add("Front & Rear Steel Bumpers");
            stdEquipment.Add("Tinted Safety Glass");
        }
        else
        {
            foreach (string eq in equipNames.Take(5)) stdEquipment.Add(eq);
        }

        string vinDisplay = string.IsNullOrWhiteSpace(car.Vin) ? $"LOT-{car.Year}-{car.Id:D6}" : car.Vin;
        var originalSticker = new OriginalWindowSticker(
            State: stickerState,
            MissingReason: missingReason,
            ModelYear: car.Year,
            ManufacturerName: makerName,
            ModelAndTrim: modelAndTrim,
            BodyStyle: bodyName,
            Origin: origin,
            Vin: vinDisplay,
            PaintName: paintName,
            PaintHex: paintHex,
            InteriorTrim: interiorTrim,
            AssemblyNote: assemblyNote,
            EngineSummary: engineSummary,
            TransmissionSummary: transSummary,
            DrivetrainSummary: driveSummary,
            CurbWeightLbs: curbWeight,
            ZeroToSixtySec: zeroToSixty,
            CityMpg: cityMpg,
            HighwayMpg: hwyMpg,
            CombinedMpg: combinedMpg,
            StandardEquipment: stdEquipment,
            BaseMsrp: baseMsrp,
            OptionalEquipment: options,
            DestinationCharge: destCharge,
            TotalOriginalMsrp: totalMsrp);

        // Lot highlights
        var highlights = new List<string>();
        if (car.IsFactoryNew)
        {
            highlights.Add("Factory-new zero-mile vehicle");
            highlights.Add("Full manufacturer new-car warranty");
        }
        else if (car.IsServiceVehicle)
        {
            highlights.Add("Dealership recovery & service vehicle");
        }
        else
        {
            if (car.ReconInspected) highlights.Add("Shop inspected & serviced");
            if (car.TitleHistory.Count(e => e.Event is "Original buyer" or "Prior private owner") == 1 && car.TitleBrand == "Clean")
                highlights.Add("Documented single previous owner");
            else if (car.TitleBrand == "Clean")
                highlights.Add("Clean vehicle title");
        }
        foreach (string eq in equipNames.Take(4))
        {
            highlights.Add(eq);
        }

        // Disclosed issues synced cleanly with Store disclosure state
        var knownDefectNames = car.KnownDefects
            .Select(d => sim.Content.Defects.TryGet(d.DefectId, out var def) ? def.Name : d.DefectId)
            .ToList();
        var disclosedIssues = new List<string>();
        if (car.DiscloseProblems)
        {
            disclosedIssues.AddRange(knownDefectNames);
            foreach (string symId in car.ObservedSymptoms)
            {
                string symName = sim.Content.Symptoms.TryGet(symId, out var sym) ? sym.Name : symId;
                disclosedIssues.Add($"{symName} (symptom noted)");
            }
        }
        bool hasUndisclosedKnown = !car.DiscloseProblems && knownDefectNames.Count > 0;

        int priorOwners = car.TitleHistory.Count > 0
            ? car.TitleHistory.Count(e => e.Event is "Original buyer" or "Prior private owner" or "Trade-in to dealer")
            : car.OwnerHistory.Count;

        return new DealershipSalesSheet(
            DealershipName: dealershipName,
            StockNumber: stockNo,
            IsOwnedByStore: isOwned,
            IsForSale: isForSale,
            IsFactoryNew: car.IsFactoryNew,
            IsServiceVehicle: car.IsServiceVehicle,
            AskingPrice: car.StickerPrice,
            GuideRetail: sim.Guide.Retail(car),
            ModelYear: car.Year,
            VehicleTitle: sim.Describe(car),
            TrimName: trimName,
            BodyStyle: bodyName,
            Vin: vinDisplay,
            PaintName: paintName,
            PaintHex: paintHex,
            DisplayedMileage: car.DisplayedMileage,
            HasFiveDigitOdometer: car.HasFiveDigitOdometer,
            TitleBrand: car.TitleBrand,
            PriorOwnerCount: priorOwners,
            EngineSummary: engineSummary,
            TransmissionSummary: transSummary,
            DrivetrainSummary: driveSummary,
            CityMpg: cityMpg,
            HighwayMpg: hwyMpg,
            CombinedMpg: combinedMpg,
            Highlights: highlights,
            BuyersGuide: car.BuyersGuide,
            DiscloseProblems: car.DiscloseProblems,
            DisclosedIssues: disclosedIssues,
            HasUndisclosedKnownIssues: hasUndisclosedKnown,
            OriginalSticker: originalSticker);
    }

    private static (OriginalStickerState State, string Reason) ResolveOriginalStickerState(Simulation sim, Car car, uint hash)
    {
        if (car.IsFactoryNew)
        {
            return (OriginalStickerState.Pristine, string.Empty);
        }

        if (car.IsServiceVehicle)
        {
            return (OriginalStickerState.Missing, "Commercial dealership recovery rig — no retail new-car window sticker on file.");
        }

        int currentYear = sim.Clock.CurrentDate.Year;
        int age = Math.Max(0, currentYear - car.Year);
        int owners = Math.Max(1, car.TitleHistory.Count > 0 ? car.TitleHistory.Count : car.OwnerHistory.Count);

        if (car.TitleBrand != "Clean")
        {
            return (OriginalStickerState.Missing,
                $"Original factory window sticker missing — vehicle carries a {car.TitleBrand} title after prior damage/loss history.");
        }

        if (car.Condition < 35)
        {
            return (OriginalStickerState.Missing,
                $"Original factory window sticker missing — lost over {age} year{(age == 1 ? "" : "s")} of heavy wear and weathering.");
        }

        if (car.ActualMileage >= 160_000 && car.Condition < 50)
        {
            return (OriginalStickerState.Missing,
                $"Original factory window sticker did not survive decades of use across {owners} owner{(owners == 1 ? "" : "s")} ({car.DisplayedMileage:N0} mi shown).");
        }

        // Compute deterministic survival probability cleanly from vehicle history & wear
        double prob = 0.88;
        prob -= Math.Max(0, age - 1) * 0.08;
        prob -= Math.Max(0, owners - 1) * 0.16;
        if (car.ActualMileage > 60_000) prob -= (car.ActualMileage - 60_000) / 140_000.0 * 0.25;
        if (car.Condition < 60) prob -= (60 - car.Condition) * 0.014;
        if (car.HasReportedIncidents) prob -= 0.22;
        prob = Math.Clamp(prob, 0.05, 0.94);

        double roll = (hash % 10_000) / 10_000.0;
        if (roll > prob)
        {
            string cause = owners >= 3
                ? $"changed hands {owners} times across {age} year{(age == 1 ? "" : "s")}"
                : car.HasReportedIncidents
                    ? "was discarded after an earlier repair or insurance claim"
                    : $"was never kept after {age} year{(age == 1 ? "" : "s")} on the road";
            return (OriginalStickerState.Missing,
                $"Original factory window sticker missing — {cause} ({car.DisplayedMileage:N0} mi shown).");
        }

        var state = age <= 1 && car.Condition >= 82 && owners <= 1 && !car.HasReportedIncidents
            ? OriginalStickerState.Pristine
            : OriginalStickerState.Weathered;
        return (state, string.Empty);
    }

    private static (long BaseMsrp, List<WindowSheetOption> Options, long DestCharge, long TotalMsrp) BuildOriginalPricing(
        Simulation sim,
        ModelYearSpec? spec,
        string bodyType,
        string origin,
        IReadOnlyList<string> equipNames,
        uint hash)
    {
        long totalMsrp = spec?.Msrp ?? (bodyType is "premium" or "suv" ? 13_450 : bodyType == "truck" ? 9_850 : 7_695);
        long destCharge = origin.Contains("Japan", StringComparison.OrdinalIgnoreCase) || origin.Contains("Europe", StringComparison.OrdinalIgnoreCase)
            ? 385
            : bodyType is "truck" or "utility" or "offroad" ? 415 : 325;
        if (destCharge >= totalMsrp - 500) destCharge = Math.Max(50, totalMsrp / 20);

        long netTarget = Math.Max(500, totalMsrp - destCharge);
        var options = new List<WindowSheetOption>();

        // Compare against base trim of same model year when available
        long baseRef = netTarget;
        if (spec is not null)
        {
            var baseSpec = sim.State.Catalog.TrimsOf(spec.ModelId, spec.Year).FirstOrDefault(s => s.TrimLevel == 0);
            if (baseSpec is not null && baseSpec.Msrp > destCharge && baseSpec.Msrp < totalMsrp)
            {
                baseRef = baseSpec.Msrp - destCharge;
            }
        }

        long optionBudget = Math.Max(0, netTarget - baseRef);
        if (optionBudget == 0 && netTarget >= 5_500 && equipNames.Count > 0)
        {
            // Even base cars often carried 1–2 dealer/factory option items carved smoothly from MSRP
            optionBudget = MarketGuide.RoundTo(Math.Min(netTarget * 0.08, 650), 25);
        }

        if (optionBudget > 0)
        {
            var optCandidates = new List<string>();
            foreach (string eq in equipNames.Skip(1)) optCandidates.Add(eq);
            if (optCandidates.Count == 0)
            {
                optCandidates.Add((hash & 1) == 0 ? "All-Season Radial Tires" : "Factory Rustproofing & Undercoat");
            }

            int take = Math.Min(3, optCandidates.Count);
            long remaining = optionBudget;
            for (int i = 0; i < take; i++)
            {
                long itemPrice = i == take - 1
                    ? remaining
                    : MarketGuide.RoundTo(remaining / (double)(take - i), 25);
                itemPrice = Math.Clamp(itemPrice, 25, remaining);
                if (itemPrice <= 0) continue;
                options.Add(new WindowSheetOption(optCandidates[i], itemPrice));
                remaining -= itemPrice;
            }
        }

        long optionsSum = options.Sum(o => o.Price);
        long baseMsrp = totalMsrp - destCharge - optionsSum;
        return (baseMsrp, options, destCharge, totalMsrp);
    }

    private static List<string> ResolveEquipmentNames(Simulation sim, ModelYearSpec? spec)
    {
        if (spec is null || spec.Equipment.Count == 0) return [];
        var names = new List<string>(spec.Equipment.Count);
        foreach (string id in spec.Equipment)
        {
            names.Add(sim.Content.Equipment.TryGet(id, out var def) ? def.Name : id.Replace('_', ' '));
        }
        return names;
    }

    private static string ResolveInteriorTrim(ModelYearSpec? spec, string paintName, uint hash)
    {
        string palette = paintName.Contains("Red", StringComparison.OrdinalIgnoreCase)
            ? "Charcoal"
            : paintName.Contains("Blue", StringComparison.OrdinalIgnoreCase)
                ? "Slate Blue"
                : (hash % 3) switch { 0 => "Saddle Tan", 1 => "Charcoal", _ => "Oyster Gray" };
        string material = spec is { TrimLevel: >= 2 }
            ? "Plush Velour Cloth"
            : spec is { SportTrim: true }
                ? "Sport Bolstered Cloth"
                : "Heavy-Duty Vinyl";
        return $"{palette} {material}";
    }

    private static string ResolveAssemblyPlant(string origin, uint hash)
    {
        string[] list = origin.Contains("Japan", StringComparison.OrdinalIgnoreCase) ? JapanPlants
            : origin.Contains("Europe", StringComparison.OrdinalIgnoreCase) || origin.Contains("German", StringComparison.OrdinalIgnoreCase)
                ? EuroPlants
                : DomesticPlants;
        return list[(int)(hash % (uint)list.Length)];
    }

    private static string FormatLayout(CylinderLayout layout) => layout switch
    {
        CylinderLayout.I4 => "Inline-4",
        CylinderLayout.I6 => "Inline-6",
        CylinderLayout.V6 => "V6",
        CylinderLayout.V8 => "V8",
        CylinderLayout.Boxer => "Boxer-4",
        _ => layout.ToString(),
    };

    private static string FormatFuel(FuelDeliveryKind kind) => kind switch
    {
        FuelDeliveryKind.Carb => "Carbureted",
        FuelDeliveryKind.Tbi => "Throttle-Body EFI",
        FuelDeliveryKind.Mpfi => "Multi-Port EFI",
        FuelDeliveryKind.Diesel => "Diesel",
        _ => kind.ToString(),
    };

    private static string FormatTransmission(TransmissionKind kind) => kind switch
    {
        TransmissionKind.Manual => "Manual",
        TransmissionKind.Auto => "Automatic",
        TransmissionKind.OverdriveAuto => "Overdrive Auto",
        _ => kind.ToString(),
    };

    private static string FormatDrive(DrivetrainKind kind) => kind switch
    {
        DrivetrainKind.Fwd => "Front-Wheel Drive",
        DrivetrainKind.Rwd => "Rear-Wheel Drive",
        DrivetrainKind.FourWd => "Four-Wheel Drive",
        _ => kind.ToString(),
    };

    private static uint StableHash(Car car)
    {
        unchecked
        {
            uint h = 2166136261u;
            void Feed(string s)
            {
                foreach (char ch in s)
                {
                    h ^= ch;
                    h *= 16777619u;
                }
            }
            Feed(car.Vin);
            Feed(car.ModelId);
            h ^= (uint)car.Id;
            h *= 16777619u;
            h ^= (uint)car.Year;
            h *= 16777619u;
            return h;
        }
    }
}
