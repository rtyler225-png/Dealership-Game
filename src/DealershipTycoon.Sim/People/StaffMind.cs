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
    ShowingCar,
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

    /// <summary>Walking back to the job they left for a break (see <see cref="StaffMind.ResumeTask"/>).</summary>
    ReturningToJob,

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
    private readonly Queue<string> _repairsLeft = new();

    public required int StaffId { get; init; }

    /// <summary>Role id from roles.json.</summary>
    public required string Role { get; init; }

    public StaffTask Task { get; internal set; } = StaffTask.GoingToPost;

    public long TaskUntil { get; internal set; }

    /// <summary>When the current timed step (inspecting, a repair, detailing) began, for progress bars.</summary>
    public long TaskStarted { get; internal set; }

    /// <summary>The customer being helped (salesperson).</summary>
    public int CustomerId { get; internal set; }

    /// <summary>The car being sold, moved or reconditioned.</summary>
    public int CarId { get; internal set; }

    /// <summary>Where a porter is taking the car.</summary>
    public int TargetStallId { get; internal set; }

    /// <summary>The lift a recon tech is working at.</summary>
    public int LiftObjectId { get; internal set; }

    public NeedKind Need { get; internal set; }

    public long AgreedPrice { get; internal set; }

    /// <summary>The deal being negotiated (salesperson).</summary>
    public int DealId { get; internal set; }

    /// <summary>Recon report counters for the current car.</summary>
    public int DefectsFound { get; internal set; }

    public int DefectsFixed { get; internal set; }

    /// <summary>A timed job (a repair, an inspection) put on hold for a break; they come back to it.</summary>
    public StaffTask? ResumeTask { get; internal set; }

    /// <summary>Ticks of the held job still to do.</summary>
    internal long ResumeRemaining { get; set; }

    /// <summary>Ticks of the held job already done, for its progress bar.</summary>
    internal long ResumeElapsed { get; set; }

    /// <summary>Where they were standing for the held job.</summary>
    internal Grid.TileCoord ResumeTile { get; set; }

    /// <summary>Repairs left to do on the current recon car.</summary>
    public IReadOnlyCollection<string> RepairsLeft => _repairsLeft;

    internal Queue<string> MutableRepairsLeft => _repairsLeft;

    internal void Reset()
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
        ResumeTask = null;
        _repairsLeft.Clear();
    }
}

/// <summary>A staff member's lowest needs and breaks during one shift. Live only (logging and diagnosis).</summary>
public sealed class StaffShiftStats
{
    public double LowestBladder { get; internal set; } = 100;
    public double LowestHunger { get; internal set; } = 100;
    public double LowestEnergy { get; internal set; } = 100;
    public int Breaks { get; internal set; }
}
