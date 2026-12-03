using System.Text.Json;
using System.Text.Json.Serialization;
using DealershipTycoon.Sim.Grid;

namespace DealershipTycoon.Sim.Content;

/// <summary>A problem found in a content file.</summary>
public sealed record ContentError(string File, string Message)
{
    public override string ToString() => $"{File}: {Message}";
}

public sealed class ContentLoadException : Exception
{
    public ContentLoadException(string source, IReadOnlyList<ContentError> errors)
        : base(BuildMessage(source, errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<ContentError> Errors { get; }

    private static string BuildMessage(string source, IReadOnlyList<ContentError> errors) =>
        $"Content in '{source}' has {errors.Count} error(s):{Environment.NewLine}"
        + string.Join(Environment.NewLine, errors.Select(e => "  - " + e));
}

/// <summary>
/// Every definition the game knows about (cars, objects, floors, rooms, traits, roles, balance numbers,
/// scenarios), loaded from the JSON files in game/data. Immutable once loaded.
/// </summary>
public sealed class ContentDatabase
{
    public const string FloorsFileName = "floors.json";
    public const string ObjectsFileName = "objects.json";
    public const string RoomsFileName = "rooms.json";
    public const string CarsFileName = "cars.json";
    public const string TraitsFileName = "traits.json";
    public const string RolesFileName = "roles.json";
    public const string BalanceFileName = "balance.json";
    public const string DefectsFileName = "defects.json";
    public const string NamesFileName = "names.json";
    public const string NationsFileName = "nations.json";
    public const string CompanyNamesFileName = "company_names.json";
    public const string BodyArchetypesFileName = "body_archetypes.json";
    public const string PartsFileName = "parts.json";
    public const string QuirkTemplatesFileName = "quirk_templates.json";
    public const string EngineeringRulesFileName = "engineering_rules.json";
    public const string SymptomsFileName = "symptoms.json";
    public const string SegmentsFileName = "segments.json";
    public const string TimelineFileName = "timeline_1985.json";
    public const string PartCategoriesFileName = "part_categories.json";
    public const string TrimsFileName = "trims.json";
    public const string ScenariosDirectory = "scenarios";

    /// <summary>JSON settings for content files: camelCase names, comments and trailing commas allowed, unknown fields rejected.</summary>
    public static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private ContentDatabase(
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
        IReadOnlyList<ScenarioDef> scenarios)
    {
        Trims = trims;
        Equipment = new Registry<EquipmentDef>(trims.Equipment);
        Names = names;
        Defects = new Registry<DefectDef>(defects.Defects);
        FloorTypes = new Registry<FloorTypeDef>(floors.FloorTypes);
        Objects = new Registry<ObjectDef>(objects.Objects);
        Rooms = new Registry<RoomDef>(rooms.Rooms);
        BodyTypes = new Registry<BodyTypeDef>(cars.BodyTypes);
        Brands = new Registry<BrandDef>(cars.Brands);
        PaintColors = new Registry<PaintColorDef>(cars.PaintColors);
        CarModels = new Registry<CarModelDef>(cars.Models);
        Traits = new Registry<TraitDef>(traits.Traits);
        Roles = new Registry<RoleDef>(roles.Roles);
        Balance = balance;
        Nations = new Registry<NationDef>(nations.Nations);
        NationNamePools = new Registry<NationNamePoolDef>(companyNames.Nations);
        ModelNamePools = new Registry<ModelNamePoolDef>(companyNames.ModelPools);
        RivalTowns = companyNames.RivalTowns;
        RivalBusinessTypes = companyNames.RivalBusinessTypes;
        BodyArchetypes = new Registry<BodyArchetypeDef>(bodyArchetypes.BodyArchetypes);
        VehicleSystems = new Registry<VehicleSystemDef>(parts.Systems);
        VehicleParts = new Registry<PartDef>(parts.Parts);
        QuirkTemplates = new Registry<QuirkTemplateDef>(quirkTemplates.Quirks);
        EngineeringRules = engineeringRules;
        Symptoms = new Registry<SymptomDef>(symptoms.Symptoms);
        Segments = new Registry<MarketSegmentDef>(segments.Segments);
        MacroTimeline = timeline.Keyframes.OrderBy(k => k.Year * 12 + k.Month).ToList();
        PartCategories = new Registry<PartCategoryDef>(partCategories.Categories);
        Scenarios = new Registry<ScenarioDef>(scenarios);
    }

    public Registry<FloorTypeDef> FloorTypes { get; }
    public Registry<ObjectDef> Objects { get; }
    public Registry<RoomDef> Rooms { get; }
    public Registry<BodyTypeDef> BodyTypes { get; }
    public Registry<BrandDef> Brands { get; }
    public Registry<PaintColorDef> PaintColors { get; }
    public Registry<CarModelDef> CarModels { get; }
    public Registry<TraitDef> Traits { get; }
    public Registry<RoleDef> Roles { get; }
    public BalanceDef Balance { get; }
    public Registry<DefectDef> Defects { get; }
    public NamesFile Names { get; }
    public Registry<NationDef> Nations { get; }
    public Registry<NationNamePoolDef> NationNamePools { get; }
    public Registry<ModelNamePoolDef> ModelNamePools { get; }
    public NamePartsDef RivalTowns { get; }
    public IReadOnlyList<string> RivalBusinessTypes { get; }
    public Registry<BodyArchetypeDef> BodyArchetypes { get; }
    public Registry<VehicleSystemDef> VehicleSystems { get; }
    public Registry<PartDef> VehicleParts { get; }
    public Registry<QuirkTemplateDef> QuirkTemplates { get; }
    public EngineeringRulesDef EngineeringRules { get; }
    public Registry<SymptomDef> Symptoms { get; }
    public Registry<MarketSegmentDef> Segments { get; }
    public IReadOnlyList<MacroKeyframeDef> MacroTimeline { get; }
    public Registry<PartCategoryDef> PartCategories { get; }
    public Registry<ScenarioDef> Scenarios { get; }

    /// <summary>Trim levels, badges and factory equipment (trims.json).</summary>
    public TrimsFile Trims { get; }

    public Registry<EquipmentDef> Equipment { get; }

    public FloorTypeHandle FloorHandle(string floorTypeId)
    {
        int index = FloorTypes.IndexOf(floorTypeId);
        if (index < 0)
        {
            throw new KeyNotFoundException($"Unknown floor type '{floorTypeId}'.");
        }

        return new FloorTypeHandle((ushort)(index + 1));
    }

    /// <summary>The floor type for a handle, or null for <see cref="FloorTypeHandle.None"/>.</summary>
    public FloorTypeDef? FloorType(FloorTypeHandle handle) => handle.IsNone ? null : FloorTypes[handle.Value - 1];

    /// <summary>Loads and validates all content. Throws <see cref="ContentLoadException"/> listing every problem found.</summary>
    public static ContentDatabase Load(IContentSource source)
    {
        var errors = new List<ContentError>();

        var floors = ReadFile<FloorsFile>(source, FloorsFileName, errors);
        var objects = ReadFile<ObjectsFile>(source, ObjectsFileName, errors);
        var rooms = ReadFile<RoomsFile>(source, RoomsFileName, errors);
        var cars = ReadFile<CarsFile>(source, CarsFileName, errors);
        var traits = ReadFile<TraitsFile>(source, TraitsFileName, errors);
        var roles = ReadFile<RolesFile>(source, RolesFileName, errors);
        var balance = ReadFile<BalanceDef>(source, BalanceFileName, errors);
        var defects = ReadFile<DefectsFile>(source, DefectsFileName, errors);
        var names = ReadFile<NamesFile>(source, NamesFileName, errors);
        var nations = ReadFile<NationsFile>(source, NationsFileName, errors);
        var companyNames = ReadFile<CompanyNamesFile>(source, CompanyNamesFileName, errors);
        var bodyArchetypes = ReadFile<BodyArchetypesFile>(source, BodyArchetypesFileName, errors);
        var parts = ReadFile<PartsFile>(source, PartsFileName, errors);
        var quirkTemplates = ReadFile<QuirkTemplatesFile>(source, QuirkTemplatesFileName, errors);
        var engineeringRules = ReadFile<EngineeringRulesDef>(source, EngineeringRulesFileName, errors);
        var symptoms = ReadFile<SymptomsFile>(source, SymptomsFileName, errors);
        var segments = ReadFile<SegmentsFile>(source, SegmentsFileName, errors);
        var timeline = ReadFile<TimelineFile>(source, TimelineFileName, errors);
        var partCategories = ReadFile<PartCategoriesFile>(source, PartCategoriesFileName, errors);
        var trims = ReadFile<TrimsFile>(source, TrimsFileName, errors);

        var scenarios = new List<(string File, ScenarioDef Def)>();
        foreach (string file in source.ListFiles(ScenariosDirectory).Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
        {
            var scenario = ReadFile<ScenarioDef>(source, file, errors);
            if (scenario is not null)
            {
                scenarios.Add((file, scenario));
            }
        }

        if (errors.Count > 0)
        {
            throw new ContentLoadException(source.Description, errors);
        }

        var validator = new ContentValidator(
            floors!,
            objects!,
            rooms!,
            cars!,
            traits!,
            roles!,
            balance!,
            defects!,
            names!,
            nations!,
            companyNames!,
            bodyArchetypes!,
            parts!,
            quirkTemplates!,
            engineeringRules!,
            symptoms!,
            segments!,
            timeline!,
            partCategories!,
            trims!,
            scenarios);
        try
        {
            validator.Validate(errors);
        }
        catch (NullReferenceException)
        {
            // JSON allows an explicit `null` where a list or object is expected; report it instead of crashing.
            errors.Add(new ContentError("(content)", "A value that must be a list, object or text is set to null."));
        }
        if (errors.Count > 0)
        {
            throw new ContentLoadException(source.Description, errors);
        }

        return new ContentDatabase(
            floors!,
            objects!,
            rooms!,
            cars!,
            traits!,
            roles!,
            balance!,
            defects!,
            names!,
            nations!,
            companyNames!,
            bodyArchetypes!,
            parts!,
            quirkTemplates!,
            engineeringRules!,
            symptoms!,
            segments!,
            timeline!,
            partCategories!,
            trims!,
            scenarios.Select(s => s.Def).ToList());
    }

    private static T? ReadFile<T>(IContentSource source, string file, List<ContentError> errors)
        where T : class
    {
        if (!source.Exists(file))
        {
            errors.Add(new ContentError(file, "File is missing."));
            return null;
        }

        try
        {
            var value = JsonSerializer.Deserialize<T>(source.ReadText(file), JsonOptions);
            if (value is null)
            {
                errors.Add(new ContentError(file, "File is empty or null."));
            }

            return value;
        }
        catch (JsonException ex)
        {
            string where = ex.LineNumber is long line ? $"line {line + 1}" : "unknown line";
            string path = string.IsNullOrEmpty(ex.Path) ? string.Empty : $" at {ex.Path}";
            errors.Add(new ContentError(file, $"{where}{path}: {FirstSentence(ex.Message)}"));
            return null;
        }
        catch (IOException ex)
        {
            errors.Add(new ContentError(file, $"Could not read file: {ex.Message}"));
            return null;
        }
    }

    // System.Text.Json repeats the path and line in its messages; keep only the explanation.
    private static string FirstSentence(string message)
    {
        int cut = message.IndexOf(" Path: ", StringComparison.Ordinal);
        return cut > 0 ? message[..cut] : message;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            WriteIndented = true,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
