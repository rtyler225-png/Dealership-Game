using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Staff at work. Everyone comes in when the store opens and goes home after it closes, gets tired, hungry
/// and needs the restroom, and uses the break room and restroom when there is one. Salespeople take waiting
/// customers on test drives, negotiate and sign deals; porters drive cars between stalls; recon techs
/// inspect, repair and detail cars on the lift.
/// </summary>
internal sealed class StaffSystem : ISimSystem
{
    private const int ThoughtTicks = SimTime.TicksPerMinute * 15;

    /// <summary>How much earlier than the usual need threshold idle staff take a break before their next job.</summary>
    private const double IdleTopUpMargin = 15;

    /// <summary>How far under the usual need threshold someone in the middle of a timed job steps away for a break.</summary>
    private const double JobBreakMargin = 15;

    private readonly HashSet<(int StaffId, NeedKind Need, int Day)> _complained = [];
    private readonly Dictionary<int, StaffTask> _lastTask = [];

    public void Tick(Simulation sim)
    {
        ManageShifts(sim);

        foreach (var staff in sim.State.Staff.ToList())
        {
            if (sim.FindPerson(staff.PersonId) is not { Staff: { } mind } person)
            {
                continue;
            }

            // Needs only run down while they are at something: on a break, or walking anywhere, the clock stops on
            // them. People walk at an on-screen pace while the game clock runs fast, so a walk across a big lot takes
            // an hour of game time; counting that against their needs left staff in large stores worn out by the
            // walking alone (Build 58 log: 40-120 m walks taking 30-100 game minutes each).
            if (mind.Task is not (StaffTask.GoingToNeed or StaffTask.UsingNeed or StaffTask.Leaving) && !person.IsMoving)
            {
                DecayNeeds(sim, staff);
            }

            Update(sim, staff, person, mind);
            TrackShift(sim, staff, person, mind);
        }

        if (sim.PorterJobs.Count > 0 && !sim.StaffOnShift("porter").Any())
        {
            sim.FlushPorterJobs();
        }

        // Cars waiting off-site are delivered as soon as a stall frees up.
        if (sim.Clock.Tick % SimTime.TicksPerMinute == 0)
        {
            foreach (var car in sim.Cars.Values.Where(c => c.Status == CarStatus.AwaitingStall).OrderBy(c => c.Id).ToList())
            {
                if (sim.FreeStallFor(car) is not { } stall)
                {
                    break;
                }

                sim.ParkCar(car, stall);
            }
        }
    }

    /// <summary>Logs task changes with needs, and keeps today's lowest needs and break count.</summary>
    private void TrackShift(Simulation sim, StaffMember staff, Person person, StaffMind mind)
    {
        var stats = sim.StaffShifts.TryGetValue(staff.Id, out var s) ? s : sim.StaffShifts[staff.Id] = new StaffShiftStats();
        stats.LowestBladder = Math.Min(stats.LowestBladder, staff.Bladder);
        stats.LowestHunger = Math.Min(stats.LowestHunger, staff.Hunger);
        stats.LowestEnergy = Math.Min(stats.LowestEnergy, staff.Energy);
        if (mind.Task == StaffTask.Idle)
        {
            stats.IdleTicks++;
        }
        if (_lastTask.TryGetValue(staff.Id, out var last) && last == mind.Task)
        {
            return;
        }

        _lastTask[staff.Id] = mind.Task;
        if (mind.Task == StaffTask.UsingNeed)
        {
            stats.Breaks++;
        }

        double walkMeters = person.IsMoving ? WalkLength(person) : 0;
        if (walkMeters > 0)
        {
            stats.WalkCount++;
            stats.WalkMeters += walkMeters;
            if (walkMeters > stats.MaxWalkMeters) stats.MaxWalkMeters = walkMeters;
        }

        string job = mind.CarId != 0 ? $", car #{mind.CarId}" : mind.CustomerId != 0 ? $", customer #{mind.CustomerId}" : string.Empty;
        string need = mind.Task is StaffTask.GoingToNeed or StaffTask.UsingNeed ? $" ({mind.Need})" : string.Empty;
        string held = mind.ResumeTask is { } resume ? $", {resume} on hold" : string.Empty;
        string walking = person.IsMoving ? $", walking {walkMeters:0} m" : string.Empty;
        sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Staff,
            $"{staff.Name} ({staff.Role}) {last} -> {mind.Task}{need}{job}{held}{walking}. {NeedsText(staff)}");
    }

    /// <summary>Metres left on someone's current walk.</summary>
    internal static double WalkLength(Person person)
    {
        double total = 0;
        var from = person.Position;
        for (int i = person.PathIndex; i < person.Path.Count; i++)
        {
            var to = new WorldPos(person.Path[i].X + 0.5, person.Path[i].Y + 0.5);
            total += Math.Sqrt(from.DistanceSquaredTo(to));
            from = to;
        }

        return total;
    }

    internal static string NeedsText(StaffMember staff) => $"Bladder {staff.Bladder:0}, hunger {staff.Hunger:0}, energy {staff.Energy:0}";

    internal static double WalkSpeed(ContentDatabase content, StaffMember staff)
    {
        double baseSpeed = content.Balance.Customers.WalkMetersPerTick * (1.2 + 0.3 * staff.NeedFactor);
        return staff.Role == "porter"
            ? baseSpeed * Math.Clamp(0.85 + 0.3 * (staff.DrivingSkill / 100.0) + staff.Modifier(content, TraitModifiers.WorkSpeed), 0.80, 1.5)
            : baseSpeed;
    }

    // ------------------------------------------------------------------ shifts

    private static void ManageShifts(Simulation sim)
    {
        bool open = sim.IsStoreOpen;
        foreach (var staff in sim.State.Staff)
        {
            var person = sim.FindPerson(staff.PersonId);
            if (open && person is null)
            {
                ClockIn(sim, staff);
            }
            else if (!open && person?.Staff is { } mind
                     && mind.Task is StaffTask.Idle or StaffTask.GoingToPost or StaffTask.GoingToNeed or StaffTask.UsingNeed or StaffTask.ReturningToJob)
            {
                if (mind.ResumeTask is not null && mind.LiftObjectId != 0)
                {
                    // A stopped repair keeps its remaining work even when the technician goes home from a break.
                    sim.FreeLift(mind.LiftObjectId);
                }

                GoHome(sim, person, mind);
            }
        }
    }

    internal static void ClockIn(Simulation sim, StaffMember staff)
    {
        var entrance = StaffEntrance(sim);
        var person = sim.AddPerson(PersonKind.Staff, entrance.Center);
        person.Staff = new StaffMind { StaffId = staff.Id, Role = staff.Role };
        staff.PersonId = person.Id;
        staff.StartShift();
        sim.StaffShifts[staff.Id] = new StaffShiftStats();
        sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Staff, $"{staff.Name} ({staff.Role}) clocked in. {NeedsText(staff)}");
        GoToPost(sim, person, person.Staff);
    }

    private static TileCoord StaffEntrance(Simulation sim)
    {
        var lot = sim.World.LotBounds;
        int y = Math.Min(sim.World.Height - 1, lot.Bottom);
        var nav = sim.NavOn(0);
        int center = lot.X + lot.Width / 2;
        for (int offset = 0; offset < lot.Width; offset++)
        {
            foreach (int x in new[] { center - offset, center + offset })
            {
                var tile = new TileCoord(x, y);
                if (nav.IsWalkable(tile))
                {
                    return tile;
                }
            }
        }

        return new TileCoord(center, y);
    }

    private static void GoHome(Simulation sim, Person person, StaffMind mind)
    {
        mind.Reset();
        mind.Task = StaffTask.Leaving;
        person.OnMap = true;
        if (!sim.WalkTo(person, StaffEntrance(sim)))
        {
            person.StopMoving();
        }
    }

    private static void GoToPost(Simulation sim, Person person, StaffMind mind)
    {
        mind.Task = StaffTask.GoingToPost;
        var post = PostFor(sim, mind.Role, person);
        if (post is not { } tile || !sim.WalkTo(person, tile))
        {
            person.StopMoving();
        }
    }

    /// <summary>Where someone waits when there's nothing to do: salespeople in the showroom, techs in the recon bay, porters by the stalls.</summary>
    private static TileCoord? PostFor(Simulation sim, string role, Person person)
    {
        var rng = sim.State.Random;
        var nav = sim.NavOn(0);
        var rooms = sim.RoomsOn(0);
        string? roomType = role switch
        {
            "salesperson" => "showroom",
            "recon_tech" => "recon_bay",
            _ => null,
        };

        var candidates = new List<TileCoord>();
        if (roomType is not null)
        {
            candidates.AddRange(rooms.RoomsOfType(roomType).SelectMany(r => r.Tiles).Where(nav.IsWalkable));
        }

        if (candidates.Count == 0)
        {
            // Near the stalls, or the middle of the lot.
            var stalls = sim.World.Ground.Stalls.ToList();
            var lot = sim.World.LotBounds;
            var center = stalls.Count > 0
                ? new WorldPos(stalls.Average(s => s.Center.X), stalls.Average(s => s.Center.Y))
                : new WorldPos(lot.X + lot.Width / 2.0, lot.Y + lot.Height / 2.0);
            for (int dx = -4; dx <= 4; dx++)
            {
                for (int dy = -4; dy <= 4; dy++)
                {
                    var tile = new TileCoord((int)center.X + dx, (int)center.Y + dy);
                    if (nav.IsWalkable(tile) && sim.World.Ground.StallIdAt(tile) == 0)
                    {
                        candidates.Add(tile);
                    }
                }
            }
        }

        return candidates.Count == 0 ? null : candidates[rng.NextInt(candidates.Count)];
    }

    // ------------------------------------------------------------------ needs

    private static void DecayNeeds(Simulation sim, StaffMember staff)
    {
        var balance = sim.Content.Balance.Staff;
        double drain = Math.Clamp(1 + staff.Modifier(sim.Content, TraitModifiers.NeedDrain), 0.75, 1.25);
        staff.Energy = Math.Max(0, staff.Energy - balance.EnergyPerHour * drain / SimTime.TicksPerHour);
        staff.Hunger = Math.Max(0, staff.Hunger - balance.HungerPerHour * drain / SimTime.TicksPerHour);
        staff.Bladder = Math.Max(0, staff.Bladder - balance.BladderPerHour / SimTime.TicksPerHour);
    }

    /// <param name="topUp">Free to take a break: go a little early rather than run out in the middle of the next job.</param>
    private bool TryMeetNeed(Simulation sim, StaffMember staff, Person person, StaffMind mind, bool topUp = false)
    {
        double threshold = sim.Content.Balance.Staff.NeedThreshold + (topUp ? IdleTopUpMargin : 0);
        (NeedKind Need, double Value)[] needs =
        [
            (NeedKind.Bladder, staff.Bladder),
            (NeedKind.Hunger, staff.Hunger),
            (NeedKind.Energy, staff.Energy),
        ];
        var lowest = needs.OrderBy(n => n.Value).First();
        if (lowest.Value >= threshold)
        {
            return false;
        }

        var (tag, roomType, label) = lowest.Need switch
        {
            NeedKind.Bladder => ("toilet", "restroom", "a restroom"),
            NeedKind.Hunger => ("table", "break_room", "a break room"),
            _ => ("coffee_machine", "break_room", "a coffee machine"),
        };

        var rooms = sim.RoomsOn(0);
        var nav = sim.NavOn(0);
        var targets = sim.World.Ground.Objects
            .Where(o => sim.Content.Objects.TryGet(o.DefId, out var def) && def.Tags.Contains(tag)
                && rooms.RoomAt(new TileCoord(o.Footprint.X, o.Footprint.Y))?.TypeId == roomType)
            .OrderBy(o => new WorldPos(o.Footprint.X, o.Footprint.Y).DistanceSquaredTo(person.Position));

        bool anyTarget = false;
        foreach (var target in targets)
        {
            anyTarget = true;
            var around = Around(target.Footprint);
            if (nav.NearestOpen(around, person.Position, NavMode.Walk) is { } spot && sim.WalkTo(person, spot))
            {
                mind.Task = StaffTask.GoingToNeed;
                mind.Need = lowest.Need;
                return true;
            }
        }

        // Nothing to use: complain once a day, and keep working worse.
        if (_complained.Add((staff.Id, lowest.Need, sim.Today)))
        {
            string first = staff.Name.Split(' ')[0];
            person.Think(lowest.Need switch
            {
                NeedKind.Bladder => "We need a restroom!",
                NeedKind.Hunger => "Nowhere to eat lunch...",
                _ => "I need coffee...",
            }, sim.Clock.Tick + ThoughtTicks, false);
            sim.Publish(new StaffNeedUnmet(sim.Clock.Tick, staff.Id, staff.Name, anyTarget
                ? $"{first} can't get into {label.Replace("a ", "the ")}: check nothing blocks its door"
                : $"{first} needs {label}"));
        }

        return false;
    }

    private static List<TileCoord> Around(TileRect r)
    {
        var around = new List<TileCoord>();
        for (int x = r.X - 1; x <= r.Right; x++)
        {
            around.Add(new TileCoord(x, r.Y - 1));
            around.Add(new TileCoord(x, r.Bottom));
        }

        for (int y = r.Y; y < r.Bottom; y++)
        {
            around.Add(new TileCoord(r.X - 1, y));
            around.Add(new TileCoord(r.Right, y));
        }

        return around;
    }

    // ------------------------------------------------------------------ per-person update

    private void Update(Simulation sim, StaffMember staff, Person person, StaffMind mind)
    {
        long now = sim.Clock.Tick;
        var content = sim.Content;
        double speed = staff.WorkSpeed(content);
        double walk = WalkSpeed(content, staff);

        switch (mind.Task)
        {
            case StaffTask.GoingToPost:
                // Heading back after a job: if they need a break, go there now rather than via their post.
                if (now % SimTime.TicksPerMinute == 0 && TryMeetNeed(sim, staff, person, mind))
                {
                    break;
                }

                bool canTakeWorkOnTheWay = mind.Role == "salesperson" || mind.Role == "porter" && sim.PorterJobs.Count > 0;
                if (canTakeWorkOnTheWay && now % SimTime.TicksPerMinute == 0 && FindWork(sim, person, mind)) break;

                if (person.Advance(walk))
                {
                    mind.Task = StaffTask.Idle;
                }

                break;

            case StaffTask.Idle:
                if (now < mind.TaskUntil)
                {
                    break;
                }

                if (!TryMeetNeed(sim, staff, person, mind, topUp: true) && !FindWork(sim, person, mind))
                {
                    // Look again in a minute.
                    mind.TaskUntil = now + SimTime.TicksPerMinute;
                }

                break;

            case StaffTask.GoingToNeed:
                if (person.Advance(walk))
                {
                    mind.Task = StaffTask.UsingNeed;
                    mind.TaskUntil = now + SimTime.TicksPerMinute * mind.Need switch
                    {
                        NeedKind.Bladder => 6,
                        NeedKind.Hunger => 20,
                        _ => 5,
                    };
                }

                break;

            case StaffTask.UsingNeed:
                if (now >= mind.TaskUntil)
                {
                    switch (mind.Need)
                    {
                        case NeedKind.Bladder: staff.Bladder = 100; break;
                        // Every break room has a coffee machine: lunch includes a coffee.
                        case NeedKind.Hunger: staff.Hunger = 100; staff.Energy = Math.Min(100, staff.Energy + 50); break;
                        default: staff.Energy = Math.Min(100, staff.Energy + 50); break;
                    }

                    if (mind.ResumeTask is not null)
                    {
                        mind.Task = StaffTask.ReturningToJob;
                        if (!sim.WalkTo(person, mind.ResumeTile))
                        {
                            person.StopMoving();
                        }
                    }
                    else
                    {
                        GoToPost(sim, person, mind);
                    }
                }

                break;

            case StaffTask.ReturningToJob:
                if (person.Advance(walk) && mind.ResumeTask is { } job)
                {
                    mind.Task = job;
                    mind.TaskUntil = now + mind.ResumeRemaining;
                    mind.TaskStarted = now - mind.ResumeElapsed;
                    mind.ResumeTask = null;
                    person.Think("Back to it", now + ThoughtTicks);
                }

                break;

            case StaffTask.Leaving:
                if (person.Advance(walk))
                {
                    sim.RemovePerson(person);
                    staff.PersonId = 0;
                }

                break;

            default:
                if (TryTakeJobBreak(sim, staff, person, mind, now))
                {
                    break;
                }

                switch (mind.Role)
                {
                    case "salesperson":
                        SalesWork.Update(sim, staff, person, mind, walk, speed);
                        break;
                    case "porter":
                        PorterWork.Update(sim, staff, person, mind, walk);
                        break;
                    case "recon_tech":
                        ReconWork.Update(sim, staff, person, mind, walk, speed);
                        break;
                }

                break;
        }
    }

    /// <summary>
    /// In the middle of a long timed job (an inspection, a repair, cleaning) and running low: put the job on hold,
    /// take the break, and come back to finish it. Without this a tech on a long car could go all day without one.
    /// </summary>
    private bool TryTakeJobBreak(Simulation sim, StaffMember staff, Person person, StaffMind mind, long now)
    {
        if (mind.Task is not (StaffTask.Inspecting or StaffTask.Repairing or StaffTask.Detailing)
            || now >= mind.TaskUntil
            || now % SimTime.TicksPerMinute != 0
            || staff.LowestNeed >= sim.Content.Balance.Staff.NeedThreshold - JobBreakMargin)
        {
            return false;
        }

        var job = mind.Task;
        mind.ResumeTask = job;
        mind.ResumeRemaining = mind.TaskUntil - now;
        mind.ResumeElapsed = now - mind.TaskStarted;
        mind.ResumeTile = TileCoord.FromWorld(person.Position);
        if (TryMeetNeed(sim, staff, person, mind))
        {
            return true;
        }

        mind.ResumeTask = null;
        mind.Task = job;
        return false;
    }

    private static bool FindWork(Simulation sim, Person person, StaffMind mind) => mind.Role switch
    {
        "salesperson" => SalesWork.TryStart(sim, person, mind),
        "porter" => PorterWork.TryStart(sim, person, mind),
        "recon_tech" => ReconWork.TryStart(sim, person, mind),
        _ => false,
    };

    internal static void BackToPost(Simulation sim, Person person, StaffMind mind)
    {
        mind.Reset();
        person.OnMap = true;
        if (!sim.IsStoreOpen)
        {
            GoHome(sim, person, mind);
        }
        else if (mind.Role == "porter" && sim.PorterJobs.Count > 0)
        {
            person.StopMoving();
            mind.Task = StaffTask.Idle;
        }
        else
        {
            GoToPost(sim, person, mind);
        }
    }
}

/// <summary>Daily wages, end-of-day morale and quitting, and the weekly hiring list.</summary>
internal static class StaffPayroll
{
    public static long PayDay(Simulation sim)
    {
        // Wages are paid for days the store was open.
        long total = 0;
        if (sim.Today > 0 && sim.State.StoreHours.OpenDays.Contains(sim.Calendar.DayOfWeekOf(sim.Today - 1)))
        {
            foreach (var staff in sim.State.Staff)
            {
                total += staff.DailyWage;
            }

            sim.Pay(LedgerCategory.Wages, total, $"Wages ({sim.State.Staff.Count} staff)");
        }

        CheckMorale(sim);
        if (sim.Clock.DayOfWeek == DayOfWeek.Monday)
        {
            PostCandidates(sim);
        }

        return total;
    }

    private static void CheckMorale(Simulation sim)
    {
        var balance = sim.Content.Balance.Staff;
        foreach (var staff in sim.State.Staff.ToList())
        {
            bool bad = staff.LowestNeed < 10;
            if (sim.StaffShifts.TryGetValue(staff.Id, out var shift))
            {
                sim.Log.Write(sim.Clock.Tick, SimLog.Categories.Needs,
                    $"{staff.Name} ({staff.Role}) end of day: {NeedsTextOf(staff)}. Lowest today: bladder {shift.LowestBladder:0}, hunger "
                    + $"{shift.LowestHunger:0}, energy {shift.LowestEnergy:0}. Breaks taken: {shift.Breaks}. "
                    + $"Walks: {shift.WalkCount} ({shift.WalkMeters:0}m, max {shift.MaxWalkMeters:0}m), idle {shift.IdleTicks / (double)SimTime.TicksPerHour:0.0}h."
                    + $"{(bad ? " BAD DAY." : string.Empty)}");
                sim.StaffShifts.Remove(staff.Id);
            }

            staff.BadDays = bad ? staff.BadDays + 1 : Math.Max(0, staff.BadDays - 1);
            if (staff.BadDays >= balance.BadDaysBeforeQuitting)
            {
                sim.State.MutableStaff.Remove(staff);
                sim.Publish(new StaffLeft(sim.Clock.Tick, staff.Id, staff.Name, true, "Fed up with working conditions"));
            }
            else if (bad)
            {
                string why = BadDayReason(sim, staff);
                sim.Publish(new StaffHadBadDay(sim.Clock.Tick, staff.Id, staff.Name, why, balance.BadDaysBeforeQuitting - staff.BadDays));
            }
        }
    }

    private static string NeedsTextOf(StaffMember staff) => StaffSystem.NeedsText(staff);

    /// <summary>
    /// Why the day went badly, in words that point at the real fix. A room that exists but didn't help means a
    /// blocked door, a long walk, or too much work to get away.
    /// </summary>
    internal static string BadDayReason(Simulation sim, StaffMember staff)
    {
        var (tag, roomType, missing, room) =
            staff.Bladder <= staff.Hunger && staff.Bladder <= staff.Energy ? ("toilet", "restroom", "no restroom", "the restroom")
            : staff.Hunger <= staff.Energy ? ("table", "break_room", "no break room", "the break room")
            : ("coffee_machine", "break_room", "no coffee machine in a break room", "the break room");
        var rooms = sim.RoomsOn(0);
        bool exists = sim.World.Ground.Objects.Any(o => sim.Content.Objects.TryGet(o.DefId, out var def) && def.Tags.Contains(tag)
            && rooms.RoomAt(new TileCoord(o.Footprint.X, o.Footprint.Y))?.TypeId == roomType);
        return exists ? $"{room} is a long walk from their work, or they were too busy for a break" : missing;
    }

    public static void PostCandidates(Simulation sim)
    {
        var rng = sim.State.Random;
        var content = sim.Content;
        sim.State.MutableCandidates.Clear();
        TopUpCandidates(sim);
        sim.Publish(new CandidatesPosted(sim.Clock.Tick, sim.State.Candidates.Count));
    }

    /// <summary>Adds applicants until the list is as long as a store this size draws.</summary>
    public static void TopUpCandidates(Simulation sim)
    {
        var rng = sim.State.Random;
        var roles = sim.Content.Roles.ToList();
        while (sim.State.Candidates.Count < sim.ApplicantsPerWeek)
        {
            // At least three for each job where the list allows, then salespeople are the most common.
            var fewest = roles.OrderBy(r => sim.State.Candidates.Count(c => c.Role == r.Id)).First();
            var role = sim.State.Candidates.Count(c => c.Role == fewest.Id) < 3 ? fewest
                : CarFactory.PickWeighted(rng, roles, r => r.Id == "salesperson" ? 3 : r.Id == "porter" ? 2 : 1.5);
            sim.State.MutableCandidates.Add(CreateCandidate(sim, role));
        }
    }

    private static StaffMember CreateCandidate(Simulation sim, RoleDef role)
    {
        var rng = sim.State.Random;
        var content = sim.Content;
        string name = sim.RandomName();
        double baseSkill = Math.Round(Math.Clamp(CarFactory.Normal(rng, 0.5, 0.2), 0.15, 0.90), 2);
        int center = (int)Math.Round(baseSkill * 100);
        int RollSub() => Math.Clamp(center + rng.Range(-10, 11), 10, 95);

        var traits = new List<string>();
        int traitCount = rng.Chance(0.45) ? 2 : 1;
        var pool = content.Traits
            .Where(t => t.Roles.Count == 0 || t.Roles.Contains(role.Id))
            .Select(t => t.Id)
            .ToList();
        for (int i = 0; i < traitCount && pool.Count > 0; i++)
        {
            int pick = rng.NextInt(pool.Count);
            traits.Add(pool[pick]);
            pool.RemoveAt(pick);
        }

        var specialty = role.Id == "recon_tech"
            ? (StaffSpecialty)rng.Range(1, 6)
            : StaffSpecialty.None;
        var candidate = new StaffMember(sim.State.NewId(), name, role.Id, baseSkill, traits, role.DailyWageMin)
        {
            SellingSkill = RollSub(),
            NegotiationSkill = RollSub(),
            DiagnosticsSkill = RollSub(),
            RepairSkill = RollSub(),
            DrivingSkill = RollSub(),
            Specialty = specialty,
            Interviewed = false,
        };
        candidate.RecalculatePrimarySkill();
        candidate.ExperienceYears = Math.Clamp((int)Math.Round(candidate.Skill * 16 + CarFactory.Normal(rng, 0, 2.5)), 0, 24);

        int width = rng.Range(16, 25);
        int offset = rng.Range(2, width - 1);
        int estLow = Math.Max(5, candidate.SkillScore - offset);
        int estHigh = Math.Min(100, estLow + width);
        candidate.ResumeEstimateLow = Math.Min(estLow, candidate.SkillScore);
        candidate.ResumeEstimateHigh = Math.Max(estHigh, candidate.SkillScore);

        // Better people cost more; frugal or lazy ones ask less, high-tier traits ask more.
        double wageMod = traits.Sum(t => content.Traits.TryGet(t, out var def) ? def.Modifiers.GetValueOrDefault(TraitModifiers.WageDemand) : 0);
        double wageShare = Math.Clamp(0.2 + candidate.Skill * 0.8 + CarFactory.Normal(rng, 0, 0.08) + wageMod - (traits.Contains("lazy") ? 0.1 : 0), 0, 1);
        long wage = (long)Math.Round(role.DailyWageMin + (role.DailyWageMax - role.DailyWageMin) * wageShare);
        var built = new StaffMember(candidate.Id, name, role.Id, candidate.Skill, traits, wage)
        {
            SellingSkill = candidate.SellingSkill,
            NegotiationSkill = candidate.NegotiationSkill,
            DiagnosticsSkill = candidate.DiagnosticsSkill,
            RepairSkill = candidate.RepairSkill,
            DrivingSkill = candidate.DrivingSkill,
            ExperienceYears = candidate.ExperienceYears,
            Interviewed = false,
            ResumeEstimateLow = candidate.ResumeEstimateLow,
            ResumeEstimateHigh = candidate.ResumeEstimateHigh,
            Specialty = specialty,
        };
        PeopleDirectory.EnsureStaffProfile(sim, built, isCandidate: true);
        return built;
    }
}
