using System.Text.RegularExpressions;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.State;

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
        IReadOnlyList<(string File, ScenarioDef Def)> scenarios)
    {
        _defects = defects;
        _floors = floors;
        _objects = objects;
        _rooms = rooms;
        _cars = cars;
        _traits = traits;
        _roles = roles;
        _balance = balance;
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
        ValidateScenarios();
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
        foreach (var trait in _traits.Traits)
        {
            CheckName(file, trait.Id, trait.Name);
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
        CheckRange(file, "auction", "lotsPerWeek", _balance.Auction.LotsPerWeek, 1, 100);
        CheckNotNegative(file, "auction", "buyerFee", _balance.Auction.BuyerFee);
        CheckRange(file, "auction", "rivalBidSpread", _balance.Auction.RivalBidSpread, 0, 0.5);
        CheckRange(file, "auction", "minRivals", _balance.Auction.MinRivals, 1, 8);
        CheckRange(file, "auction", "maxRivals", _balance.Auction.MaxRivals, _balance.Auction.MinRivals, 8);
        CheckRange(file, "auction", "openingShare", _balance.Auction.OpeningShare, 0.1, 1);
        CheckNotNegative(file, "auction", "inspectionCost", _balance.Auction.InspectionCost);
        var c = _balance.Customers;
        CheckRange(file, "customers", "baseArrivalsPerHour", c.BaseArrivalsPerHour, 0, 100);
        CheckRange(file, "customers", "maxOnLot", c.MaxOnLot, 0, 500);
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

    private void Error(string file, string message) => _errors.Add(new ContentError(file, message));
}
