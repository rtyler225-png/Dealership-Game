using DealershipTycoon.Sim.Market;
using System.Text.RegularExpressions;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.State;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Content;

/// <summary>
/// Checks loaded content for mistakes that JSON parsing can't catch: duplicate or malformed ids,
/// references to things that don't exist, and numbers out of range. Reports everything at once.
/// </summary>
internal sealed partial class ContentValidator
{
    private readonly FloorsFile _floors;
    private readonly ObjectsFile _objects;
    private readonly RoomsFile _rooms;
    private readonly CarsFile _cars;
    private readonly TraitsFile _traits;
    private readonly RolesFile _roles;
    private readonly BalanceDef _balance;
    private readonly DefectsFile _defects;
    private readonly NamesFile _names;
    private readonly NationsFile _nations;
    private readonly CompanyNamesFile _companyNames;
    private readonly BodyArchetypesFile _bodyArchetypes;
    private readonly PartsFile _parts;
    private readonly QuirkTemplatesFile _quirkTemplates;
    private readonly EngineeringRulesDef _engineeringRules;
    private readonly SymptomsFile _symptoms;
    private readonly SegmentsFile _segments;
    private readonly TimelineFile _timeline;
    private readonly PartCategoriesFile _partCategories;
    private readonly TrimsFile _trims;
    private readonly IReadOnlyList<(string File, ScenarioDef Def)> _scenarios;
    private List<ContentError> _errors = [];

    public ContentValidator(
        FloorsFile floors,
        ObjectsFile objects,
        RoomsFile rooms,
        CarsFile cars,
        TraitsFile traits,
        RolesFile roles,
        BalanceDef balance,
        DefectsFile defects,
        NamesFile names,
        NationsFile nations,
        CompanyNamesFile companyNames,
        BodyArchetypesFile bodyArchetypes,
        PartsFile parts,
        QuirkTemplatesFile quirkTemplates,
        EngineeringRulesDef engineeringRules,
        SymptomsFile symptoms,
        SegmentsFile segments,
        TimelineFile timeline,
        PartCategoriesFile partCategories,
        TrimsFile trims,
        IReadOnlyList<(string File, ScenarioDef Def)> scenarios)
    {
        _trims = trims;
        _defects = defects;
        _names = names;
        _floors = floors;
        _objects = objects;
        _rooms = rooms;
        _cars = cars;
        _traits = traits;
        _roles = roles;
        _balance = balance;
        _nations = nations;
        _companyNames = companyNames;
        _bodyArchetypes = bodyArchetypes;
        _parts = parts;
        _quirkTemplates = quirkTemplates;
        _engineeringRules = engineeringRules;
        _symptoms = symptoms;
        _segments = segments;
        _timeline = timeline;
        _partCategories = partCategories;
        _scenarios = scenarios;
    }

    [GeneratedRegex("^[a-z][a-z0-9_]*$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColorPattern();

    public void Validate(List<ContentError> errors)
    {
        _errors = errors;
        ValidateFloors();
        ValidateObjects();
        ValidateRooms();
        ValidateCars();
        ValidateTraits();
        ValidateRoles();
        ValidateBalance();
        ValidateDefects();
        ValidateNations();
        ValidateBodyArchetypes();
        ValidateCompanyNames();
        ValidateParts();
        ValidateQuirkTemplates();
        ValidateEngineeringRules();
        ValidateSymptoms();
        ValidateSegments();
        ValidateTimeline();
        ValidatePartCategories();
        ValidateTrims();
        ValidateScenarios();
    }

    private void ValidateTrims()
    {
        const string file = ContentDatabase.TrimsFileName;
        CheckIds(file, "equipment", _trims.Equipment);
        var equipment = _trims.Equipment.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        var bodyTypes = _bodyArchetypes.BodyArchetypes.Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
        var nations = _nations.Nations.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var item in _trims.Equipment)
        {
            CheckName(file, item.Id, item.Name);
            foreach (string body in item.BodyTypes.Where(b => !bodyTypes.Contains(b)))
            {
                Error(file, $"Equipment '{item.Id}' names unknown bodyType '{body}'.");
            }
        }

        void CheckEquipment(string owner, IReadOnlyList<string> ids)
        {
            foreach (string id in ids.Where(i => !equipment.Contains(i)))
            {
                Error(file, $"{owner} lists unknown equipment '{id}'.");
            }
        }

        if (_trims.Levels.Count == 0)
        {
            Error(file, "At least one trim level is needed.");
        }

        for (int i = 0; i < _trims.Levels.Count; i++)
        {
            var level = _trims.Levels[i];
            CheckRange(file, $"level {i}", "priceFactor", level.PriceFactor, 0.5, 3);
            CheckRange(file, $"level {i}", "salesShare", level.SalesShare, 0.001, 1);
            CheckRange(file, $"level {i}", "engineStep", level.EngineStep, 0, 3);
            CheckEquipment($"Trim level {i}", level.Equipment);
        }

        CheckRange(file, "sport", "priceFactor", _trims.Sport.PriceFactor, 0.5, 3);
        CheckRange(file, "sport", "chance", _trims.Sport.Chance, 0, 1);
        CheckEquipment("The sport trim", _trims.Sport.Equipment);
        foreach (var count in _trims.TrimCounts)
        {
            if (!bodyTypes.Contains(count.BodyType))
            {
                Error(file, $"trimCounts names unknown bodyType '{count.BodyType}'.");
            }

            if (count.Min < 1 || count.Max < count.Min || count.Max > _trims.Levels.Count)
            {
                Error(file, $"trimCounts for '{count.BodyType}' must be 1 <= min <= max <= {_trims.Levels.Count}.");
            }
        }

        foreach (var ladder in _trims.Ladders)
        {
            if (!nations.Contains(ladder.Nation))
            {
                Error(file, $"A trim ladder names unknown nation '{ladder.Nation}'.");
            }

            if (ladder.BodyType is { } body && !bodyTypes.Contains(body))
            {
                Error(file, $"A trim ladder names unknown bodyType '{body}'.");
            }

            if (ladder.Names.Count < _trims.Levels.Count)
            {
                Error(file, $"The '{ladder.Nation}' trim ladder needs a name for each of the {_trims.Levels.Count} levels.");
            }
        }

        foreach (string nation in nations.Where(n => _trims.Ladders.All(l => l.Nation != n || l.BodyType is not null)))
        {
            Error(file, $"Nation '{nation}' has no general trim ladder.");
        }
    }

    private void ValidateDefects()
    {
        const string file = ContentDatabase.DefectsFileName;
        CheckIds(file, "defect", _defects.Defects);
        if (_defects.Defects.Count == 0)
        {
            Error(file, "At least one defect is needed.");
        }

        foreach (var defect in _defects.Defects)
        {
            CheckName(file, defect.Id, defect.Name);
            CheckNotNegative(file, defect.Id, "repairCost", defect.RepairCost);
            CheckRange(file, defect.Id, "repairHours", defect.RepairHours, 0.1, 100);
            CheckRange(file, defect.Id, "foundOnTestDrive", defect.FoundOnTestDrive, 0, 1);
        }
    }

    private void ValidateFloors()
    {
        const string file = ContentDatabase.FloorsFileName;
        CheckIds(file, "floor type", _floors.FloorTypes);
        if (_floors.FloorTypes.Count > ushort.MaxValue - 1)
        {
            Error(file, $"Too many floor types (max {ushort.MaxValue - 1}).");
        }

        foreach (var floor in _floors.FloorTypes)
        {
            CheckName(file, floor.Id, floor.Name);
            CheckNotNegative(file, floor.Id, "cost", floor.Cost);
            CheckColor(file, floor.Id, "placeholderColor", floor.PlaceholderColor);
        }
    }

    private void ValidateObjects()
    {
        const string file = ContentDatabase.ObjectsFileName;
        CheckIds(file, "object", _objects.Objects);
        foreach (var obj in _objects.Objects)
        {
            CheckName(file, obj.Id, obj.Name);
            CheckId(file, obj.Id, "category", obj.Category);
            CheckRange(file, obj.Id, "width", obj.Width, 1, 16);
            CheckRange(file, obj.Id, "height", obj.Height, 1, 16);
            CheckNotNegative(file, obj.Id, "cost", obj.Cost);
            CheckColor(file, obj.Id, "placeholderColor", obj.PlaceholderColor);
            foreach (string tag in obj.Tags)
            {
                CheckId(file, obj.Id, "tag", tag);
            }

            if (obj.Tags.Distinct(StringComparer.Ordinal).Count() != obj.Tags.Count)
            {
                Error(file, $"'{obj.Id}' lists the same tag twice.");
            }
        }
    }

    private void ValidateRooms()
    {
        const string file = ContentDatabase.RoomsFileName;
        CheckIds(file, "room", _rooms.Rooms);
        var knownTags = _objects.Objects.SelectMany(o => o.Tags).ToHashSet(StringComparer.Ordinal);
        foreach (var room in _rooms.Rooms)
        {
            CheckName(file, room.Id, room.Name);
            if (room.Requires.Count == 0)
            {
                Error(file, $"'{room.Id}' has no requirements, so every room would match it.");
            }

            foreach (var req in room.Requires)
            {
                CheckRange(file, room.Id, $"count of '{req.Tag}'", req.Count, 1, 99);
                if (!knownTags.Contains(req.Tag))
                {
                    Error(file, $"'{room.Id}' requires tag '{req.Tag}', but no object in {ContentDatabase.ObjectsFileName} has it.");
                }
            }
        }
    }

    private void ValidateCars()
    {
        const string file = ContentDatabase.CarsFileName;
        CheckIds(file, "body type", _cars.BodyTypes);
        CheckIds(file, "brand", _cars.Brands);
        CheckIds(file, "paint color", _cars.PaintColors);
        CheckIds(file, "car model", _cars.Models);

        foreach (var body in _cars.BodyTypes)
        {
            CheckName(file, body.Id, body.Name);
        }

        foreach (var brand in _cars.Brands)
        {
            CheckName(file, brand.Id, brand.Name);
            CheckId(file, brand.Id, "origin", brand.Origin);
        }

        foreach (var paint in _cars.PaintColors)
        {
            CheckName(file, paint.Id, paint.Name);
            CheckColor(file, paint.Id, "hex", paint.Hex);
            CheckRange(file, paint.Id, "popularity", paint.Popularity, 0, 1);
        }

        var brands = _cars.Brands.Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
        var bodies = _cars.BodyTypes.Select(b => b.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var model in _cars.Models)
        {
            CheckName(file, model.Id, model.Name);
            if (!brands.Contains(model.BrandId))
            {
                Error(file, $"'{model.Id}' has unknown brandId '{model.BrandId}'.");
            }

            if (!bodies.Contains(model.BodyType))
            {
                Error(file, $"'{model.Id}' has unknown bodyType '{model.BodyType}'.");
            }

            CheckRange(file, model.Id, "firstYear", model.FirstYear, 1900, 2100);
            if (model.LastYear < model.FirstYear)
            {
                Error(file, $"'{model.Id}' has lastYear {model.LastYear} before firstYear {model.FirstYear}.");
            }

            CheckRange(file, model.Id, "msrp", model.Msrp, 1, 10_000_000);
            CheckRange(file, model.Id, "lengthM", model.LengthM, 2.0, 6.0);
            CheckRange(file, model.Id, "widthM", model.WidthM, 1.2, 2.6);
            CheckRange(file, model.Id, "reliability", model.Reliability, 0, 1);
            CheckRange(file, model.Id, "popularity", model.Popularity, 0, 1);
        }
    }

    private void ValidateTraits()
    {
        const string file = ContentDatabase.TraitsFileName;
        CheckIds(file, "trait", _traits.Traits);
        var roleIds = _roles.Roles.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var trait in _traits.Traits)
        {
            CheckName(file, trait.Id, trait.Name);
            foreach (string roleId in trait.Roles)
            {
                if (!roleIds.Contains(roleId))
                {
                    Error(file, $"'{trait.Id}' references unknown role '{roleId}'.");
                }
            }

            foreach (var (key, value) in trait.Modifiers)
            {
                if (!TraitModifiers.All.Contains(key))
                {
                    Error(file, $"'{trait.Id}' has unknown modifier '{key}'. Known: {string.Join(", ", TraitModifiers.All)}.");
                }

                CheckRange(file, trait.Id, $"modifier '{key}'", value, -1, 1);
            }
        }
    }

    private void ValidateRoles()
    {
        const string file = ContentDatabase.RolesFileName;
        CheckIds(file, "role", _roles.Roles);
        foreach (var role in _roles.Roles)
        {
            CheckName(file, role.Id, role.Name);
            CheckNotNegative(file, role.Id, "dailyWageMin", role.DailyWageMin);
            if (role.DailyWageMax < role.DailyWageMin)
            {
                Error(file, $"'{role.Id}' has dailyWageMax below dailyWageMin.");
            }
        }
    }

    private void ValidateBalance()
    {
        const string file = ContentDatabase.BalanceFileName;
        var time = _balance.Time;
        CheckRange(file, "time", "realSecondsPerGameMinute", time.RealSecondsPerGameMinute, 0.01, 60);
        CheckRange(file, "time", "closedHoursSpeedMultiplier", time.ClosedHoursSpeedMultiplier, 1, 100);
        CheckRange(file, "time", "maxTicksPerFrame", time.MaxTicksPerFrame, 1, 10_000);
        CheckRange(file, "time", "daysPerMonth", time.DaysPerMonth, 4, 31);
        CheckRange(file, "building", "demolishRefundRate", _balance.Building.DemolishRefundRate, 0, 1);
        CheckNotNegative(file, "building", "wallCost", _balance.Building.WallCost);
        CheckNotNegative(file, "building", "doorCost", _balance.Building.DoorCost);
        CheckNotNegative(file, "building", "windowCost", _balance.Building.WindowCost);
        CheckNotNegative(file, "building", "stallCost", _balance.Building.StallCost);
        CheckRange(file, "floorplan", "dailyInterestRate", _balance.Floorplan.DailyInterestRate, 0, 0.1);
        CheckRange(file, "inventory", "defaultMarkup", _balance.Inventory.DefaultMarkup, -0.5, 2);
        CheckRange(file, "market", "firstYearFactor", _balance.Market.FirstYearFactor, 0.1, 1.5);
        CheckRange(file, "market", "annualDepreciation", _balance.Market.AnnualDepreciation, 0, 0.9);
        CheckRange(file, "market", "milesPerYear", _balance.Market.MilesPerYear, 1000, 100_000);
        CheckRange(file, "market", "wholesaleRate", _balance.Market.WholesaleRate, 0.1, 1);
        CheckRange(file, "market", "baselinePrimeRate", _balance.Market.BaselinePrimeRate, 0.01, 0.40);
        CheckRange(file, "market", "orphanBaseDiscount", _balance.Market.OrphanBaseDiscount, 0, 0.6);
        CheckRange(file, "market", "orphanAnnualDecay", _balance.Market.OrphanAnnualDecay, 0, 0.2);
        CheckRange(file, "market", "orphanMaxDiscount", _balance.Market.OrphanMaxDiscount, _balance.Market.OrphanBaseDiscount, 0.8);
        CheckRange(file, "market", "collectorMinAgeYears", _balance.Market.CollectorMinAgeYears, 5, 60);
        CheckRange(file, "market", "collectorMinCondition", _balance.Market.CollectorMinCondition, 30, 99);
        CheckRange(file, "market", "collectorMinMsrp", _balance.Market.CollectorMinMsrp, 0, 100_000);
        CheckRange(file, "market", "importTariffPriceWeight", _balance.Market.ImportTariffPriceWeight, 0, 1);
        CheckRange(file, "market", "collectorAnnualAppreciation", _balance.Market.CollectorAnnualAppreciation, 0, 0.2);
        CheckRange(file, "market", "collectorMaxMultiplier", _balance.Market.CollectorMaxMultiplier, 1, 5);
        CheckRange(file, "auction", "lotsPerWeek", _balance.Auction.LotsPerWeek, 1, 100);
        CheckRange(file, "auction", "lotsPerSpace", _balance.Auction.LotsPerSpace, 0, 5);
        CheckRange(file, "auction", "maxLotsPerWeek", _balance.Auction.MaxLotsPerWeek, 1, 2000);
        CheckNotNegative(file, "auction", "buyerFee", _balance.Auction.BuyerFee);
        CheckRange(file, "auction", "rivalBidSpread", _balance.Auction.RivalBidSpread, 0, 0.5);
        CheckRange(file, "auction", "consignmentPremium", _balance.Auction.ConsignmentPremium, 0, 0.5);
        CheckRange(file, "auction", "minRivals", _balance.Auction.MinRivals, 1, 8);
        CheckRange(file, "auction", "maxRivals", _balance.Auction.MaxRivals, _balance.Auction.MinRivals, 8);
        CheckRange(file, "auction", "openingShare", _balance.Auction.OpeningShare, 0.1, 1);
        CheckNotNegative(file, "auction", "inspectionCost", _balance.Auction.InspectionCost);
        var c = _balance.Customers;
        CheckRange(file, "customers", "baseArrivalsPerHour", c.BaseArrivalsPerHour, 0, 100);
        CheckRange(file, "customers", "maxOnLot", c.MaxOnLot, 0, 500);
        CheckRange(file, "customers", "wordOfMouthBonus", c.WordOfMouthBonus, 0, 5);
        CheckRange(file, "customers", "salesForFullWordOfMouth", c.SalesForFullWordOfMouth, 1, 100_000);
        CheckRange(file, "customers", "justLookingShare", c.JustLookingShare, 0, 1);
        CheckRange(file, "customers", "medianBudget", c.MedianBudget, 100, 1_000_000);
        CheckRange(file, "customers", "budgetSpread", c.BudgetSpread, 0, 2);
        CheckRange(file, "customers", "minCarsToBrowse", c.MinCarsToBrowse, 1, 50);
        CheckRange(file, "customers", "maxCarsToBrowse", c.MaxCarsToBrowse, c.MinCarsToBrowse, 50);
        CheckRange(file, "customers", "lookMinutes", c.LookMinutes, 0.1, 120);
        CheckRange(file, "customers", "minPatienceMinutes", c.MinPatienceMinutes, 1, 600);
        CheckRange(file, "customers", "maxPatienceMinutes", c.MaxPatienceMinutes, c.MinPatienceMinutes, 600);
        CheckRange(file, "customers", "walkMetersPerTick", c.WalkMetersPerTick, 0.01, 5);
        CheckRange(file, "customers", "driveMetersPerTick", c.DriveMetersPerTick, 0.01, 10);
        CheckRange(file, "customers", "noSalespersonWalkout", c.NoSalespersonWalkout, 0, 1);
        CheckRange(file, "customers", "startingReputation", c.StartingReputation, 0, 1);
        var s = _balance.Staff;
        CheckRange(file, "staff", "energyPerHour", s.EnergyPerHour, 0, 100);
        CheckRange(file, "staff", "hungerPerHour", s.HungerPerHour, 0, 100);
        CheckRange(file, "staff", "bladderPerHour", s.BladderPerHour, 0, 100);
        CheckRange(file, "staff", "needThreshold", s.NeedThreshold, 0, 100);
        CheckRange(file, "staff", "badDaysBeforeQuitting", s.BadDaysBeforeQuitting, 1, 365);
        CheckRange(file, "staff", "candidatesPerWeek", s.CandidatesPerWeek, 1, 50);
        CheckRange(file, "staff", "spacesPerExtraCandidate", s.SpacesPerExtraCandidate, 1, 10_000);
        CheckRange(file, "staff", "salesPerExtraCandidate", s.SalesPerExtraCandidate, 1, 100_000);
        CheckRange(file, "staff", "maxCandidatesPerWeek", s.MaxCandidatesPerWeek, 1, 200);
        CheckRange(file, "staff", "maxDiscount", s.MaxDiscount, 0, 0.5);
        CheckRange(file, "staff", "testDriveMinutes", s.TestDriveMinutes, 1, 240);
        CheckRange(file, "staff", "detailCost", s.DetailCost, 0, 10_000);
        CheckRange(file, "staff", "detailConditionGain", s.DetailConditionGain, 0, 50);
        CheckRange(file, "upkeep", "dailyBase", _balance.Upkeep.DailyBase, 0, 100_000);
        CheckRange(file, "upkeep", "perIndoorTile", _balance.Upkeep.PerIndoorTile, 0, 1000);
        CheckRange(file, "upkeep", "perLightPole", _balance.Upkeep.PerLightPole, 0, 1000);
        CheckRange(file, "floorplan", "curtailmentRate", _balance.Floorplan.CurtailmentRate, 0, 1);
        CheckRange(file, "floorplan", "curtailmentDays", _balance.Floorplan.CurtailmentDays, 1, 3650);
        CheckRange(file, "inventory", "agedCarDays", _balance.Inventory.AgedCarDays, 1, 3650);
        CheckRange(file, "career", "bankruptcyDaysNegativeCash", _balance.Career.BankruptcyDaysNegativeCash, 1, 3650);
    }

    private void ValidateScenarios()
    {
        if (_scenarios.Count == 0)
        {
            Error(ContentDatabase.ScenariosDirectory, "No scenario files found.");
        }

        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        var floors = _floors.FloorTypes.GroupBy(f => f.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        foreach (var (file, s) in _scenarios)
        {
            CheckId(file, "scenario", "id", s.Id);
            if (!seen.TryAdd(s.Id, file))
            {
                Error(file, $"Scenario id '{s.Id}' is already used by {seen[s.Id]}.");
            }

            CheckName(file, s.Id, s.Name);
            CheckRange(file, s.Id, "year", s.Year, 1900, 2100);

            if (!ScenarioDef.TryParseDate(s.StartDate, out var startDate))
            {
                Error(file, $"startDate '{s.StartDate}' is not a date in the form {ScenarioDef.DateFormat}.");
            }
            else if (startDate.Year != s.Year)
            {
                Error(file, $"startDate {s.StartDate} is not in the scenario year {s.Year}.");
            }

            if (!ScenarioDef.TryParseTime(s.StartTime, out _))
            {
                Error(file, $"startTime '{s.StartTime}' is not a time in the form {ScenarioDef.TimeFormat}.");
            }

            ValidateMap(file, s.Map, floors);
            ValidateStore(file, s.Store);
            CheckNotNegative(file, s.Id, "startingCash", s.StartingCash);
            CheckNotNegative(file, s.Id, "floorplanCreditLimit", s.FloorplanCreditLimit);
            CheckRange(file, s.Id, "walkInMultiplier", s.WalkInMultiplier, 0.1, 5);
            CheckRange(file, s.Id, "buyerBudgetMultiplier", s.BuyerBudgetMultiplier, 0.1, 5);

            if (!_cars.Models.Any(m => m.FirstYear <= s.Year))
            {
                Error(file, $"No car model in {ContentDatabase.CarsFileName} exists by {s.Year}.");
            }
        }
    }

    private void ValidateMap(string file, ScenarioMapDef map, Dictionary<string, FloorTypeDef> floors)
    {
        CheckRange(file, "map", "width", map.Width, 8, 1024);
        CheckRange(file, "map", "height", map.Height, 8, 1024);
        CheckRange(file, "map", "maxFloors", map.MaxFloors, 1, 8);
        var bounds = new TileRect(0, 0, map.Width, map.Height);
        if (!bounds.Contains(map.LotBounds))
        {
            Error(file, $"lotBounds {map.LotBounds} is empty or outside the {map.Width}x{map.Height} map.");
        }

        if (map.VehicleEntry is { } entry && !bounds.Contains(entry))
        {
            Error(file, $"vehicleEntry {entry} is outside the {map.Width}x{map.Height} map.");
        }

        if (map.VehicleExit is { } exit && !bounds.Contains(exit))
        {
            Error(file, $"vehicleExit {exit} is outside the {map.Width}x{map.Height} map.");
        }

        if (map.Terrain.Count == 0)
        {
            Error(file, "map.terrain is empty; the ground would have no floor.");
        }

        for (int i = 0; i < map.Terrain.Count; i++)
        {
            var fill = map.Terrain[i];
            if (!floors.TryGetValue(fill.Floor, out var floor))
            {
                Error(file, $"terrain[{i}] uses unknown floor '{fill.Floor}'.");
            }
            else if (floor.Layer == FloorLayer.Interior)
            {
                Error(file, $"terrain[{i}] uses interior floor '{fill.Floor}'; use a terrain or paving floor.");
            }

            if (!bounds.Contains(fill.Rect))
            {
                Error(file, $"terrain[{i}] rect {fill.Rect} is empty or outside the map.");
            }
        }

        // The whole map must start with a floor, so the first fill must cover it.
        if (map.Terrain.Count > 0 && map.Terrain[0].Rect != bounds)
        {
            Error(file, $"terrain[0] must cover the whole map {bounds} so no tile starts without ground.");
        }
    }

    private void ValidateStore(string file, StoreHoursDef store)
    {
        bool openOk = ScenarioDef.TryParseTime(store.OpenTime, out var open);
        bool closeOk = ScenarioDef.TryParseTime(store.CloseTime, out var close);
        if (!openOk)
        {
            Error(file, $"store.openTime '{store.OpenTime}' is not a time in the form {ScenarioDef.TimeFormat}.");
        }

        if (!closeOk)
        {
            Error(file, $"store.closeTime '{store.CloseTime}' is not a time in the form {ScenarioDef.TimeFormat}.");
        }

        if (openOk && closeOk && StoreHoursRules.Check(open, close, store.OpenDays) is { } problem)
        {
            Error(file, $"store: {problem}");
        }
    }

    private void CheckIds<T>(string file, string kind, IReadOnlyList<T> defs)
        where T : IContentDef
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var def in defs)
        {
            CheckId(file, kind, "id", def.Id);
            if (!seen.Add(def.Id))
            {
                Error(file, $"Duplicate {kind} id '{def.Id}'.");
            }
        }
    }

    private void CheckId(string file, string owner, string field, string? value)
    {
        if (value is null || !IdPattern().IsMatch(value))
        {
            Error(file, $"'{owner}' {field} '{value}' must be lowercase letters, digits and underscores, starting with a letter.");
        }
    }

    private void CheckName(string file, string id, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            Error(file, $"'{id}' has an empty name.");
        }
    }

    private void CheckColor(string file, string id, string field, string? value)
    {
        if (value is null || !HexColorPattern().IsMatch(value))
        {
            Error(file, $"'{id}' {field} '{value}' must be a color like #A1B2C3.");
        }
    }

    private void CheckNotNegative(string file, string id, string field, long value)
    {
        if (value < 0)
        {
            Error(file, $"'{id}' {field} is {value}; it cannot be negative.");
        }
    }

    private void CheckRange(string file, string id, string field, double value, double min, double max)
    {
        if (double.IsNaN(value) || value < min || value > max)
        {
            Error(file, $"'{id}' {field} is {value}; expected {min} to {max}.");
        }
    }

    private void ValidateNations()
    {
        const string file = ContentDatabase.NationsFileName;
        CheckIds(file, "nation", _nations.Nations);
        if (_nations.Nations.Count == 0)
        {
            Error(file, "At least one nation is needed.");
        }

        foreach (var nation in _nations.Nations)
        {
            CheckName(file, nation.Id, nation.Name);
            CheckId(file, nation.Id, "origin", nation.Origin);
            CheckRange(file, nation.Id, "firstEntryYear", nation.FirstEntryYear, 1900, 2100);
            if (nation.EraProfiles.Count == 0)
            {
                Error(file, $"'{nation.Id}' needs at least one era profile.");
                continue;
            }

            foreach (var era in nation.EraProfiles)
            {
                CheckRange(file, nation.Id, "fromYear", era.FromYear, 1900, 2100);
                CheckRange(file, nation.Id, "powertrainQuality", era.PowertrainQuality, 0, 1);
                CheckRange(file, nation.Id, "rustproofing", era.Rustproofing, 0, 1);
                CheckRange(file, nation.Id, "complexity", era.Complexity, 0, 1);
                CheckRange(file, nation.Id, "partsCostMultiplier", era.PartsCostMultiplier, 0.2, 5);
                CheckRange(file, nation.Id, "avgDisplacementL", era.AvgDisplacementL, 0.5, 10);
                CheckRange(file, nation.Id, "efiShare", era.EfiShare, 0, 1);
                CheckRange(file, nation.Id, "overdriveShare", era.OverdriveShare, 0, 1);
                CheckRange(file, nation.Id, "turboShare", era.TurboShare, 0, 1);
            }
        }
    }

    private void ValidateBodyArchetypes()
    {
        const string file = ContentDatabase.BodyArchetypesFileName;
        CheckIds(file, "body archetype", _bodyArchetypes.BodyArchetypes);
        foreach (var arch in _bodyArchetypes.BodyArchetypes)
        {
            CheckName(file, arch.Id, arch.Name);
            CheckRange(file, arch.Id, "lengthMinM", arch.LengthMinM, 2.0, 6.0);
            CheckRange(file, arch.Id, "lengthMaxM", arch.LengthMaxM, arch.LengthMinM, 6.0);
            CheckRange(file, arch.Id, "widthMinM", arch.WidthMinM, 1.2, 2.6);
            CheckRange(file, arch.Id, "widthMaxM", arch.WidthMaxM, arch.WidthMinM, 2.6);
            CheckRange(file, arch.Id, "curbWeightMinLbs", arch.CurbWeightMinLbs, 1000, 10_000);
            CheckRange(file, arch.Id, "curbWeightMaxLbs", arch.CurbWeightMaxLbs, arch.CurbWeightMinLbs, 12_000);
            CheckRange(file, arch.Id, "msrpMin", arch.MsrpMin, 1000, 1_000_000);
            CheckRange(file, arch.Id, "msrpMax", arch.MsrpMax, arch.MsrpMin, 1_000_000);
            CheckRange(file, arch.Id, "popularity", arch.Popularity, 0, 1);
            CheckRange(file, arch.Id, "displacementBias", arch.DisplacementBias, 0.3, 3.0);
            if (arch.AllowedDrivetrains.Count == 0)
            {
                Error(file, $"'{arch.Id}' needs at least one allowed drivetrain.");
            }
        }
    }

    private void ValidateCompanyNames()
    {
        const string file = ContentDatabase.CompanyNamesFileName;
        CheckIds(file, "nation name pool", _companyNames.Nations);
        CheckIds(file, "model name pool", _companyNames.ModelPools);
        CheckNameParts(file, "rival towns", _companyNames.RivalTowns);
        CheckNameList(file, "rival business types", _companyNames.RivalBusinessTypes);
        CheckNameParts(ContentDatabase.NamesFileName, "expanded personal names", _names.Expanded);

        foreach (var pool in _companyNames.Nations)
        {
            CheckNameParts(file, $"{pool.Id} brands", pool.ExpandedBrands);
            CheckNameParts(file, $"{pool.Id} engines", pool.ExpandedEngines);
        }
        foreach (var pool in _companyNames.ModelPools)
            CheckNameParts(file, $"{pool.Id} models", pool.Expanded);

        var nationPools = _companyNames.Nations.ToDictionary(n => n.Id, StringComparer.Ordinal);
        foreach (var nation in _nations.Nations)
        {
            if (!nationPools.TryGetValue(nation.Id, out var pool) || pool.BrandNames.Count == 0 || pool.EngineNames.Count == 0)
            {
                Error(file, $"Nation '{nation.Id}' needs non-empty brandNames and engineNames pools.");
            }
        }

        var modelPools = _companyNames.ModelPools.ToDictionary(p => p.Id, StringComparer.Ordinal);
        foreach (var arch in _bodyArchetypes.BodyArchetypes)
        {
            if (!modelPools.TryGetValue(arch.Id, out var pool) || pool.Names.Count == 0)
            {
                Error(file, $"Body archetype '{arch.Id}' needs a non-empty model name pool.");
            }
        }
    }

    private void CheckNameParts(string file, string label, NamePartsDef parts)
    {
        CheckNameList(file, $"{label} starts", parts.Starts);
        CheckNameList(file, $"{label} ends", parts.Ends);
    }

    private void CheckNameList(string file, string label, IReadOnlyList<string> names)
    {
        if (names.Count == 0 || names.Any(string.IsNullOrWhiteSpace)
            || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
            Error(file, $"The {label} list must contain distinct, non-blank names.");
    }

    private void ValidateParts()
    {
        const string file = ContentDatabase.PartsFileName;
        CheckIds(file, "vehicle system", _parts.Systems);
        CheckIds(file, "vehicle part", _parts.Parts);

        if (_parts.Systems.Count != VehicleComponentCatalog.SystemCount)
        {
            Error(file, $"Expected {VehicleComponentCatalog.SystemCount} vehicle systems, got {_parts.Systems.Count}.");
        }
        else
        {
            for (int i = 0; i < VehicleComponentCatalog.SystemCount; i++)
            {
                string expected = VehicleComponentCatalog.SystemId((VehicleSystem)i);
                if (_parts.Systems[i].Id != expected)
                {
                    Error(file, $"System[{i}] id '{_parts.Systems[i].Id}' must be '{expected}'.");
                }
            }
        }

        double weightSum = _parts.Systems.Sum(s => s.Weight);
        if (Math.Abs(weightSum - 1.0) > 0.005)
        {
            Error(file, $"Vehicle system weights must sum to 1.0 (got {weightSum:0.###}).");
        }

        if (_parts.Parts.Count != VehicleComponentCatalog.PartCount)
        {
            Error(file, $"Expected {VehicleComponentCatalog.PartCount} parts, got {_parts.Parts.Count}.");
        }
        else
        {
            for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
            {
                string expected = VehicleComponentCatalog.ToContentId((PartId)i);
                if (_parts.Parts[i].Id != expected)
                {
                    Error(file, $"Part[{i}] id '{_parts.Parts[i].Id}' must be '{expected}'.");
                }
            }
        }

        var systems = _parts.Systems.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var defects = _defects.Defects.Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var part in _parts.Parts)
        {
            CheckName(file, part.Id, part.Name);
            if (!systems.Contains(part.SystemId))
            {
                Error(file, $"Part '{part.Id}' references unknown systemId '{part.SystemId}'.");
            }

            CheckNotNegative(file, part.Id, "basePartsCost", part.BasePartsCost);
            CheckRange(file, part.Id, "baseLaborHours", part.BaseLaborHours, 0.1, 40);
            CheckRange(file, part.Id, "baseWearPer10kMiles", part.BaseWearPer10kMiles, 0.1, 30);
            CheckNotNegative(file, part.Id, "serviceIntervalMiles", part.ServiceIntervalMiles);
            CheckRange(file, part.Id, "valueWeight", part.ValueWeight, 0, 1);
            if (part.LegacyDefectId is not null && !defects.Contains(part.LegacyDefectId))
            {
                Error(file, $"Part '{part.Id}' references unknown legacyDefectId '{part.LegacyDefectId}'.");
            }
        }
    }

    private void ValidateQuirkTemplates()
    {
        const string file = ContentDatabase.QuirkTemplatesFileName;
        CheckIds(file, "quirk template", _quirkTemplates.Quirks);
        var parts = _parts.Parts.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var q in _quirkTemplates.Quirks)
        {
            CheckName(file, q.Id, q.Name);
            if (!parts.Contains(q.TargetPartId))
            {
                Error(file, $"Quirk '{q.Id}' references unknown targetPartId '{q.TargetPartId}'.");
            }

            CheckRange(file, q.Id, "wearMultiplier", q.WearMultiplier, 1.0, 5.0);
            CheckRange(file, q.Id, "triggerMileageStart", q.TriggerMileageStart, 0, 300_000);
            CheckRange(file, q.Id, "triggerMileageEnd", q.TriggerMileageEnd, q.TriggerMileageStart, 500_000);
            CheckRange(file, q.Id, "incidenceRate", q.IncidenceRate, 0.01, 1.0);
        }
    }

    private void ValidateEngineeringRules()
    {
        const string file = ContentDatabase.EngineeringRulesFileName;
        CheckRange(file, "rules", "hpPerLiterBase", _engineeringRules.HpPerLiterBase, 10, 200);
        CheckRange(file, "rules", "torquePerLiterBase", _engineeringRules.TorquePerLiterBase, 10, 200);
        CheckRange(file, "rules", "cascadeCoolingToGasketChance", _engineeringRules.CascadeCoolingToGasketChance, 0, 1);
        CheckRange(file, "rules", "cascadeGasketToBearingsChance", _engineeringRules.CascadeGasketToBearingsChance, 0, 1);
        CheckRange(file, "rules", "cascadeTimingSnapChance", _engineeringRules.CascadeTimingSnapChance, 0, 1);
        CheckRange(file, "rules", "cascadeOilToBearingsChance", _engineeringRules.CascadeOilToBearingsChance, 0, 1);
        CheckRange(file, "rules", "cascadeTransFluidToTransChance", _engineeringRules.CascadeTransFluidToTransChance, 0, 1);

        var seen = new HashSet<OwnerArchetype>();
        foreach (var o in _engineeringRules.OwnerArchetypes)
        {
            if (!seen.Add(o.Archetype))
            {
                Error(file, $"Duplicate owner archetype '{o.Archetype}'.");
            }

            CheckRange(file, o.Archetype.ToString(), "annualMilesMin", o.AnnualMilesMin, 500, 100_000);
            CheckRange(file, o.Archetype.ToString(), "annualMilesMax", o.AnnualMilesMax, o.AnnualMilesMin, 100_000);
            CheckRange(file, o.Archetype.ToString(), "maintenanceCompliance", o.MaintenanceCompliance, 0, 1);
            CheckRange(file, o.Archetype.ToString(), "wearMultiplier", o.WearMultiplier, 0.1, 5);
            CheckRange(file, o.Archetype.ToString(), "rustExposure", o.RustExposure, 0.1, 5);
        }

        if (seen.Count != Enum.GetValues<OwnerArchetype>().Length)
        {
            Error(file, "ownerArchetypes must define every OwnerArchetype enum value.");
        }
    }

    private void ValidateSymptoms()
    {
        const string file = ContentDatabase.SymptomsFileName;
        CheckIds(file, "symptom", _symptoms.Symptoms);
        if (_symptoms.Symptoms.Count == 0)
        {
            Error(file, "At least one symptom is needed.");
        }

        var parts = _parts.Parts.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var s in _symptoms.Symptoms)
        {
            CheckName(file, s.Id, s.Name);
            CheckRange(file, s.Id, "baseClarity", s.BaseClarity, 0, 1);
            CheckRange(file, s.Id, "testDriveNoticeChance", s.TestDriveNoticeChance, 0, 1);
            CheckRange(file, s.Id, "auctionPreviewNoticeChance", s.AuctionPreviewNoticeChance, 0, 1);
            CheckRange(file, s.Id, "severity", s.Severity, 1, 3);
            if (s.PuddleColor is not ("none" or "oil" or "coolant" or "atf"))
            {
                Error(file, $"Symptom '{s.Id}' has invalid puddleColor '{s.PuddleColor}'.");
            }

            if (s.Candidates.Count == 0)
            {
                Error(file, $"Symptom '{s.Id}' needs at least one candidate part.");
            }

            foreach (var candidate in s.Candidates)
            {
                if (!parts.Contains(candidate.PartId))
                {
                    Error(file, $"Symptom '{s.Id}' references unknown partId '{candidate.PartId}'.");
                }

                CheckRange(file, s.Id, $"candidate.{candidate.PartId}.weight", candidate.Weight, 0.01, 10.0);
            }
        }
    }

    private void ValidateSegments()
    {
        const string file = ContentDatabase.SegmentsFileName;
        CheckIds(file, "segment", _segments.Segments);
        if (_segments.Segments.Count == 0)
        {
            Error(file, "At least one market segment is needed.");
        }

        // The sim sorts cars into these six by name, so each one has to be there and nothing else can be.
        var ids = _segments.Segments.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string id in Demographics.All.Where(id => !ids.Contains(id)))
        {
            Error(file, $"The '{id}' demographic is missing.");
        }

        foreach (var seg in _segments.Segments)
        {
            CheckName(file, seg.Id, seg.Name);
            if (!Demographics.All.Contains(seg.Id))
            {
                Error(file, $"Unknown demographic '{seg.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(seg.Wants) || string.IsNullOrWhiteSpace(seg.Car))
            {
                Error(file, $"Demographic '{seg.Id}' needs 'wants' and 'car' text.");
            }

            CheckRange(file, seg.Id, "buyerShare", seg.BuyerShare, 0.01, 1.0);
            CheckRange(file, seg.Id, "budgetFactor", seg.BudgetFactor, 0.3, 4.0);
            CheckRange(file, seg.Id, "supplyWeight", seg.SupplyWeight, 0.1, 10.0);
            CheckRange(file, seg.Id, "gasSensitivity", seg.GasSensitivity, -2.0, 2.0);
            CheckRange(file, seg.Id, "rateSensitivity", seg.RateSensitivity, -2.0, 2.0);
            if (seg.SeasonalWeights.Count != 12)
            {
                Error(file, $"Segment '{seg.Id}' must have exactly 12 seasonalWeights (Jan-Dec).");
            }
            else
            {
                for (int m = 0; m < 12; m++)
                {
                    CheckRange(file, seg.Id, $"seasonalWeights[{m}]", seg.SeasonalWeights[m], 0.7, 1.3);
                }
            }
        }
    }

    private void ValidateTimeline()
    {
        const string file = ContentDatabase.TimelineFileName;
        CheckIds(file, "macro keyframe", _timeline.Keyframes);
        if (_timeline.Keyframes.Count == 0)
        {
            Error(file, "At least one macro keyframe is needed.");
        }

        var seenMonths = new HashSet<(int Year, int Month)>();
        foreach (var k in _timeline.Keyframes)
        {
            CheckRange(file, k.Id, "year", k.Year, 1950, 2100);
            CheckRange(file, k.Id, "month", k.Month, 1, 12);
            if (!seenMonths.Add((k.Year, k.Month)))
            {
                Error(file, $"Duplicate keyframe date {k.Year}-{k.Month:00}.");
            }

            CheckRange(file, k.Id, "primeRate", k.PrimeRate, 0.01, 0.35);
            CheckRange(file, k.Id, "gasPriceIndex", k.GasPriceIndex, 0.4, 3.0);
            CheckRange(file, k.Id, "consumerConfidence", k.ConsumerConfidence, 0.4, 2.0);
            CheckRange(file, k.Id, "importTariffIndex", k.ImportTariffIndex, 0.5, 2.5);
        }
    }

    private void ValidatePartCategories()
    {
        const string file = ContentDatabase.PartCategoriesFileName;
        CheckIds(file, "part category", _partCategories.Categories);
        if (_partCategories.Categories.Count == 0)
        {
            Error(file, "At least one part category is needed.");
        }

        foreach (var cat in _partCategories.Categories)
        {
            CheckName(file, cat.Id, cat.Name);
            CheckRange(file, cat.Id, "baseLeadDays", cat.BaseLeadDays, 0, 14);
            CheckRange(file, cat.Id, "oilSensitivity", cat.OilSensitivity, -2.0, 2.0);
            CheckRange(file, cat.Id, "tariffSensitivity", cat.TariffSensitivity, -2.0, 2.0);
            CheckRange(file, cat.Id, "stockUnitCost", cat.StockUnitCost, 10, 10_000);
        }
    }

    private void Error(string file, string message) => _errors.Add(new ContentError(file, message));
}
