namespace DealershipTycoon.Sim.Catalog;

/// <summary>
/// The procedural automotive world generated for a single career from <see cref="CareerSeed"/>.
/// Persisted in <see cref="State.SimState"/> via deterministic seed + known issues log.
/// </summary>
public sealed class WorldCatalog
{
    private readonly Dictionary<string, Manufacturer> _manufacturers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, EngineFamily> _engines = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TransmissionFamily> _transmissions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ChassisPlatform> _chassis = new(StringComparer.Ordinal);
    private readonly Dictionary<string, VehicleModel> _models = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ModelYearSpec> _specs = new(StringComparer.Ordinal);
    private readonly Dictionary<(string ModelId, int Year), ModelYearSpec> _specsByModelYear = [];
    private readonly Dictionary<string, CatalogQuirk> _quirks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, KnownIssueRecord> _knownIssues = new(StringComparer.Ordinal);

    private readonly List<Manufacturer> _manufacturerList = [];
    private readonly List<VehicleModel> _modelList = [];
    private readonly List<ModelYearSpec> _specList = [];
    private readonly List<CatalogQuirk> _quirkList = [];

    public WorldCatalog(ulong careerSeed, int currentIndustryYear, CareerNaming naming = CareerNaming.Legacy)
    {
        CareerSeed = careerSeed;
        CurrentIndustryYear = currentIndustryYear;
        Naming = naming;
    }

    public ulong CareerSeed { get; }
    public CareerNaming Naming { get; }

    public int CurrentIndustryYear { get; internal set; }

    public IReadOnlyList<Manufacturer> Manufacturers => _manufacturerList;
    public IReadOnlyDictionary<string, EngineFamily> Engines => _engines;
    public IReadOnlyDictionary<string, TransmissionFamily> Transmissions => _transmissions;
    public IReadOnlyDictionary<string, ChassisPlatform> Chassis => _chassis;
    public IReadOnlyList<VehicleModel> Models => _modelList;
    public IReadOnlyList<ModelYearSpec> ModelYearSpecs => _specList;
    public IReadOnlyList<CatalogQuirk> Quirks => _quirkList;
    public IReadOnlyDictionary<string, KnownIssueRecord> KnownIssues => _knownIssues;

    public Manufacturer? FindManufacturer(string id) => _manufacturers.GetValueOrDefault(id);
    public EngineFamily? FindEngine(string id) => _engines.GetValueOrDefault(id);
    public TransmissionFamily? FindTransmission(string id) => _transmissions.GetValueOrDefault(id);
    public ChassisPlatform? FindChassis(string id) => _chassis.GetValueOrDefault(id);
    public VehicleModel? FindModel(string id) => _models.GetValueOrDefault(id);
    public ModelYearSpec? FindSpec(string id) => _specs.GetValueOrDefault(id);
    public IEnumerable<VehicleModel> GenerationsOf(VehicleModel model) => _modelList
        .Where(m => m.ManufacturerId == model.ManufacturerId && m.BodyType == model.BodyType
            && string.Equals(m.Name, model.Name, StringComparison.OrdinalIgnoreCase))
        .OrderBy(m => m.FirstYear);
    /// <summary>The base trim of a model year.</summary>
    public ModelYearSpec? FindSpec(string modelId, int year) => _specsByModelYear.GetValueOrDefault((modelId, year));

    /// <summary>Every trim of a model year, base first.</summary>
    public IEnumerable<ModelYearSpec> TrimsOf(string modelId, int year) =>
        _specList.Where(s => s.ModelId == modelId && s.Year == year).OrderBy(s => s.TrimLevel).ThenBy(s => s.SportTrim);
    public CatalogQuirk? FindQuirk(string id) => _quirks.GetValueOrDefault(id);

    public bool IsKnownIssue(string quirkId) => _knownIssues.ContainsKey(quirkId);

    public IEnumerable<ModelYearSpec> SpecsUpTo(int maxYear, int minYear = 1970) =>
        _specList.Where(s => s.Year >= minYear && s.Year <= maxYear);

    public IEnumerable<CatalogQuirk> QuirksForSpec(ModelYearSpec spec) =>
        _quirkList.Where(q =>
            spec.Year >= q.StartYear && spec.Year <= q.EndYear
            && (q.TargetFamilyId == spec.EngineId || q.TargetFamilyId == spec.TransmissionId || q.TargetFamilyId == spec.ChassisId));

    internal void AddManufacturer(Manufacturer maker)
    {
        _manufacturers.Add(maker.Id, maker);
        _manufacturerList.Add(maker);
    }

    internal void AddEngine(EngineFamily engine) => _engines.Add(engine.Id, engine);

    internal void AddTransmission(TransmissionFamily transmission) => _transmissions.Add(transmission.Id, transmission);

    internal void AddChassis(ChassisPlatform chassis) => _chassis.Add(chassis.Id, chassis);

    internal void AddModel(VehicleModel model)
    {
        _models.Add(model.Id, model);
        _modelList.Add(model);
    }

    internal void AddSpec(ModelYearSpec spec)
    {
        _specs.Add(spec.Id, spec);
        _specsByModelYear.TryAdd((spec.ModelId, spec.Year), spec); // the base trim comes first
        _specList.Add(spec);
    }

    internal void AddQuirk(CatalogQuirk quirk)
    {
        _quirks.Add(quirk.Id, quirk);
        _quirkList.Add(quirk);
    }

    internal void MarkBulletin(string quirkId, int day)
    {
        if (_knownIssues.TryGetValue(quirkId, out var existing)) existing.Source = IssueDiscoverySource.TradeBulletin;
        else _knownIssues[quirkId] = new KnownIssueRecord(quirkId, IssueDiscoverySource.TradeBulletin, day, 0);
    }

    internal void RestoreKnownIssue(string quirkId, IssueDiscoverySource source, int day, int cases) =>
        _knownIssues[quirkId] = new KnownIssueRecord(quirkId, source, day, cases);

    internal void RecordKnownIssue(string quirkId, IssueDiscoverySource source, int day)
    {
        if (_knownIssues.TryGetValue(quirkId, out var existing))
        {
            existing.ObservedCases++;
            if (source == IssueDiscoverySource.TradeBulletin)
            {
                existing.Source = IssueDiscoverySource.TradeBulletin;
            }
        }
        else
        {
            _knownIssues[quirkId] = new KnownIssueRecord(quirkId, source, day, 1);
        }
    }
}
