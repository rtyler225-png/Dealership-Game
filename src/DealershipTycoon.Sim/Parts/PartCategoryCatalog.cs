using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Parts;

/// <summary>Maps every individual vehicle component (<see cref="PartId"/>) to one of the 10 market part categories.</summary>
public static class PartCategoryCatalog
{
    public static string CategoryOf(PartId partId) => partId switch
    {
        PartId.BlockPistonsRings or PartId.RodMainBearings or PartId.CylinderHeadGasket
            or PartId.Valvetrain or PartId.TimingSystem or PartId.OilPumpSeals
            or PartId.EngineMounts => "engine",

        PartId.TransmissionCore or PartId.ClutchTorqueConverter
            or PartId.TransCoolerFluid or PartId.AxleDiffCv => "transmission",

        PartId.Radiator or PartId.WaterPump or PartId.ThermostatHoses => "cooling",

        PartId.CarbEfi or PartId.FuelPumpTank or PartId.DistributorIgnition
            or PartId.ExhaustMufflerCat => "fuel_ignition",

        PartId.Brakes => "brakes",

        PartId.Tires => "tires",

        PartId.ShocksBushings or PartId.SteeringAlignment => "suspension_steering",

        PartId.StarterMotor or PartId.Battery or PartId.Alternator or PartId.WiringHvac => "electrical",

        PartId.FrameSubframe or PartId.BodyPanelsPaint => "body_paint",

        PartId.GlassWindshield or PartId.InteriorTrim => "interior_glass",

        _ => "engine",
    };

    public static bool MatchesSubletShop(PartId partId, string shopType)
    {
        string cat = CategoryOf(partId);
        return shopType switch
        {
            "body_shop" => cat is "body_paint" or "interior_glass",
            "transmission_shop" => cat is "transmission",
            "machine_shop" => cat is "engine" or "cooling" or "fuel_ignition",
            "alignment_tire_shop" => cat is "tires" or "suspension_steering" or "brakes",
            _ => false,
        };
    }
}
