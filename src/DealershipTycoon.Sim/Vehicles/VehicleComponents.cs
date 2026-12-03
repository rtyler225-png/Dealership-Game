namespace DealershipTycoon.Sim.Vehicles;

/// <summary>Top-level vehicle systems shown as summary bars on the inspector card.</summary>
public enum VehicleSystem
{
    EngineCore = 0,
    FuelIgnitionExhaust = 1,
    Cooling = 2,
    TransmissionDrivetrain = 3,
    ChassisBrakesTires = 4,
    ElectricalHvac = 5,
    BodyFrameInterior = 6,
}

/// <summary>All 30 replaceable vehicle components, ordered to match <c>parts.json</c>.</summary>
public enum PartId
{
    BlockPistonsRings = 0,
    RodMainBearings = 1,
    CylinderHeadGasket = 2,
    Valvetrain = 3,
    TimingSystem = 4,
    OilPumpSeals = 5,
    EngineMounts = 6,

    CarbEfi = 7,
    FuelPumpTank = 8,
    DistributorIgnition = 9,
    StarterMotor = 10,
    ExhaustMufflerCat = 11,

    Radiator = 12,
    WaterPump = 13,
    ThermostatHoses = 14,

    TransmissionCore = 15,
    ClutchTorqueConverter = 16,
    TransCoolerFluid = 17,
    AxleDiffCv = 18,

    Brakes = 19,
    Tires = 20,
    ShocksBushings = 21,
    SteeringAlignment = 22,

    Battery = 23,
    Alternator = 24,
    WiringHvac = 25,

    FrameSubframe = 26,
    BodyPanelsPaint = 27,
    GlassWindshield = 28,
    InteriorTrim = 29,
}

public enum PartFaultState
{
    Healthy = 0,
    Worn = 1,
    Failing = 2,
    Failed = 3,
    Patched = 4,
}

public enum PartQualityTier
{
    Factory = 0,
    Salvage = 1,
    BudgetAftermarket = 2,
    Oem = 3,
    Upgraded = 4,
}

public enum PartKnowledge
{
    Unknown = 0,
    Suspected = 1,
    Diagnosed = 2,
    Verified = 3,

    /// <summary>Looked over in an inspection and nothing found: the shop has the mechanic's reading
    /// (<see cref="PartState.CheckedHealth"/>), which can miss a hidden fault.</summary>
    Checked = 4,
}

public enum OwnerArchetype
{
    MeticulousRetiree = 0,
    HighwaySalesman = 1,
    AverageCommuter = 2,
    NeglectfulOwner = 3,
    WorkFleet = 4,
    RustBeltStreetParker = 5,
}

public enum RepairTier
{
    Skip = 0,
    HackPatch = 1,
    Salvage = 2,
    BudgetAftermarket = 3,
    Oem = 4,
    Upgraded = 5,
    Rebuild = 6,
}

public static class VehicleComponentCatalog
{
    public const int SystemCount = 7;
    public const int PartCount = 30;

    public static string SystemId(VehicleSystem system) => system switch
    {
        VehicleSystem.EngineCore => "engine_core",
        VehicleSystem.FuelIgnitionExhaust => "fuel_ignition_exhaust",
        VehicleSystem.Cooling => "cooling",
        VehicleSystem.TransmissionDrivetrain => "transmission_drivetrain",
        VehicleSystem.ChassisBrakesTires => "chassis_brakes_tires",
        VehicleSystem.ElectricalHvac => "electrical_hvac",
        VehicleSystem.BodyFrameInterior => "body_frame_interior",
        _ => throw new ArgumentOutOfRangeException(nameof(system)),
    };

    public static VehicleSystem SystemOf(PartId part) => part switch
    {
        <= PartId.EngineMounts => VehicleSystem.EngineCore,
        <= PartId.ExhaustMufflerCat => VehicleSystem.FuelIgnitionExhaust,
        <= PartId.ThermostatHoses => VehicleSystem.Cooling,
        <= PartId.AxleDiffCv => VehicleSystem.TransmissionDrivetrain,
        <= PartId.SteeringAlignment => VehicleSystem.ChassisBrakesTires,
        <= PartId.WiringHvac => VehicleSystem.ElectricalHvac,
        _ => VehicleSystem.BodyFrameInterior,
    };

    public static string ToContentId(PartId part) => part switch
    {
        PartId.BlockPistonsRings => "block_pistons_rings",
        PartId.RodMainBearings => "rod_main_bearings",
        PartId.CylinderHeadGasket => "cylinder_head_gasket",
        PartId.Valvetrain => "valvetrain",
        PartId.TimingSystem => "timing_system",
        PartId.OilPumpSeals => "oil_pump_seals",
        PartId.EngineMounts => "engine_mounts",
        PartId.CarbEfi => "carb_efi",
        PartId.FuelPumpTank => "fuel_pump_tank",
        PartId.DistributorIgnition => "distributor_ignition",
        PartId.StarterMotor => "starter_motor",
        PartId.ExhaustMufflerCat => "exhaust_muffler_cat",
        PartId.Radiator => "radiator",
        PartId.WaterPump => "water_pump",
        PartId.ThermostatHoses => "thermostat_hoses",
        PartId.TransmissionCore => "transmission_core",
        PartId.ClutchTorqueConverter => "clutch_torque_converter",
        PartId.TransCoolerFluid => "trans_cooler_fluid",
        PartId.AxleDiffCv => "axle_diff_cv",
        PartId.Brakes => "brakes",
        PartId.Tires => "tires",
        PartId.ShocksBushings => "shocks_bushings",
        PartId.SteeringAlignment => "steering_alignment",
        PartId.Battery => "battery",
        PartId.Alternator => "alternator",
        PartId.WiringHvac => "wiring_hvac",
        PartId.FrameSubframe => "frame_subframe",
        PartId.BodyPanelsPaint => "body_panels_paint",
        PartId.GlassWindshield => "glass_windshield",
        PartId.InteriorTrim => "interior_trim",
        _ => throw new ArgumentOutOfRangeException(nameof(part)),
    };

    public static bool TryFromContentId(string id, out PartId part)
    {
        for (int i = 0; i < PartCount; i++)
        {
            var candidate = (PartId)i;
            if (ToContentId(candidate) == id)
            {
                part = candidate;
                return true;
            }
        }

        part = default;
        return false;
    }
}
