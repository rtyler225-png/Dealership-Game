using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Catalog;

/// <summary>
/// Pure design-time engineering and mechanical stress physics. Derives horsepower, torque, 0-60, MPG, MSRP,
/// and per-part wear stress multipliers directly from hardware specs rather than arbitrary dice rolls.
/// </summary>
public static class EngineeringPhysics
{
    public static NationEraProfileDef InterpolateEra(NationDef nation, int year)
    {
        var profiles = nation.EraProfiles.OrderBy(p => p.FromYear).ToList();
        if (year <= profiles[0].FromYear)
        {
            return profiles[0];
        }

        if (year >= profiles[^1].FromYear)
        {
            return profiles[^1];
        }

        for (int i = 0; i < profiles.Count - 1; i++)
        {
            var a = profiles[i];
            var b = profiles[i + 1];
            if (year >= a.FromYear && year <= b.FromYear)
            {
                double t = (year - a.FromYear) / (double)Math.Max(1, b.FromYear - a.FromYear);
                return new NationEraProfileDef
                {
                    FromYear = year,
                    PowertrainQuality = Lerp(a.PowertrainQuality, b.PowertrainQuality, t),
                    Rustproofing = Lerp(a.Rustproofing, b.Rustproofing, t),
                    Complexity = Lerp(a.Complexity, b.Complexity, t),
                    PartsCostMultiplier = Lerp(a.PartsCostMultiplier, b.PartsCostMultiplier, t),
                    AvgDisplacementL = Lerp(a.AvgDisplacementL, b.AvgDisplacementL, t),
                    EfiShare = Lerp(a.EfiShare, b.EfiShare, t),
                    OverdriveShare = Lerp(a.OverdriveShare, b.OverdriveShare, t),
                    TurboShare = Lerp(a.TurboShare, b.TurboShare, t),
                };
            }
        }

        return profiles[^1];
    }

    public static (int Horsepower, int PeakTorqueLbFt) ComputeEngineOutput(
        EngineeringRulesDef rules,
        int modelYear,
        double displacementL,
        ValvetrainKind valvetrain,
        FuelDeliveryKind fuelDelivery,
        AspirationKind aspiration,
        double compressionRatio)
    {
        double eraHpFactor = modelYear switch
        {
            < 1975 => 1.00,
            <= 1981 => 0.78, // emissions-era choke
            <= 1988 => 0.88,
            <= 1998 => 1.08,
            _ => 1.24,
        };

        double valvetrainHp = valvetrain switch
        {
            ValvetrainKind.Ohv => 0.94,
            ValvetrainKind.Sohc => 1.05,
            _ => 1.18,
        };

        double fuelHp = fuelDelivery switch
        {
            FuelDeliveryKind.Carb => 0.96,
            FuelDeliveryKind.Tbi => 1.02,
            FuelDeliveryKind.Mpfi => 1.13,
            _ => 0.70,
        };

        double aspHp = aspiration == AspirationKind.Turbo ? 1.38 : 1.0;
        double compFactor = fuelDelivery == FuelDeliveryKind.Diesel
            ? 1.0
            : Math.Clamp(0.88 + (compressionRatio - 8.0) * 0.05, 0.85, 1.18);

        int hp = (int)Math.Clamp(
            Math.Round(displacementL * rules.HpPerLiterBase * eraHpFactor * valvetrainHp * fuelHp * aspHp * compFactor),
            52,
            420);

        double eraTorqueFactor = modelYear switch
        {
            < 1975 => 1.05,
            <= 1981 => 0.86,
            <= 1988 => 0.94,
            <= 1998 => 1.06,
            _ => 1.16,
        };
        double dieselTorque = fuelDelivery == FuelDeliveryKind.Diesel ? 1.24 : 1.0;
        double aspTorque = aspiration == AspirationKind.Turbo ? 1.40 : 1.0;
        double fuelTorque = fuelDelivery == FuelDeliveryKind.Mpfi ? 1.06 : 1.0;

        int torque = (int)Math.Clamp(
            Math.Round(displacementL * rules.TorquePerLiterBase * eraTorqueFactor * aspTorque * dieselTorque * fuelTorque),
            68,
            480);

        return (hp, torque);
    }

    public static (double ZeroToSixtySec, double CombinedMpg, int Msrp, int CurbWeightLbs) ComputeVehicleMetrics(
        BodyArchetypeDef body,
        Manufacturer maker,
        EngineFamily engine,
        TransmissionFamily trans,
        ChassisPlatform chassis,
        int year,
        double sizeFraction)
    {
        int curbWeight = chassis.BaseCurbWeightLbs
                         + (int)Math.Round((engine.DisplacementL - 2.0) * 95)
                         + (engine.BlockMaterial == EngineMaterial.CastIron ? 65 : 0)
                         + (trans.Kind != TransmissionKind.Manual ? 55 : 0);
        curbWeight = Math.Clamp(curbWeight, 1750, 5200);

        double hpPerTon = engine.Horsepower / (curbWeight / 2000.0);
        double transAccel = trans.Kind == TransmissionKind.Manual ? 0.95 : trans.Gears >= 4 ? 1.02 : 1.08;
        double zeroToSixty = Math.Clamp(Math.Round((760.0 / Math.Max(28.0, hpPerTon)) * transAccel, 1), 5.2, 21.5);

        double eraEfficiency = year switch
        {
            < 1978 => 0.92,
            <= 1985 => 1.00,
            <= 1995 => 1.08,
            _ => 1.15,
        };
        double baseMpg = 31.0 * (2500.0 / curbWeight) * Math.Pow(2.0 / Math.Max(1.0, engine.DisplacementL), 0.30);
        double fuelBonus = engine.FuelDelivery switch
        {
            FuelDeliveryKind.Mpfi => 1.12,
            FuelDeliveryKind.Tbi => 1.05,
            FuelDeliveryKind.Diesel => 1.28,
            _ => 1.00,
        };
        double gearBonus = trans.Kind == TransmissionKind.OverdriveAuto || trans.Gears >= 5 ? 1.10 : trans.Kind == TransmissionKind.Auto ? 0.91 : 1.02;
        double drivePenalty = chassis.Drivetrain == DrivetrainKind.FourWd ? 0.88 : 1.0;
        double mpg = Math.Clamp(Math.Round(baseMpg * eraEfficiency * fuelBonus * gearBonus * drivePenalty, 1), 10.0, 46.0);

        double baseMsrp = Lerp(body.MsrpMin, body.MsrpMax, Math.Clamp(sizeFraction, 0, 1));
        double displacementAdder = Math.Max(-250, (engine.DisplacementL - 2.0) * 320);
        double techAdder = displacementAdder
                           + (engine.Valvetrain == ValvetrainKind.Dohc ? 750 : engine.Valvetrain == ValvetrainKind.Sohc ? 250 : 0)
                           + (engine.FuelDelivery == FuelDeliveryKind.Mpfi ? 500 : engine.FuelDelivery == FuelDeliveryKind.Diesel ? 800 : 0)
                           + (engine.Aspiration == AspirationKind.Turbo ? 1100 : 0)
                           + (trans.Kind == TransmissionKind.OverdriveAuto ? 650 : trans.Kind == TransmissionKind.Auto ? 400 : 0)
                           + (chassis.Drivetrain == DrivetrainKind.FourWd ? 1100 : 0);
        double makerFactor = 0.92 + maker.EngineeringBudget * 0.22 - maker.CostCuttingBias * 0.10;
        int msrp = (int)(Math.Round((baseMsrp + techAdder) * makerFactor / 100.0) * 100);
        msrp = Math.Clamp(msrp, 4800, 26000);

        return (zeroToSixty, mpg, msrp, curbWeight);
    }

    /// <summary>
    /// Returns per-part wear stress multipliers (indexed by <see cref="PartId"/> 0..29) derived from physical
    /// engineering interactions on this spec.
    /// </summary>
    public static double[] ComputeStressMultipliers(
        ContentDatabase content,
        ModelYearSpec spec,
        EngineFamily engine,
        TransmissionFamily trans,
        ChassisPlatform chassis)
    {
        var rules = content.EngineeringRules;
        var mult = new double[VehicleComponentCatalog.PartCount];
        Array.Fill(mult, 1.0);

        // Baseline quality curve: higher reliability lowers routine wear; complexity nudges electrical/fuel wear.
        double powertrainFactor = Math.Clamp(1.32 - 0.56 * engine.ReliabilityBase, 0.72, 1.35);
        for (int i = 0; i <= (int)PartId.ThermostatHoses; i++)
        {
            mult[i] *= powertrainFactor;
        }

        double transQuality = Math.Clamp(1.30 - 0.52 * trans.ReliabilityBase, 0.72, 1.35);
        for (int i = (int)PartId.TransmissionCore; i <= (int)PartId.AxleDiffCv; i++)
        {
            mult[i] *= transQuality;
        }

        // 1. Cast-iron block + aluminum cylinder head -> thermal expansion gasket stress.
        if (engine.BlockMaterial == EngineMaterial.CastIron && engine.HeadMaterial == EngineMaterial.Aluminum)
        {
            mult[(int)PartId.CylinderHeadGasket] *= rules.IronAluGasketMultiplier;
        }

        // 2. Engine peak torque near or above transmission rated capacity -> cooked ATF, clutch, and core trans wear.
        double torqueRatio = engine.PeakTorqueLbFt / (double)Math.Max(1, trans.TorqueCapacityLbFt);
        if (torqueRatio >= rules.TransTorqueOverloadThreshold)
        {
            double severity = 1.0 + (torqueRatio - rules.TransTorqueOverloadThreshold) * 2.5;
            if (trans.Kind != TransmissionKind.Manual)
            {
                mult[(int)PartId.TransCoolerFluid] *= rules.TransTorqueOverloadMultiplier * severity;
            }

            mult[(int)PartId.ClutchTorqueConverter] *= 1.55 * severity;
            mult[(int)PartId.TransmissionCore] *= 1.40 * severity;
        }

        // 3. Low power-to-weight -> sustained high load/RPM accelerates piston ring, valvetrain, and mount wear.
        double hpPer1000Lbs = spec.Horsepower / (spec.CurbWeightLbs / 1000.0);
        if (hpPer1000Lbs < rules.LowPowerToWeightThreshold)
        {
            mult[(int)PartId.BlockPistonsRings] *= rules.LowPowerToWeightMultiplier;
            mult[(int)PartId.Valvetrain] *= 1.30;
            mult[(int)PartId.EngineMounts] *= 1.30;
        }

        // 4. Turbo or high specific output -> oil shear and bearing load.
        double hpPerLiter = spec.Horsepower / Math.Max(0.8, engine.DisplacementL);
        if (engine.Aspiration == AspirationKind.Turbo || hpPerLiter >= rules.HighSpecificOutputThreshold)
        {
            mult[(int)PartId.RodMainBearings] *= rules.HighSpecificOutputMultiplier;
            mult[(int)PartId.OilPumpSeals] *= 1.35;
            mult[(int)PartId.CylinderHeadGasket] *= 1.20;
        }

        // 5. Heavy curb weight vs brake capacity -> rapid brake, shock, and tire wear.
        double brakeLoadRatio = spec.CurbWeightLbs / (double)Math.Max(1000, chassis.BrakeCapacityLbs);
        if (brakeLoadRatio >= rules.HeavyBrakeStressThreshold)
        {
            mult[(int)PartId.Brakes] *= rules.HeavyBrakeStressMultiplier;
            mult[(int)PartId.ShocksBushings] *= 1.28;
            mult[(int)PartId.Tires] *= 1.22;
        }

        // 6. Rustproofing governs subframe and body corrosion speed.
        double rustFactor = Math.Clamp(1.55 - chassis.RustproofingRating * 1.15, 0.50, 1.55);
        mult[(int)PartId.FrameSubframe] *= rustFactor;
        mult[(int)PartId.BodyPanelsPaint] *= 0.70 + 0.50 * rustFactor;

        // 7. Complexity affects wiring/HVAC and EFI/ignition wear.
        double complexityFactor = 0.80 + chassis.ComplexityRating * 0.60;
        mult[(int)PartId.WiringHvac] *= complexityFactor;
        mult[(int)PartId.Alternator] *= 0.88 + chassis.ComplexityRating * 0.25;

        // 8. 1975-1986 emissions-era carburetors suffer vacuum leaks and choke/exhaust wear.
        if (engine.FuelDelivery == FuelDeliveryKind.Carb && spec.Year is >= 1975 and <= 1986)
        {
            mult[(int)PartId.CarbEfi] *= rules.CarbEmissionsWearMultiplier;
            mult[(int)PartId.ExhaustMufflerCat] *= 1.25;
        }

        // 9. Belt-driven timing wears noticeably faster than gear/chain timing.
        mult[(int)PartId.TimingSystem] *= engine.TimingDrive switch
        {
            TimingDriveKind.Belt => 1.35,
            TimingDriveKind.Chain => 0.70,
            _ => 0.45,
        };

        return mult;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}
