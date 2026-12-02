namespace DealershipTycoon.Sim.People;

public enum StaffTask
{
    /// <summary>Walking in at the start of the shift, or to their usual spot.</summary>
    GoingToPost,

    Idle,

    /// <summary>Heading to a toilet, table or coffee machine.</summary>
    GoingToNeed,

    UsingNeed,

    // Salesperson
    GoingToCustomer,
    Talking,
    TestDrive,
    Negotiating,
    GoingToOffice,
    Signing,

    // Porter
    GoingToCar,
    Driving,

    // Recon tech
    GoingToLift,
    Inspecting,
    Repairing,
    Detailing,

    /// <summary>Going home.</summary>
    Leaving,
}

public enum NeedKind
{
    Energy,
    Hunger,
    Bladder,
}

/// <summary>What a staff member on the map is doing right now. Live only.</summary>
public sealed class StaffMind
{
    public required int StaffId { get; init; }

    /// <summary>Role id from roles.json.</summary>
    public required string Role { get; init; }

    public StaffTask Task { get; set; } = StaffTask.GoingToPost;

    public long TaskUntil { get; set; }

    /// <summary>When the current timed step (inspecting, a repair, detailing) began, for progress bars.</summary>
    public long TaskStarted { get; set; }

    /// <summary>The customer being helped (salesperson).</summary>
    public int CustomerId { get; set; }

    /// <summary>The car being sold, moved or reconditioned.</summary>
    public int CarId { get; set; }

    /// <summary>Where a porter is taking the car.</summary>
    public int TargetStallId { get; set; }

    /// <summary>The lift a recon tech is working at.</summary>
    public int LiftObjectId { get; set; }

    public NeedKind Need { get; set; }

    public long AgreedPrice { get; set; }

    /// <summary>The deal being negotiated (salesperson).</summary>
    public int DealId { get; set; }

    /// <summary>Recon report counters for the current car.</summary>
    public int DefectsFound { get; set; }

    public int DefectsFixed { get; set; }

    /// <summary>Repairs left to do on the current recon car.</summary>
    public Queue<string> RepairsLeft { get; } = new();

    public void Reset()
    {
        Task = StaffTask.Idle;
        CustomerId = 0;
        CarId = 0;
        TargetStallId = 0;
        LiftObjectId = 0;
        AgreedPrice = 0;
        DealId = 0;
        DefectsFound = 0;
        DefectsFixed = 0;
        RepairsLeft.Clear();
    }
}
