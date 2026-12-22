namespace DealershipTycoon.Sim.Events;

public sealed record ReconQueued(long Tick, int CarId, bool FullInspection) : SimEvent(Tick);

public sealed record StaffHired(long Tick, int StaffId, string Name, string Role) : SimEvent(Tick);

public sealed record CandidateInterviewed(long Tick, int CandidateId, string Name) : SimEvent(Tick);

public sealed record StaffSkillImproved(long Tick, int StaffId, string Name, int NewSkill) : SimEvent(Tick);

public sealed record StaffLeft(long Tick, int StaffId, string Name, bool Quit, string Reason) : SimEvent(Tick);

public sealed record CandidatesPosted(long Tick, int Count) : SimEvent(Tick);

/// <summary>A test drive turned up a problem nobody knew about.</summary>
public sealed record DefectFoundOnTestDrive(long Tick, int CarId, string DefectName) : SimEvent(Tick);

/// <summary>A salesperson sat down to negotiate. The player can take over until it closes.</summary>
public sealed record DealStarted(long Tick, int DealId, int CarId) : SimEvent(Tick);

/// <summary>A salesperson and customer couldn't agree.</summary>
public sealed record DealFellThrough(long Tick, int CarId, string Reason) : SimEvent(Tick);

public sealed record ReconFinished(long Tick, int CarId, int DefectsFound, int DefectsFixed, long Spent, long OldPrice = 0, long NewPrice = 0,
    bool Cleaned = false) : SimEvent(Tick);

/// <summary>A staff member is struggling with a need the building can't meet (no restroom, no break room).</summary>
public sealed record StaffNeedUnmet(long Tick, int StaffId, string Name, string What) : SimEvent(Tick);

/// <summary>A staff member ended the day worn out; after <paramref name="DaysLeft"/> more like it they quit.</summary>
public sealed record StaffHadBadDay(long Tick, int StaffId, string Name, string Why, int DaysLeft) : SimEvent(Tick);

/// <summary>A bill or projected repair advantage triggered a review before parts were ordered.</summary>
public sealed record ReconApprovalNeeded(long Tick, int CarId, long EstimatedCost, long RetailValue,
    long? RepairAdvantage = null, long? MinimumAdvantage = null) : SimEvent(Tick);

/// <summary>Shop diagnosis/repair verified and recorded a model-wide KnownIssue quirk.</summary>
public sealed record KnownIssueDiscovered(long Tick, string QuirkId, string Name) : SimEvent(Tick);
