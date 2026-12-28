using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim.Vehicles;

/// <summary>
/// Shop inspection, symptom-to-part diagnostic accuracy checks, "parts cannon" misdiagnosis,
/// repair tier execution, and KnownIssues discovery.
/// </summary>
public static class DiagnosticEngine
{
    public const double KnownIssueAccuracyBonus = 0.15;
    private const double RepairLaborRatePerHour = 20.0;

    /// <summary>Single source of truth for whether a repair tier is allowed on a given car part.</summary>
    public static bool IsRepairTierAllowed(ContentDatabase content, Car car, PartId partId, RepairTier tier)
    {
        var def = content.VehicleParts[(int)partId];
        var part = car.Part(partId);
        return tier switch
        {
            RepairTier.Rebuild => def.CanRebuild,
            RepairTier.Upgraded => def.CanBulletproof,
            // Offered whenever the shop believes the part is bad (a misdiagnosis included), so the menu never
            // reveals whether the diagnosis was right.
            RepairTier.HackPatch => def.CanHackPatch
                                    && (part.Knowledge == PartKnowledge.Diagnosed || part.FaultState is PartFaultState.Failing or PartFaultState.Failed),
            _ => true,
        };
    }

    /// <summary>Collects diagnostic equipment tags present inside any recon bay room on the lot.</summary>
    public static HashSet<string> CollectBayToolTags(Simulation sim)
    {
        var tags = new HashSet<string>(StringComparer.Ordinal);
        var rooms = sim.RoomsOn(0);
        foreach (var obj in sim.World.Ground.Objects)
        {
            if (rooms.RoomAt(new TileCoord(obj.Footprint.X, obj.Footprint.Y))?.TypeId != "recon_bay")
            {
                continue;
            }

            if (sim.Content.Objects.TryGet(obj.DefId, out var def))
            {
                foreach (string tag in def.Tags)
                {
                    if (tag.StartsWith("diag_", StringComparison.Ordinal) || tag.StartsWith("equip_", StringComparison.Ordinal))
                    {
                        tags.Add(tag);
                    }
                }
            }
        }

        return tags;
    }

    public static double EquipmentAccuracyBonus(SymptomDef symptom, IReadOnlySet<string> bayToolTags)
    {
        double bonus = 0;
        if (bayToolTags.Contains("diag_engine")
            && symptom.Id is "white_exhaust_smoke" or "blue_exhaust_smoke" or "engine_knock" or "overheating" or "milky_oil")
        {
            bonus += 0.15;
        }

        if (bayToolTags.Contains("diag_ignition")
            && symptom.Id is "rough_idle" or "hard_cold_start" or "black_exhaust_smoke" or "engine_knock")
        {
            bonus += 0.14;
        }

        if (bayToolTags.Contains("diag_exhaust")
            && symptom.Id is "black_exhaust_smoke" or "blue_exhaust_smoke" or "white_exhaust_smoke" or "exhaust_noise")
        {
            bonus += 0.15;
        }

        if (bayToolTags.Contains("diag_electrical")
            && symptom.Id is "electrical_flicker" or "hard_cold_start" or "rough_idle")
        {
            bonus += 0.15;
        }

        return Math.Min(0.22, bonus);
    }

    /// <summary>
    /// Runs shop diagnostics on a car's active symptoms (plus failing parts noticed on the lift), builds a
    /// prioritized <see cref="ReconPlan"/> using <paramref name="policy"/>, and sets AwaitingApproval if cost
    /// exceeds the store's auto-wholesale cutoff threshold.
    /// </summary>
    internal static ReconPlan BuildReconPlan(
        ContentDatabase content,
        WorldCatalog catalog,
        Car car,
        StaffMember tech,
        IReadOnlySet<string> bayToolTags,
        ReconPolicyRule policy,
        bool deepTeardown,
        long currentRetailValue,
        SimRandom rng,
        PartsMarketState? partsMarket = null)
    {
        double diagSkill = Math.Clamp(tech.DiagnosticsSkill / 100.0 + tech.Modifier(content, TraitModifiers.DiagnosticAccuracy), 0.05, 1.0);
        // Tech on the lift visually catches active symptoms (better than walkaround preview).
        SymptomEngine.ObserveOnAuctionPreview(content, car, rng, inspectorSkill: deepTeardown ? 0.98 : Math.Clamp(0.60 + 0.35 * diagSkill, 0.55, 0.95));

        var plan = new ReconPlan { DeepTeardown = deepTeardown };
        var activeSymptoms = SymptomEngine.EvaluateActiveSymptoms(content, car);
        var queuedParts = new HashSet<PartId>();
        var activeQuirksByPart = ActiveQuirksByPart(catalog, car);

        foreach (var symptom in activeSymptoms)
        {
            var realRoots = FailingCandidates(car, symptom);
            if (realRoots.Count == 0)
            {
                continue;
            }

            var trueRoot = realRoots[0];
            bool knownIssueBoost = activeQuirksByPart.TryGetValue(trueRoot, out var quirksForRoot)
                                   && quirksForRoot.Any(catalog.IsKnownIssue);

            double accuracy = symptom.BaseClarity
                              + 0.35 * diagSkill
                              + SpecialtyBonus(catalog, tech, car, trueRoot)
                              + EquipmentAccuracyBonus(symptom, bayToolTags)
                              + (knownIssueBoost ? KnownIssueAccuracyBonus : 0.0)
                              + (deepTeardown ? 0.35 : 0.0);
            accuracy = Math.Clamp(accuracy, 0.20, 0.98);

            if (rng.Chance(accuracy))
            {
                car.Part(trueRoot).Knowledge = deepTeardown ? PartKnowledge.Verified : PartKnowledge.Diagnosed;
                if (queuedParts.Add(trueRoot))
                {
                    var tier = ChooseTierForPolicy(content, catalog, car, trueRoot, policy.Preset, isKnownIssue: knownIssueBoost);
                    plan.MutableItems.Add(BuildItem(content, catalog, car, trueRoot, tier, isMisdiagnosis: false, actualRoot: null, partsMarket, bayToolTags));
                    plan.DiagnosedCount++;
                }
            }
            else
            {
                // Failed to isolate the true root cleanly: either miss an obscure secondary fault or fire the parts cannon!
                var plausibleWrong = symptom.Candidates
                    .Where(c => VehicleComponentCatalog.TryFromContentId(c.PartId, out var pid) && pid != trueRoot)
                    .ToList();

                double misdiagChance = deepTeardown ? 0.15 : Math.Clamp(0.68 - 0.35 * diagSkill, 0.20, 0.72);
                if (plausibleWrong.Count > 0 && rng.Chance(misdiagChance))
                {
                    var pickedWrong = PickCandidate(plausibleWrong, rng);
                    if (VehicleComponentCatalog.TryFromContentId(pickedWrong.PartId, out var wrongPartId)
                        && queuedParts.Add(wrongPartId))
                    {
                        car.Part(wrongPartId).Knowledge = PartKnowledge.Diagnosed;
                        var tier = ChooseTierForPolicy(content, catalog, car, wrongPartId, policy.Preset, isKnownIssue: false);
                        if (tier == RepairTier.Skip)
                        {
                            tier = RepairTier.BudgetAftermarket;
                        }

                        plan.MutableItems.Add(BuildItem(content, catalog, car, wrongPartId, tier, isMisdiagnosis: true, actualRoot: trueRoot, partsMarket, bayToolTags));
                        plan.MisdiagnosedCount++;
                    }
                }
            }
        }

        // Catch obvious physical lift findings that don't emit a complex multi-part symptom (or missed critical items on Deep Teardown).
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var pid = (PartId)i;
            var part = car.Parts[i];
            if (queuedParts.Contains(pid) || part.FaultState is not (PartFaultState.Failing or PartFaultState.Failed))
            {
                continue;
            }

            double catchChance = deepTeardown ? 0.95 : Math.Clamp(0.45 + 0.45 * diagSkill, 0.40, 0.94);
            if (!rng.Chance(catchChance))
            {
                continue;
            }

            part.Knowledge = deepTeardown ? PartKnowledge.Verified : PartKnowledge.Diagnosed;
            queuedParts.Add(pid);
            bool knownIssue = activeQuirksByPart.TryGetValue(pid, out var q) && q.Any(catalog.IsKnownIssue);
            var tier = ChooseTierForPolicy(content, catalog, car, pid, policy.Preset, knownIssue);
            plan.MutableItems.Add(BuildItem(content, catalog, car, pid, tier, isMisdiagnosis: false, actualRoot: null, partsMarket, bayToolTags));
            plan.DiagnosedCount++;
        }

        // Preventive service for Quality/Bulletproof policy (overdue timing belt or trans fluid below 60 health).
        if (policy.Preset == ReconPreset.QualityBulletproof)
        {
            foreach (var preventive in new[] { PartId.TimingSystem, PartId.TransCoolerFluid })
            {
                var p = car.Part(preventive);
                int serviceInterval = content.VehicleParts[(int)preventive].ServiceIntervalMiles;
                if (!queuedParts.Contains(preventive)
                    && p.FaultState is PartFaultState.Worn
                    && serviceInterval > 0
                    && car.ActualMileage - p.LastServicedMileage >= serviceInterval)
                {
                    queuedParts.Add(preventive);
                    plan.MutableItems.Add(BuildItem(content, catalog, car, preventive, RepairTier.Oem, isMisdiagnosis: false, actualRoot: null, partsMarket, bayToolTags));
                }
            }
        }

        RecordReadings(car, tech, deepTeardown, rng);
        plan.RecalculateTotals(content, catalog, car, partsMarket, bayToolTags);
        plan.AwaitingApproval = policy.EnableAutoCutoff
                                && currentRetailValue > 0
                                && plan.EstimatedTotalCost > currentRetailValue * policy.AutoCutoffMaxPctOfRetail;

        car.ActiveReconPlan = plan;
        return plan;
    }

    /// <summary>
    /// The parts the shop has noted as worn or bad, going only by what the store knows: a diagnosis, an exact
    /// measurement, or a mechanic's reading below "looks OK".
    /// </summary>
    public static IEnumerable<PartId> ShopFindings(Car car) => car.Parts.Where(part => part.Knowledge switch
    {
        PartKnowledge.Diagnosed => true,
        PartKnowledge.Verified => part.FaultState != PartFaultState.Healthy,
        PartKnowledge.Checked => part.CheckedHealth < LooksOkReading,
        _ => false,
    }).Select(part => part.PartId);

    /// <summary>A mechanic's reading at or above this "looks OK".</summary>
    public const int LooksOkReading = 65;

    /// <summary>The shop knows this part is bad (as far as it knows), rather than merely worn.</summary>
    public static bool IsKnownBad(PartState part) => part.Knowledge == PartKnowledge.Diagnosed
        || part.Knowledge == PartKnowledge.Verified && part.FaultState is PartFaultState.Failing or PartFaultState.Failed;

    /// <summary>The ordinary way to replace a part when the owner picks it.</summary>
    public static RepairTier DefaultReplacement(PartId partId) => VehicleComponentCatalog.SystemOf(partId)
        is VehicleSystem.EngineCore or VehicleSystem.Cooling or VehicleSystem.TransmissionDrivetrain
        ? RepairTier.Oem : RepairTier.BudgetAftermarket;

    /// <summary>
    /// A plan from what the shop already found. Bad parts start picked; parts that only look worn start on Skip,
    /// because replacing them usually costs more than it adds.
    /// </summary>
    internal static ReconPlan BuildPlanFromFindings(Simulation sim, Car car)
    {
        var tools = CollectBayToolTags(sim);
        var catalog = sim.State.Catalog;
        long retail = sim.Guide.Retail(car);
        var preset = sim.State.ReconPolicies.ForRetail(retail).Preset;
        var plan = new ReconPlan();
        foreach (var partId in ShopFindings(car))
        {
            var tier = RepairTier.Skip;
            if (IsKnownBad(car.Part(partId)))
            {
                tier = ChooseTierForPolicy(sim.Content, catalog, car, partId, preset, isKnownIssue: false);
                if (tier == RepairTier.Skip) tier = DefaultReplacement(partId);
            }

            plan.MutableItems.Add(BuildItem(sim.Content, catalog, car, partId, tier, isMisdiagnosis: false, actualRoot: null, sim.State.PartsMarket, tools));
        }

        plan.RecalculateTotals(sim.Content, catalog, car, sim.State.PartsMarket, tools);
        plan.AwaitingApproval = true;
        car.ActiveReconPlan = plan;
        return plan;
    }

    /// <summary>
    /// Every part the inspection didn't flag still gets looked at. A full inspection (teardown) measures each one
    /// exactly. A regular inspection gives the mechanic's reading: close on a sound part (closer for a skilled
    /// mechanic), but a fault they missed reads as fine. Parts already suspected stay suspected.
    /// </summary>
    internal static void RecordReadings(Car car, StaffMember tech, bool deepTeardown, SimRandom rng)
    {
        double spread = 4 + 10 * (1 - Math.Clamp(tech.DiagnosticsSkill / 100.0, 0, 1));
        // A teardown also settles what an earlier look only suspected or estimated.
        foreach (var part in car.Parts.Where(p => p.Knowledge == PartKnowledge.Unknown
                     || deepTeardown && p.Knowledge is PartKnowledge.Suspected or PartKnowledge.Checked))
        {
            bool missedFault = part.FaultState is PartFaultState.Failing or PartFaultState.Failed or PartFaultState.Patched;
            if (deepTeardown && !missedFault)
            {
                part.Knowledge = PartKnowledge.Verified;
                continue;
            }

            double reading = missedFault ? 55 + rng.NextDouble() * 20 : part.Health + (rng.NextDouble() * 2 - 1) * spread;
            part.Knowledge = PartKnowledge.Checked;
            part.CheckedHealth = (int)Math.Clamp(Math.Round(reading / 5) * 5, 40, 100);
        }
    }

    internal static (long Cost, double LaborHours, long ProjectedRetailGain) EstimateItem(
        ContentDatabase content,
        WorldCatalog catalog,
        Car car,
        PartId partId,
        RepairTier tier,
        PartsMarketState? partsMarket = null,
        IReadOnlySet<string>? bayToolTags = null,
        bool includeLabor = false)
    {
        if (tier == RepairTier.Skip)
        {
            return (0, 0, 0);
        }

        var def = content.VehicleParts[(int)partId];
        double partsMult = tier switch
        {
            RepairTier.Salvage => 0.35,
            RepairTier.BudgetAftermarket => 0.65,
            RepairTier.Oem => 1.00,
            RepairTier.Upgraded => def.CanBulletproof ? 1.45 : 1.00,
            RepairTier.Rebuild => def.CanRebuild ? 0.45 : 1.00,
            RepairTier.HackPatch => def.CanHackPatch ? 0.15 : 0.35,
            _ => 1.00,
        };
        double laborMult = tier switch
        {
            RepairTier.Upgraded => 1.15,
            RepairTier.Rebuild => def.CanRebuild ? 2.00 : 1.00,
            RepairTier.HackPatch => def.CanHackPatch ? 0.40 : 1.00,
            _ => 1.00,
        };

        double nationPartsMult = 1.0;
        var spec = !string.IsNullOrEmpty(car.ModelYearSpecId) ? catalog.FindSpec(car.ModelYearSpecId) : null;
        if (spec is not null && catalog.FindManufacturer(spec.ManufacturerId) is { } maker)
        {
            var era = EngineeringPhysics.InterpolateEra(content.Nations.Get(maker.NationId), Math.Max(spec.Year, catalog.CurrentIndustryYear));
            nationPartsMult = era.PartsCostMultiplier * (maker.IsOrphan ? 1.25 : 1.0);
        }

        double marketPartsMult = partsMarket?.PriceMultiplierFor(partId) ?? 1.0;
        bool hasEquip = HasMatchingShopEquipment(partId, bayToolTags);
        double equipCostMult = hasEquip ? 0.85 : 1.0;
        double equipLaborMult = hasEquip ? 0.75 : 1.0;

        double hours = Math.Round(def.BaseLaborHours * laborMult * equipLaborMult, 1);
        // The dealership's own mechanic is already paid through payroll. Outside shops bill labor per job.
        double partsCost = def.BasePartsCost * partsMult * nationPartsMult * marketPartsMult;
        double laborCost = includeLabor ? hours * RepairLaborRatePerHour : 0;
        long cost = Math.Max(20, (long)Math.Round((partsCost + laborCost) * equipCostMult));

        long gain = tier == RepairTier.HackPatch
            ? (long)Math.Round(def.BasePartsCost * 0.45)
            : (long)Math.Round(def.BasePartsCost * 1.15 + hours * RepairLaborRatePerHour * 1.05 + (tier == RepairTier.Upgraded && def.CanBulletproof ? 140 : 0));

        return (cost, hours, gain);
    }

    public static bool HasMatchingShopEquipment(PartId partId, IReadOnlySet<string>? bayToolTags)
    {
        if (bayToolTags is null || bayToolTags.Count == 0)
        {
            return false;
        }

        return partId switch
        {
            PartId.ShocksBushings or PartId.SteeringAlignment => bayToolTags.Contains("equip_alignment"),
            PartId.Tires => bayToolTags.Contains("equip_tires"),
            PartId.BodyPanelsPaint or PartId.FrameSubframe or PartId.GlassWindshield => bayToolTags.Contains("equip_paint"),
            _ => false,
        };
    }

    public static int ComputeLeadDays(
        ContentDatabase content,
        WorldCatalog catalog,
        PartsMarketState partsMarket,
        Car car,
        PartId partId,
        RepairTier tier)
    {
        if (tier is RepairTier.Skip or RepairTier.HackPatch)
        {
            return 0;
        }

        string catId = PartCategoryCatalog.CategoryOf(partId);
        var catState = partsMarket.FindCategory(catId);
        bool shocked = catState?.ActiveShockHeadline is not null;
        if (!shocked && tier is RepairTier.BudgetAftermarket or RepairTier.Salvage)
        {
            return 0;
        }

        int baseDays = catState?.LeadDays ?? (content.PartCategories.TryGet(catId, out var def) ? def.BaseLeadDays : 0);
        int days = baseDays + (tier == RepairTier.Upgraded ? 1 : 0);
        if (!string.IsNullOrEmpty(car.ModelYearSpecId)
            && catalog.FindSpec(car.ModelYearSpecId) is { } spec
            && catalog.FindManufacturer(spec.ManufacturerId) is { IsOrphan: true })
        {
            days++;
        }

        return Math.Clamp(days, 0, 4);
    }

    // The comparison reads the same inclusive bounds as the shop, without consuming a random draw.
    internal readonly record struct Replacement(PartQualityTier Quality, int Low, int High, bool Cures = false);

    internal static Replacement? ReplacementFor(PartDef def, RepairTier tier) => tier switch
    {
        RepairTier.Skip => null,
        RepairTier.HackPatch when def.CanHackPatch => null,
        RepairTier.HackPatch => new(PartQualityTier.Salvage, 48, 71),
        RepairTier.Salvage => new(PartQualityTier.Salvage, 48, 74),
        RepairTier.BudgetAftermarket => new(PartQualityTier.BudgetAftermarket, 85, 85),
        RepairTier.Rebuild when def.CanRebuild => new(PartQualityTier.Oem, 98, 98),
        RepairTier.Rebuild => new(PartQualityTier.Oem, 96, 96),
        RepairTier.Upgraded when def.CanBulletproof => new(PartQualityTier.Upgraded, 100, 100, true),
        _ => new(PartQualityTier.Oem, 100, 100),
    };

    /// <summary>
    /// Applies a single planned repair tier to <paramref name="car"/>, discovers shop <see cref="KnownIssueRecord"/>s
    /// when a true factory quirk root is fixed cleanly, synchronizes legacy defects, and prunes cured symptoms.
    /// </summary>
    internal static string? ApplyPartRepair(
        ContentDatabase content,
        WorldCatalog catalog,
        Car car,
        ReconPlanItem item,
        SimRandom rng,
        int today)
    {
        var partDef = content.VehicleParts[(int)item.PartId];
        var part = car.Part(item.PartId);
        string? newlyDiscoveredQuirk = null;

        if (item.Tier == RepairTier.Skip)
        {
            item.Completed = true;
            return null;
        }
        if (ReplacementFor(partDef, item.Tier) is { } spec)
        {
            int health = spec.Low == spec.High ? spec.Low : rng.Range(spec.Low, spec.High + 1);
            part.ReplaceWith(spec.Quality, health, car.ActualMileage, spec.Cures);
        }
        else
        {
            part.ApplyHackPatch(today);
        }

        item.Completed = true;

        // Discover KnownIssues when a genuine quirk-driven root failure is diagnosed & repaired cleanly (not parts-cannoned or patched).
        if (!item.IsMisdiagnosis && item.Tier != RepairTier.HackPatch)
        {
            foreach (string quirkId in car.ActiveQuirkIds)
            {
                if (catalog.FindQuirk(quirkId) is { } quirk && quirk.TargetPartId == item.PartId)
                {
                    bool firstDiscovery = !catalog.IsKnownIssue(quirkId);
                    catalog.RecordKnownIssue(quirkId, IssueDiscoverySource.ShopExperience, today);
                    if (firstDiscovery)
                    {
                        newlyDiscoveredQuirk = quirkId;
                    }
                }
            }
        }

        // Synchronize bridge CarDefect list ONLY once all unpatched failing/failed parts for that LegacyDefectId are resolved.
        if (partDef.LegacyDefectId is { } legacyId)
        {
            bool stillActive = false;
            for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
            {
                if (content.VehicleParts[i].LegacyDefectId == legacyId
                    && car.Parts[i].FaultState is PartFaultState.Failing or PartFaultState.Failed)
                {
                    stillActive = true;
                    break;
                }
            }

            if (!stillActive)
            {
                car.MutableDefects.RemoveAll(d => d.DefectId == legacyId);
            }
        }

        if (item.PartId == PartId.Battery && item.Tier != RepairTier.Skip)
        {
            car.BatteryFlat = false;
            car.DaysSinceStarted = 0;
        }

        car.RecalculateCondition(content);
        SymptomEngine.PruneResolvedSymptoms(content, car);
        return newlyDiscoveredQuirk;
    }

    internal static RepairTier PolicyTierForItem(
        ContentDatabase content,
        WorldCatalog catalog,
        Car car,
        PartId partId,
        ReconPreset preset,
        bool isMisdiagnosis)
    {
        bool isKnownIssue = car.ActiveQuirkIds.Any(id =>
            catalog.FindQuirk(id) is { TargetPartId: var target } && target == partId && catalog.IsKnownIssue(id));
        var tier = ChooseTierForPolicy(content, catalog, car, partId, preset, isKnownIssue);
        if (isMisdiagnosis && tier == RepairTier.Skip)
        {
            tier = RepairTier.BudgetAftermarket;
        }

        if (!IsRepairTierAllowed(content, car, partId, tier))
        {
            tier = RepairTier.Oem;
        }

        return tier;
    }

    private static RepairTier ChooseTierForPolicy(
        ContentDatabase content,
        WorldCatalog catalog,
        Car car,
        PartId partId,
        ReconPreset preset,
        bool isKnownIssue)
    {
        var def = content.VehicleParts[(int)partId];
        bool isSafetyOrDrivability = partId is PartId.Brakes or PartId.Tires or PartId.Battery or PartId.StarterMotor
            or PartId.CylinderHeadGasket or PartId.TimingSystem or PartId.TransmissionCore or PartId.SteeringAlignment;

        return preset switch
        {
            ReconPreset.QuickFlip => isSafetyOrDrivability
                ? (def.BasePartsCost >= 220 && def.CanRebuild ? RepairTier.Rebuild : RepairTier.BudgetAftermarket)
                : def.BasePartsCost >= 180 ? RepairTier.Salvage : RepairTier.Skip,

            ReconPreset.QualityBulletproof => def.CanBulletproof && (isKnownIssue || VehicleComponentCatalog.SystemOf(partId) is VehicleSystem.EngineCore or VehicleSystem.Cooling or VehicleSystem.TransmissionDrivetrain)
                ? RepairTier.Upgraded
                : RepairTier.Oem,

            ReconPreset.ShadyBandAid => def.CanHackPatch
                ? RepairTier.HackPatch
                : isSafetyOrDrivability ? RepairTier.Salvage : RepairTier.Skip,

            _ => VehicleComponentCatalog.SystemOf(partId) is VehicleSystem.EngineCore or VehicleSystem.Cooling or VehicleSystem.TransmissionDrivetrain
                ? (def.CanRebuild && car.Parts[(int)partId].Health <= 20 ? RepairTier.Rebuild : RepairTier.Oem)
                : RepairTier.BudgetAftermarket,
        };
    }

    private static ReconPlanItem BuildItem(
        ContentDatabase content,
        WorldCatalog catalog,
        Car car,
        PartId partId,
        RepairTier tier,
        bool isMisdiagnosis,
        PartId? actualRoot,
        PartsMarketState? partsMarket = null,
        IReadOnlySet<string>? bayToolTags = null)
    {
        var (cost, hours, gain) = EstimateItem(content, catalog, car, partId, tier, partsMarket, bayToolTags);
        return new ReconPlanItem(partId, tier, cost, hours, gain, isMisdiagnosis, actualRoot);
    }

    private static List<PartId> FailingCandidates(Car car, SymptomDef symptom)
    {
        var failing = new List<(PartId Part, double Weight)>();
        foreach (var c in symptom.Candidates)
        {
            if (VehicleComponentCatalog.TryFromContentId(c.PartId, out var pid)
                && car.Part(pid).FaultState is PartFaultState.Failing or PartFaultState.Failed)
            {
                failing.Add((pid, c.Weight));
            }
        }

        return failing.OrderByDescending(x => x.Weight).Select(x => x.Part).ToList();
    }

    private static Dictionary<PartId, List<string>> ActiveQuirksByPart(WorldCatalog catalog, Car car)
    {
        var map = new Dictionary<PartId, List<string>>();
        foreach (string qid in car.ActiveQuirkIds)
        {
            if (catalog.FindQuirk(qid) is { } quirk)
            {
                if (!map.TryGetValue(quirk.TargetPartId, out var list))
                {
                    list = [];
                    map[quirk.TargetPartId] = list;
                }

                list.Add(qid);
            }
        }

        return map;
    }

    public static bool MatchesSpecialty(WorldCatalog catalog, StaffMember tech, Car car, PartId partId)
    {
        string cat = PartCategoryCatalog.CategoryOf(partId);
        return tech.Specialty switch
        {
            StaffSpecialty.Engine => cat is "engine" or "cooling",
            StaffSpecialty.Transmission => cat is "transmission",
            StaffSpecialty.Electrical => cat is "electrical" or "fuel_ignition",
            StaffSpecialty.BodyPaint => cat is "body_paint" or "interior_glass" or "suspension_steering" or "brakes",
            StaffSpecialty.Import => !string.IsNullOrEmpty(car.ModelYearSpecId)
                                     && catalog.FindSpec(car.ModelYearSpecId) is { } spec
                                     && catalog.FindManufacturer(spec.ManufacturerId) is { } maker
                                     && !string.Equals(maker.Origin, "domestic", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    internal static double SpecialtyBonus(WorldCatalog catalog, StaffMember tech, Car car, PartId partId) =>
        MatchesSpecialty(catalog, tech, car, partId) ? 0.12 : 0.0;

    internal static double SpecialtyLaborMultiplier(WorldCatalog catalog, StaffMember tech, Car car, PartId partId) =>
        MatchesSpecialty(catalog, tech, car, partId) ? 0.80 : 1.0;

    private static SymptomCandidateDef PickCandidate(List<SymptomCandidateDef> list, SimRandom rng)
    {
        double total = list.Sum(c => c.Weight);
        double roll = rng.NextDouble() * total;
        foreach (var c in list)
        {
            roll -= c.Weight;
            if (roll <= 0)
            {
                return c;
            }
        }

        return list[^1];
    }
}
