namespace DealershipTycoon.Sim.People;

public enum PersonRoleTag
{
    Staff,
    Candidate,
    Customer,
    RivalOwner,
    PriorOwner,
}

/// <summary>One vehicle transaction in a person's ownership history (purchase, store loan, trade-in, or repossession).</summary>
public sealed record CarOwnershipRecord(
    int CarId,
    string CarDescription,
    string ModelId,
    int AcquiredDay,
    int? DisposedDay,
    string How,
    long Price);

/// <summary>
/// Persistent biographical record for an individual in the dealership world (employee, candidate, rival dealer
/// owner, or customer), linking personal demographics with vehicle ownership history.
/// </summary>
public sealed class PersonProfile
{
    private readonly List<CarOwnershipRecord> _ownershipHistory = [];

    public required int Id { get; init; }

    public required string Name { get; init; }

    public PersonRoleTag Role { get; internal set; }

    public required int BirthYear { get; init; }

    public required long AnnualIncome { get; init; }

    public required string Occupation { get; init; }

    public required string Hometown { get; init; }

    public int CreditScore { get; internal set; } = 680;

    public string RivalDealerId { get; init; } = string.Empty;

    public IReadOnlyList<CarOwnershipRecord> OwnershipHistory => _ownershipHistory;

    internal List<CarOwnershipRecord> MutableOwnershipHistory => _ownershipHistory;

    public int Age(int currentYear) => Math.Max(18, currentYear - BirthYear);
}
