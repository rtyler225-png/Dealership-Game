using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Inventory;

/// <summary>Where a car is right now.</summary>
public enum CarStatus
{
    /// <summary>Owned but not on a stall yet (just bought, or no free stall). Still costs interest.</summary>
    AwaitingStall,

    /// <summary>Parked on a stall, for sale.</summary>
    OnStall,

    /// <summary>Being driven by a porter to another stall or the recon bay.</summary>
    Moving,

    /// <summary>In the recon queue or on the lift.</summary>
    InRecon,

    /// <summary>Off the map with a customer and a salesperson.</summary>
    OnTestDrive,

    /// <summary>Off-site at a specialist sublet shop (body, transmission, machine, or tire/alignment).</summary>
    Sublet,

    /// <summary>Taken to the wholesale auction to be sold in the next sale (with an optional reserve).</summary>
    Consigned,
}

/// <summary>The most thorough visit a car has had from the store's own shop.</summary>
public enum ShopCheck
{
    None,
    Standard,
    Full,
}

/// <summary>A problem with a car. Unknown defects are real but nobody at the store knows about them yet.</summary>
public sealed class CarDefect
{
    public CarDefect(string defectId, bool known)
    {
        DefectId = defectId;
        Known = known;
    }

    public string DefectId { get; }

    public bool Known { get; internal set; }
}

/// <summary>One recorded entry on a vehicle's title / ownership timeline.</summary>
public sealed record CarTitleEntry(
    int PersonId,
    string OwnerName,
    string RoleNote,
    int FromYear,
    int? ToYear,
    string Event,
    long Price,
    int MilesDriven = 0,
    int OdometerAtEnd = 0,
    string IncidentSummary = "",
    string TitleStatus = "Clean");

/// <summary>A car the store owns (or one listed at auction, before it's bought).</summary>
public sealed class Car
{
    private readonly List<CarDefect> _defects;
    private readonly PartState[] _parts;
    private readonly List<OwnerArchetype> _ownerHistory = [];
    private readonly List<CarTitleEntry> _titleHistory = [];
    private readonly List<string> _observedSymptoms = [];
    private readonly List<string> _activeQuirkIds = [];

    public Car(int id, string modelId, int year, int mileage, int condition, string paintId, IEnumerable<CarDefect> defects)
    {
        Id = id;
        ModelId = modelId;
        Year = year;
        ActualMileage = mileage;
        Condition = condition;
        PaintId = paintId;
        _defects = defects.ToList();
        _parts = CreateDefaultParts(condition, mileage);
    }

    public int Id { get; }

    public string Vin { get; internal set; } = string.Empty;

    public string TitleBrand { get; internal set; } = "Clean";

    public bool HasReportedIncidents => TitleBrand != "Clean" || _titleHistory.Any(t => t.TitleStatus != "Clean");

    public string ModelId { get; }

    /// <summary>Procedural <see cref="Catalog.ModelYearSpec.Id"/>, or empty for legacy fixed-content cars.</summary>
    public string ModelYearSpecId { get; internal set; } = string.Empty;

    public int Year { get; }
    public bool IsFactoryNew { get; internal set; }

    /// <summary>True accumulated miles. Kept in sync with <see cref="Mileage"/> until Build 27 rollover UI.</summary>
    public int ActualMileage { get; internal set; }

    public bool HasFiveDigitOdometer => Year <= 1988;

    public int DisplayedMileage => HasFiveDigitOdometer ? ActualMileage % 100_000 : ActualMileage;

    public int Mileage => ActualMileage;

    /// <summary>Visible wear, 0 to 100. Derived from the 7 vehicle systems (detaling raises it a little).</summary>
    public int Condition { get; internal set; }

    public string PaintId { get; }

    public IReadOnlyList<CarDefect> Defects => _defects;

    internal List<CarDefect> MutableDefects => _defects;

    public IReadOnlyList<PartState> Parts => _parts;

    public IReadOnlyList<OwnerArchetype> OwnerHistory => _ownerHistory;

    internal List<OwnerArchetype> MutableOwnerHistory => _ownerHistory;

    public IReadOnlyList<CarTitleEntry> TitleHistory => _titleHistory;

    internal List<CarTitleEntry> MutableTitleHistory => _titleHistory;

    /// <summary>Observable symptoms discovered on auction preview, lot inspection, or test drives (symptom IDs).</summary>
    public IReadOnlyList<string> ObservedSymptoms => _observedSymptoms;

    internal List<string> MutableObservedSymptoms => _observedSymptoms;

    /// <summary>Subset of <see cref="Catalog.WorldCatalog.Quirks"/> IDs that actually affect this specific vehicle.</summary>
    public IReadOnlyList<string> ActiveQuirkIds => _activeQuirkIds;

    internal List<string> MutableActiveQuirkIds => _activeQuirkIds;

    /// <summary>True if the battery went flat from sitting unstarted on the lot.</summary>
    public bool BatteryFlat { get; internal set; }

    /// <summary>As Is or the store's warranty (the window sticker). Ignored for factory-new cars.</summary>
    public BuyersGuide BuyersGuide { get; internal set; }

    /// <summary>
    /// Does the store tell buyers about the problems it knows of? On by default. Off, buyers value the car as if
    /// those problems weren't there, with the risks in <see cref="Systems.Comebacks"/>.
    /// </summary>
    public bool DiscloseProblems { get; internal set; } = true;

    /// <summary>Visible fluid puddle beneath a parked car on the lot ("oil", "coolant", "atf"), or null.</summary>
    public string? LotPuddleType { get; internal set; }

    /// <summary>Consecutive lot days parked without being driven or jump-started.</summary>
    public int DaysSinceStarted { get; internal set; }

    /// <summary>Number of failure cascades triggered during this car's simulated prior life (for realism audits).</summary>
    public int PriorLifeCascadesCount { get; internal set; }

    internal bool AddObservedSymptom(string symptomId)
    {
        if (string.IsNullOrWhiteSpace(symptomId) || _observedSymptoms.Contains(symptomId, StringComparer.Ordinal))
        {
            return false;
        }

        _observedSymptoms.Add(symptomId);
        return true;
    }

    internal void ClearObservedSymptom(string symptomId) => _observedSymptoms.Remove(symptomId);

    public IEnumerable<CarDefect> KnownDefects => _defects.Where(d => d.Known);

    /// <summary>What the store paid, before fees.</summary>
    public long PurchaseCost { get; internal set; }

    /// <summary>Cash buyer fee on an auction acquisition. The hammer price is the loan and arbitration basis.</summary>
    public long AuctionBuyerFee { get; internal set; }

    /// <summary>Retail book value recorded on the day the store acquired this car.</summary>
    public long BookValueAtPurchase { get; internal set; }

    /// <summary>What is still owed to the bank on this car.</summary>
    public long FloorplanOwed { get; internal set; }

    /// <summary>Interest charged on this car so far, for the car card.</summary>
    public long InterestPaid { get; internal set; }

    /// <summary>Recon money spent on this car so far.</summary>
    public long ReconSpent { get; internal set; }

    public bool CurtailmentPaid { get; internal set; }

    /// <summary>A recon tech has inspected it during this recon visit, so work resumes with the repairs after closing time.</summary>
    public bool ReconInspected { get; internal set; }

    /// <summary>Its condition already includes a shop cleaning, so another adds nothing until the car is reassessed.</summary>
    public bool Detailed { get; internal set; }

    /// <summary>How closely the store's own shop has been over it. A newly noticed symptom clears this.</summary>
    public ShopCheck ShopChecked { get; internal set; }

    /// <summary>The inspection, part repair or cleaning step in progress, with working time left.</summary>
    public string? ReconStep { get; internal set; }

    public long ReconTicksLeft { get; internal set; }

    /// <summary>Owner reservation for this shop visit. Null allows any mechanic.</summary>
    public int? RepairMechanicId { get; internal set; }

    // Legacy stock has no repair plan to retain these totals between assignments.
    internal int ReconDefectsFound { get; set; }
    internal int ReconDefectsFixed { get; set; }

    /// <summary>When true, the next recon visit runs a slower Deep Teardown push (~98% accuracy).</summary>
    public bool DeepTeardownRequested { get; internal set; }

    /// <summary>Current per-car diagnostic findings & repair tier plan, or null before lift inspection.</summary>
    public ReconPlan? ActiveReconPlan { get; internal set; }

    /// <summary>DayIndex when backordered recon parts arrive (&gt;0 while waiting, -1 when arrived for active plan, 0 when clear).</summary>
    public int WaitingForPartsUntilDay { get; internal set; }

    /// <summary>Specialist sublet shop id while <see cref="Status"/> is <see cref="CarStatus.Sublet"/>, or null.</summary>
    public string? SubletShopType { get; internal set; }

    /// <summary>DayIndex when sublet shop work completes and the car returns to the lot.</summary>
    public int SubletReturnDay { get; internal set; }

    /// <summary>Lowest hammer price the store will accept while <see cref="CarStatus.Consigned"/> (0 = no reserve).</summary>
    public long AuctionReserve { get; internal set; }

    /// <summary>Last day the store can take this auction purchase to arbitration (0 = not eligible).</summary>
    public int ArbitrationUntilDay { get; internal set; }

    /// <summary>Defect ids the auction announced when it listed the car (arbitration only covers what it didn't).</summary>
    public IReadOnlyList<string> AnnouncedAtSale => _announcedAtSale;

    internal List<string> MutableAnnouncedAtSale => _announcedAtSale;

    private readonly List<string> _announcedAtSale = [];

    /// <summary>The day (scenario day index) the store got the car.</summary>
    public int AcquiredDay { get; internal set; }

    public long StickerPrice { get; internal set; }

    /// <summary>
    /// What buyers thought the car was worth when <see cref="StickerPrice"/> was set, so a finished repair can keep
    /// the same markup. 0 on cars priced before this was recorded.
    /// </summary>
    public long PricedAtValue { get; internal set; }

    public CarStatus Status { get; internal set; } = CarStatus.AwaitingStall;

    /// <summary>The owner took this car off sale. See <see cref="Simulation.IsForSale"/>.</summary>
    public bool HeldOffSale { get; internal set; }

    public bool SkipMarkdowns { get; internal set; }
    public bool SkipAutoWholesale { get; internal set; }

    /// <summary>
    /// Held off sale because it arrived below the store's standard, not by the owner's own choice: it goes on sale
    /// by itself once it meets the standard.
    /// </summary>
    public bool HeldForStandard { get; internal set; }

    /// <summary>Whether the store took this car in trade. A known problem keeps a trade-in off sale when it arrives.</summary>
    internal bool IsTradeIn { get; set; }

    /// <summary>True for dealership service vehicles (such as the owned tow truck), which are never listed for retail sale.</summary>
    public bool IsServiceVehicle { get; internal set; }

    /// <summary>Role tag for service vehicles (e.g. "tow_truck"), or empty for inventory cars.</summary>
    public string ServiceRole { get; internal set; } = string.Empty;

    /// <summary>The stall the car is on or heading to, or 0.</summary>
    public int StallId { get; internal set; }

    /// <summary>Where it is on the map (meters) and which way it faces (radians, 0 = north, clockwise).</summary>
    public WorldPos Position { get; internal set; }

    public double Heading { get; internal set; }

    public PartState Part(PartId id) => _parts[(int)id];

    public int SystemHealth(VehicleSystem system, ContentDatabase content)
    {
        double weighted = 0;
        double weightSum = 0;
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var partId = (PartId)i;
            if (VehicleComponentCatalog.SystemOf(partId) != system)
            {
                continue;
            }

            double w = content.VehicleParts[i].ValueWeight;
            weighted += _parts[i].Health * w;
            weightSum += w;
        }

        return weightSum > 0 ? (int)Math.Round(weighted / weightSum) : 100;
    }

    /// <summary>
    /// Visible/diagnosed system health for player UI: <see cref="VehicleSystem.BodyFrameInterior"/> is visible
    /// on walkaround, while mechanical systems return <c>null</c> until at least one part in that system is
    /// diagnosed or verified (estimating unknown sibling parts at a baseline 75%).
    /// </summary>
    public const int DiagnosedBelievedHealth = 30;

    public int? PerceivedSystemHealth(VehicleSystem system, ContentDatabase content)
    {
        if (system == VehicleSystem.BodyFrameInterior)
        {
            return SystemHealth(system, content);
        }

        double weighted = 0;
        double weightSum = 0;
        bool anyKnown = false;
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            var partId = (PartId)i;
            if (VehicleComponentCatalog.SystemOf(partId) != system)
            {
                continue;
            }

            var part = _parts[i];
            double partHealth;
            if (part.Knowledge == PartKnowledge.Verified)
            {
                anyKnown = true;
                partHealth = part.Health;
            }
            else if (part.Knowledge == PartKnowledge.Checked)
            {
                anyKnown = true;
                partHealth = part.CheckedHealth;
            }
            else if (part.Knowledge == PartKnowledge.Diagnosed)
            {
                // The tech's call, which may be a misdiagnosis: show what the shop believes, not the true health.
                anyKnown = true;
                partHealth = DiagnosedBelievedHealth;
            }
            else
            {
                partHealth = 75.0;
            }

            double w = content.VehicleParts[i].ValueWeight;
            weighted += partHealth * w;
            weightSum += w;
        }

        if (!anyKnown)
        {
            return null;
        }

        return weightSum > 0 ? (int)Math.Round(weighted / weightSum) : 100;
    }

    public bool HasSuspectedPartInSystem(VehicleSystem system, ContentDatabase content)
    {
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            if (VehicleComponentCatalog.SystemOf((PartId)i) == system && _parts[i].Knowledge == PartKnowledge.Suspected)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when outward cues (age, low 5-digit reading, heavy wear) suggest an odometer rollover without leaking true miles.</summary>
    public bool ShowsRolloverCue(int currentYear) =>
        HasFiveDigitOdometer && (currentYear - Year >= 6) && DisplayedMileage < 45_000 && Condition < 62;

    internal void RecalculateCondition(ContentDatabase content)
    {
        double total = 0;
        for (int s = 0; s < VehicleComponentCatalog.SystemCount; s++)
        {
            double sysWeight = content.VehicleSystems[s].Weight;
            total += SystemHealth((VehicleSystem)s, content) * sysWeight;
        }

        int severePenalty = _parts.Count(p => p.FaultState == PartFaultState.Failed) * 4
                            + _parts.Count(p => p.FaultState == PartFaultState.Failing) * 2;
        Condition = Math.Clamp((int)Math.Round(total - severePenalty), 8, 99);
        Detailed = false; // reassessed from its parts, so the last cleaning's shine is no longer counted
    }

    public int DaysInStock(int today) => Math.Max(0, today - AcquiredDay);

    /// <summary>Everything the car has cost so far: purchase, interest and recon.</summary>
    public long TotalInvested => PurchaseCost + AuctionBuyerFee + InterestPaid + ReconSpent;

    private static PartState[] CreateDefaultParts(int health, int mileage)
    {
        var parts = new PartState[VehicleComponentCatalog.PartCount];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = new PartState((PartId)i, Math.Clamp(health, 10, 100))
            {
                LastServicedMileage = Math.Max(0, mileage - 10_000),
            };
        }

        return parts;
    }
}
