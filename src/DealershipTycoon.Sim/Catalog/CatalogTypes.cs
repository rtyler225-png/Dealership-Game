using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Catalog;

public enum CylinderLayout
{
    I4,
    I6,
    V6,
    V8,
    Boxer,
}

public enum EngineMaterial
{
    CastIron,
    Aluminum,
}

public enum ValvetrainKind
{
    Ohv,
    Sohc,
    Dohc,
}

public enum TimingDriveKind
{
    Gear,
    Chain,
    Belt,
}

public enum AspirationKind
{
    Na,
    Turbo,
}

public enum FuelDeliveryKind
{
    Carb,
    Tbi,
    Mpfi,
    Diesel,
}

public enum TransmissionKind
{
    Manual,
    Auto,
    OverdriveAuto,
}

public enum DrivetrainKind
{
    Fwd,
    Rwd,
    FourWd,
}

public enum QuirkSeverity
{
    Minor,
    Moderate,
    Major,
}

public enum QuirkScope
{
    Engine,
    Transmission,
    Chassis,
}

public enum IssueDiscoverySource
{
    ShopExperience,
    TradeBulletin,
}

public sealed class Manufacturer
{
    private readonly List<string> _segmentFocus;

    public Manufacturer(
        string id,
        string name,
        string nationId,
        string origin,
        int foundedYear,
        int? defunctYear,
        double engineeringBudget,
        double costCuttingBias,
        double innovation,
        double reputation,
        IEnumerable<string> segmentFocus,
        string? displayName = null)
    {
        Id = id;
        CatalogName = name;
        Name = displayName ?? name;
        NationId = nationId;
        Origin = origin;
        FoundedYear = foundedYear;
        DefunctYear = defunctYear;
        EngineeringBudget = engineeringBudget;
        CostCuttingBias = costCuttingBias;
        Innovation = innovation;
        Reputation = reputation;
        _segmentFocus = segmentFocus.ToList();
    }

    public string Id { get; }
    public string Name { get; }
    internal string CatalogName { get; }
    public string NationId { get; }
    public string Origin { get; }
    public int FoundedYear { get; }
    public int? DefunctYear { get; internal set; }
    public bool IsOrphan => DefunctYear is not null;
    public double EngineeringBudget { get; internal set; }
    public double CostCuttingBias { get; internal set; }
    public double Innovation { get; internal set; }
    public double Reputation { get; internal set; }
    public IReadOnlyList<string> SegmentFocus => _segmentFocus;
}

public sealed class EngineFamily
{
    public EngineFamily(
        string id,
        string manufacturerId,
        string name,
        int firstYear,
        int lastYear,
        double displacementL,
        CylinderLayout layout,
        EngineMaterial blockMaterial,
        EngineMaterial headMaterial,
        ValvetrainKind valvetrain,
        bool isInterference,
        TimingDriveKind timingDrive,
        AspirationKind aspiration,
        FuelDeliveryKind fuelDelivery,
        double compressionRatio,
        int redlineRpm,
        int horsepower,
        int peakTorqueLbFt,
        double reliabilityBase,
        int slotIndex = 0)
    {
        Id = id;
        ManufacturerId = manufacturerId;
        Name = name;
        FirstYear = firstYear;
        LastYear = lastYear;
        DisplacementL = displacementL;
        Layout = layout;
        BlockMaterial = blockMaterial;
        HeadMaterial = headMaterial;
        Valvetrain = valvetrain;
        IsInterference = isInterference;
        TimingDrive = timingDrive;
        Aspiration = aspiration;
        FuelDelivery = fuelDelivery;
        CompressionRatio = compressionRatio;
        RedlineRpm = redlineRpm;
        Horsepower = horsepower;
        PeakTorqueLbFt = peakTorqueLbFt;
        ReliabilityBase = reliabilityBase;
        SlotIndex = slotIndex;
    }

    public string Id { get; }
    public string ManufacturerId { get; }
    public string Name { get; }
    public int FirstYear { get; }
    public int LastYear { get; internal set; }
    public double DisplacementL { get; }
    public CylinderLayout Layout { get; }
    public EngineMaterial BlockMaterial { get; }
    public EngineMaterial HeadMaterial { get; }
    public ValvetrainKind Valvetrain { get; }
    public bool IsInterference { get; }
    public TimingDriveKind TimingDrive { get; }
    public AspirationKind Aspiration { get; }
    public FuelDeliveryKind FuelDelivery { get; }
    public double CompressionRatio { get; }
    public int RedlineRpm { get; }
    public int Horsepower { get; }
    public int PeakTorqueLbFt { get; }
    public double ReliabilityBase { get; internal set; }
    public int SlotIndex { get; }
}

public sealed class TransmissionFamily
{
    public TransmissionFamily(
        string id,
        string manufacturerId,
        string name,
        int firstYear,
        int lastYear,
        TransmissionKind kind,
        int gears,
        int torqueCapacityLbFt,
        bool hasExternalCooler,
        double reliabilityBase,
        int slotIndex = 0)
    {
        Id = id;
        ManufacturerId = manufacturerId;
        Name = name;
        FirstYear = firstYear;
        LastYear = lastYear;
        Kind = kind;
        Gears = gears;
        TorqueCapacityLbFt = torqueCapacityLbFt;
        HasExternalCooler = hasExternalCooler;
        ReliabilityBase = reliabilityBase;
        SlotIndex = slotIndex;
    }

    public string Id { get; }
    public string ManufacturerId { get; }
    public string Name { get; }
    public int FirstYear { get; }
    public int LastYear { get; internal set; }
    public TransmissionKind Kind { get; }
    public int Gears { get; }
    public int TorqueCapacityLbFt { get; }
    public bool HasExternalCooler { get; }
    public double ReliabilityBase { get; internal set; }
    public int SlotIndex { get; }
}

public sealed class ChassisPlatform
{
    public ChassisPlatform(
        string id,
        string manufacturerId,
        string name,
        string bodyType,
        int firstYear,
        int lastYear,
        DrivetrainKind drivetrain,
        double lengthM,
        double widthM,
        int baseCurbWeightLbs,
        int brakeCapacityLbs,
        double coolingCapacityKw,
        double rustproofingRating,
        double complexityRating)
    {
        Id = id;
        ManufacturerId = manufacturerId;
        Name = name;
        BodyType = bodyType;
        FirstYear = firstYear;
        LastYear = lastYear;
        Drivetrain = drivetrain;
        LengthM = lengthM;
        WidthM = widthM;
        BaseCurbWeightLbs = baseCurbWeightLbs;
        BrakeCapacityLbs = brakeCapacityLbs;
        CoolingCapacityKw = coolingCapacityKw;
        RustproofingRating = rustproofingRating;
        ComplexityRating = complexityRating;
    }

    public string Id { get; }
    public string ManufacturerId { get; }
    public string Name { get; internal set; }
    public string BodyType { get; }
    public int FirstYear { get; }
    public int LastYear { get; internal set; }
    public DrivetrainKind Drivetrain { get; }
    public double LengthM { get; }
    public double WidthM { get; }
    public int BaseCurbWeightLbs { get; }
    public int BrakeCapacityLbs { get; }
    public double CoolingCapacityKw { get; }
    public double RustproofingRating { get; internal set; }
    public double ComplexityRating { get; }
}

public sealed class VehicleModel
{
    public VehicleModel(
        string id,
        string manufacturerId,
        string chassisId,
        string name,
        string bodyType,
        int firstYear,
        int lastYear,
        double lengthM,
        double widthM,
        double popularity,
        string? displayName = null)
    {
        Id = id;
        ManufacturerId = manufacturerId;
        ChassisId = chassisId;
        CatalogName = name;
        BaseCatalogName = WorldCatalogGenerator.StripGenerationSuffix(name);
        Name = displayName ?? BaseCatalogName;
        BodyType = bodyType;
        FirstYear = firstYear;
        LastYear = lastYear;
        LengthM = lengthM;
        WidthM = widthM;
        Popularity = popularity;
    }

    public string Id { get; }
    public string ManufacturerId { get; }
    public string ChassisId { get; }
    /// <summary>Legacy unique name used by the seeded generator and saved IDs.</summary>
    public string CatalogName { get; }
    internal string BaseCatalogName { get; }
    public string Name { get; }
    public int Generation { get; internal set; } = 1;
    public string ChassisCode { get; internal set; } = "";
    public string BodyType { get; }
    public int FirstYear { get; }
    public int LastYear { get; internal set; }
    public double LengthM { get; }
    public double WidthM { get; }
    public double Popularity { get; internal set; }
}

public sealed class ModelYearSpec
{
    public ModelYearSpec(
        string id,
        string modelId,
        string manufacturerId,
        string engineId,
        string transmissionId,
        string chassisId,
        string trimName,
        int year,
        int curbWeightLbs,
        int horsepower,
        int peakTorqueLbFt,
        double zeroToSixtySec,
        double combinedMpg,
        int msrp,
        int annualSalesVolume,
        string marketSegmentId = "",
        int trimLevel = 0,
        bool sportTrim = false,
        IReadOnlyList<string>? equipment = null)
    {
        TrimLevel = trimLevel;
        SportTrim = sportTrim;
        Equipment = equipment ?? [];
        Id = id;
        ModelId = modelId;
        ManufacturerId = manufacturerId;
        EngineId = engineId;
        TransmissionId = transmissionId;
        ChassisId = chassisId;
        TrimName = trimName;
        Year = year;
        CurbWeightLbs = curbWeightLbs;
        Horsepower = horsepower;
        PeakTorqueLbFt = peakTorqueLbFt;
        ZeroToSixtySec = zeroToSixtySec;
        CombinedMpg = combinedMpg;
        Msrp = msrp;
        AnnualSalesVolume = annualSalesVolume;
        MarketSegmentId = marketSegmentId;
    }

    public string Id { get; }
    public string ModelId { get; }
    public string ManufacturerId { get; }
    public string EngineId { get; }
    public string TransmissionId { get; }
    public string ChassisId { get; }
    /// <summary>The trim's badge ("GL", "Limited"), or empty for an unbadged base car.</summary>
    public string TrimName { get; }
    public int Year { get; }
    public int CurbWeightLbs { get; }
    public int Horsepower { get; }
    public int PeakTorqueLbFt { get; }
    public double ZeroToSixtySec { get; }
    public double CombinedMpg { get; }
    public int Msrp { get; }
    public int AnnualSalesVolume { get; }
    public string MarketSegmentId { get; }

    /// <summary>0 = the base trim; higher is better equipped. The base trim's id ends in "_base".</summary>
    public int TrimLevel { get; }

    /// <summary>The sporty top trim: bigger engine, manual gearbox, sport equipment.</summary>
    public bool SportTrim { get; }

    /// <summary>Standard equipment ids (content <c>trims.json</c>).</summary>
    public IReadOnlyList<string> Equipment { get; }

}

public sealed class CatalogQuirk
{
    public CatalogQuirk(
        string id,
        string templateId,
        string name,
        QuirkSeverity severity,
        QuirkScope scope,
        string targetFamilyId,
        PartId targetPartId,
        int startYear,
        int endYear,
        double wearMultiplier,
        int triggerMileageStart,
        int triggerMileageEnd,
        double incidenceRate)
    {
        Id = id;
        TemplateId = templateId;
        Name = name;
        Severity = severity;
        Scope = scope;
        TargetFamilyId = targetFamilyId;
        TargetPartId = targetPartId;
        StartYear = startYear;
        EndYear = endYear;
        WearMultiplier = wearMultiplier;
        TriggerMileageStart = triggerMileageStart;
        TriggerMileageEnd = triggerMileageEnd;
        IncidenceRate = incidenceRate;
    }

    public string Id { get; }
    public string TemplateId { get; }
    public string Name { get; }
    public QuirkSeverity Severity { get; }
    public QuirkScope Scope { get; }
    public string TargetFamilyId { get; }
    public PartId TargetPartId { get; }
    public int StartYear { get; }
    public int EndYear { get; internal set; }
    public double WearMultiplier { get; }
    public int TriggerMileageStart { get; }
    public int TriggerMileageEnd { get; }
    public double IncidenceRate { get; }
}

public sealed class KnownIssueRecord
{
    public KnownIssueRecord(string quirkId, IssueDiscoverySource source, int discoveredDay, int observedCases)
    {
        QuirkId = quirkId;
        Source = source;
        DiscoveredDay = discoveredDay;
        ObservedCases = observedCases;
    }

    public string QuirkId { get; }
    public IssueDiscoverySource Source { get; internal set; }
    public int DiscoveredDay { get; internal set; }
    public int ObservedCases { get; internal set; }
}
