using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class StaffTests
{
    internal static StaffMember Hire(Simulation sim, string role)
    {
        var candidate = sim.State.Candidates.First(c => c.Role == role);
        InventoryTests.Run(sim, new HireCommand(candidate.Id));
        return sim.FindStaff(candidate.Id)!;
    }

    private static List<SimEvent> RunTicks(Simulation sim, long ticks)
    {
        var events = new List<SimEvent>();
        for (long i = 0; i < ticks; i++)
        {
            sim.Tick();
            if (sim.PendingEventCount > 100)
            {
                sim.DrainEvents(events);
            }
        }

        sim.DrainEvents(events);
        return events;
    }

    /// <summary>A showroom, sales office, break room, restroom and recon bay next to the lot.</summary>
    internal static void BuildStore(Simulation sim)
    {
        void Room(int x, int y, int w, int h, TileCoord door)
        {
            InventoryTests.Run(sim,
                new PaintFloorCommand(0, new TileRect(x, y, w, h), "linoleum"),
                new BuildEdgesCommand(0, EdgeCoord.Between(new TileCoord(x, y), new TileCoord(x + w, y + h)), EdgeKind.Wall),
                new BuildEdgesCommand(0, [EdgeCoord.Of(door, Direction.South)], EdgeKind.Door));
        }

        Room(10, 9, 6, 5, new TileCoord(12, 13));
        InventoryTests.Run(sim,
            new PlaceObjectCommand(0, "desk", new TileCoord(11, 10), GridRotation.R0),
            new PlaceObjectCommand(0, "chair", new TileCoord(14, 10), GridRotation.R0),
            new PlaceObjectCommand(0, "chair", new TileCoord(15, 10), GridRotation.R0));

        Room(17, 9, 5, 5, new TileCoord(19, 13));
        InventoryTests.Run(sim,
            new PlaceObjectCommand(0, "break_table", new TileCoord(18, 10), GridRotation.R0),
            new PlaceObjectCommand(0, "coffee_machine", new TileCoord(21, 9), GridRotation.R0));

        Room(23, 9, 4, 4, new TileCoord(24, 12));
        InventoryTests.Run(sim,
            new PlaceObjectCommand(0, "toilet", new TileCoord(23, 9), GridRotation.R0),
            new PlaceObjectCommand(0, "sink", new TileCoord(26, 9), GridRotation.R0));

        Room(40, 9, 6, 9, new TileCoord(42, 17));
        InventoryTests.Run(sim,
            new PaintFloorCommand(0, new TileRect(40, 18, 6, 2), "asphalt"),
            new PlaceObjectCommand(0, "vehicle_lift", new TileCoord(41, 10), GridRotation.R0),
            new PlaceObjectCommand(0, "toolbox", new TileCoord(45, 9), GridRotation.R0));

        var rooms = sim.RoomsOn(0).Rooms.Select(r => r.TypeId).ToList();
        Assert.Contains("sales_office", rooms);
        Assert.Contains("break_room", rooms);
        Assert.Contains("restroom", rooms);
        Assert.Contains("recon_bay", rooms);
    }

    [Fact]
    public void New_game_has_candidates_for_every_role()
    {
        var sim = TestContent.NewGame();
        Assert.Equal(9, sim.State.Candidates.Count);
        foreach (string role in new[] { "salesperson", "porter", "recon_tech" })
        {
            Assert.Contains(sim.State.Candidates, c => c.Role == role);
        }

        Assert.All(sim.State.Candidates, c =>
        {
            Assert.InRange(c.Skill, 0.1, 0.95);
            Assert.InRange(c.Traits.Count, 1, 2);
            var role = sim.Content.Roles.Get(c.Role);
            Assert.InRange(c.DailyWage, role.DailyWageMin, role.DailyWageMax);
        });
    }

    [Fact]
    public void Salespeople_take_customers_through_test_drives_to_signed_deals()
    {
        var sim = CustomerTests.StockedLot(cars: 10, markup: 0.05);
        BuildStore(sim);
        var seller = Hire(sim, "salesperson");

        var events = RunTicks(sim, SimTime.TicksPerDay * 3);

        var sales = events.OfType<CarSold>().ToList();
        Assert.NotEmpty(sales);
        Assert.Contains(sales, s => s.SalespersonStaffId == seller.Id);
        Assert.True(seller.CarsSold > 0);

        // 08:00 + 14 hours = 22:00: everyone has gone home.
        RunTicks(sim, SimTime.TicksPerHour * 14);
        Assert.DoesNotContain(sim.People.Values, p => p.Kind == PersonKind.Staff);
    }

    [Fact]
    public void Haggling_with_a_salesperson_sells_more_than_selling_at_sticker()
    {
        int sellerSales = 0;
        int ownerSales = 0;
        foreach (ulong seed in new ulong[] { 1, 2, 3 })
        {
            var withSeller = CustomerTests.StockedLot(cars: 12, markup: 0.12, seed: seed);
            BuildStore(withSeller);
            Hire(withSeller, "salesperson");
            sellerSales += RunTicks(withSeller, SimTime.TicksPerDay * 5).OfType<CarSold>().Count();

            var alone = CustomerTests.StockedLot(cars: 12, markup: 0.12, seed: seed);
            BuildStore(alone);
            ownerSales += RunTicks(alone, SimTime.TicksPerDay * 5).OfType<CarSold>().Count();
        }

        Assert.True(sellerSales > ownerSales, $"with salesperson {sellerSales}, owner alone {ownerSales}");
    }

    [Fact]
    public void Each_staff_member_is_on_the_map_once()
    {
        var sim = CustomerTests.StockedLot(cars: 8);
        BuildStore(sim);
        Hire(sim, "salesperson");
        Hire(sim, "porter");
        Hire(sim, "recon_tech");

        for (int hour = 0; hour < 30; hour++)
        {
            RunTicks(sim, SimTime.TicksPerHour);
            var staffPeople = sim.People.Values.Where(p => p.Kind == PersonKind.Staff).ToList();
            Assert.Equal(staffPeople.Count, staffPeople.Select(p => p.Staff!.StaffId).Distinct().Count());
            Assert.All(sim.Staff.Where(s => s.PersonId != 0), s => Assert.NotNull(sim.FindPerson(s.PersonId)));
        }
    }

    [Fact]
    public void Porters_drive_cars_to_their_new_stall()
    {
        var sim = CustomerTests.StockedLot(cars: 2);
        Hire(sim, "porter");
        RunTicks(sim, SimTime.TicksPerMinute * 70); // open at 9:00, porter clocks in

        var car = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall);
        var target = sim.World.Ground.Stalls.First(s => s.IsFree);
        InventoryTests.Run(sim, new MoveCarCommand(car.Id, target.Id));
        Assert.Equal(CarStatus.Moving, car.Status);

        RunTicks(sim, SimTime.TicksPerHour);
        Assert.Equal(CarStatus.OnStall, car.Status);
        Assert.Equal(target.Id, car.StallId);
        Assert.Equal(car.Id, target.CarId);
    }

    [Fact]
    public void Idle_porters_warm_up_long_sitting_lot_cars_before_batteries_go_flat()
    {
        var sim = CustomerTests.StockedLot(cars: 1);
        Hire(sim, "porter");
        RunTicks(sim, SimTime.TicksPerMinute * 70); // open at 9:00, porter clocks in

        var car = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall);
        car.BatteryFlat = false;
        car.DaysSinceStarted = 12;

        RunTicks(sim, SimTime.TicksPerHour);

        Assert.False(car.BatteryFlat);
        Assert.Equal(0, car.DaysSinceStarted);
    }

    [Fact]
    public void Recon_finds_and_fixes_problems_and_raises_condition()
    {
        var sim = CustomerTests.StockedLot(cars: 12); // enough that one of them has something wrong
        sim.State.Rules.Sandbox = false;
        BuildStore(sim);
        Hire(sim, "recon_tech");
        var car = sim.Cars.Values.OrderByDescending(c => c.Defects.Count).First();
        int conditionBefore = car.Condition;
        int defectsBefore = car.Defects.Count;
        Assert.True(defectsBefore > 0);

        var events = InventoryTests.Run(sim, new SendToReconCommand(car.Id));
        Assert.Empty(events.OfType<CommandRejected>());
        Assert.Contains(car.Id, sim.State.ReconQueue);

        events = RunTicks(sim, SimTime.TicksPerDay * 2);

        Assert.Contains(events, e => e is ReconFinished f && f.CarId == car.Id);
        Assert.Equal(CarStatus.OnStall, car.Status);
        Assert.True(car.Condition > conditionBefore);
        Assert.True(car.Defects.Count < defectsBefore);
        Assert.True(car.ReconSpent > 0);
    }

    [Fact]
    public void A_repair_longer_than_one_shift_survives_closing_and_reload()
    {
        var sim = CustomerTests.StockedLot(cars: 3);
        sim.State.Rules.Sandbox = false;
        BuildStore(sim);
        Hire(sim, "recon_tech");
        var car = sim.Cars.Values.First();
        var plan = new ReconPlan();
        plan.MutableItems.Add(new ReconPlanItem(PartId.BlockPistonsRings, RepairTier.Oem, 100, 18, 0));
        InventoryTests.Run(sim, new SendToReconCommand(car.Id));
        car.ReconInspected = true;
        car.ActiveReconPlan = plan;
        car.WaitingForPartsUntilDay = -1;

        RunTicks(sim, SimTime.TicksPerHour * 11);
        Assert.Equal(CarStatus.InRecon, car.Status);
        Assert.False(plan.Items[0].Completed);
        Assert.Equal(0, car.ReconSpent);

        sim = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        var events = RunTicks(sim, SimTime.TicksPerDay * 4);
        Assert.Single(events.OfType<ReconFinished>(), e => e.CarId == car.Id);
        Assert.Single(sim.Ledger.Entries, e => e.Memo.StartsWith("Repair: Block, Pistons & Rings", StringComparison.Ordinal));
    }

    [Fact]
    public void Recon_status_shows_waiting_then_the_work_steps_with_rising_progress()
    {
        var sim = CustomerTests.StockedLot(cars: 6);
        BuildStore(sim);
        Hire(sim, "recon_tech");
        var car = sim.Cars.Values.First(c => c.Status == CarStatus.OnStall);
        InventoryTests.Run(sim, new SendToReconCommand(car.Id));

        // Before opening the tech isn't in yet.
        Assert.Equal(ReconStage.AfterHours, Assert.Single(sim.ReconStatuses()).Stage);

        var seen = new HashSet<ReconStage>();
        double lastInspect = -1;
        bool rose = false;
        for (int i = 0; i < SimTime.TicksPerDay && sim.ReconStatuses().Count > 0; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
            if (sim.ReconStatuses() is [var status])
            {
                seen.Add(status.Stage);
                if (status.Stage == ReconStage.Inspecting)
                {
                    Assert.NotNull(status.TechName);
                    Assert.InRange(status.Progress, 0, 1);
                    rose |= lastInspect >= 0 && status.Progress > lastInspect;
                    lastInspect = status.Progress;
                }
            }
        }

        Assert.Contains(ReconStage.Inspecting, seen);
        Assert.Contains(ReconStage.Detailing, seen);
        Assert.True(rose, "inspection progress should rise");
        Assert.Empty(sim.ReconStatuses());
    }

    [Fact]
    public void Recon_needs_a_bay_and_a_tech()
    {
        var sim = CustomerTests.StockedLot(cars: 1);
        var car = sim.Cars.Values.First();

        var rejected = Assert.IsType<CommandRejected>(Assert.Single(InventoryTests.Run(sim, new SendToReconCommand(car.Id))));
        Assert.Contains("repair shop", rejected.Reason);
    }

    [Fact]
    public void Wages_are_paid_for_open_days()
    {
        var sim = TestContent.NewGame();
        var hired = Hire(sim, "porter");
        long cash = sim.Ledger.Cash;

        InventoryTests.RunToNextMidnight(sim);

        Assert.Equal(hired.DailyWage, cash - sim.Ledger.Cash - sim.Ledger.Entries.Where(e => e.Category != Economy.LedgerCategory.Wages && e.DayIndex == 1).Sum(e => -e.Amount));
    }

    [Fact]
    public void Without_a_restroom_staff_complain_and_eventually_quit()
    {
        var sim = CustomerTests.StockedLot(cars: 2);
        var staff = Hire(sim, "porter");

        int days = sim.Content.Balance.Staff.BadDaysBeforeQuitting;
        var events = RunTicks(sim, SimTime.TicksPerDay * (days - 1));

        // Warned each night first, with the reason and how many days are left...
        Assert.Contains(events, e => e is StaffNeedUnmet);
        var warnings = events.OfType<StaffHadBadDay>().ToList();
        Assert.Equal(days - 1, warnings.Count);
        Assert.All(warnings, w => Assert.Equal("no restroom", w.Why));
        Assert.Equal(1, warnings[^1].DaysLeft);
        Assert.NotNull(sim.FindStaff(staff.Id));

        // ...then they quit.
        events = RunTicks(sim, SimTime.TicksPerDay);
        Assert.Contains(events, e => e is StaffLeft { Quit: true });
        Assert.Null(sim.FindStaff(staff.Id));
    }

    [Fact]
    public void Firing_removes_them_and_staff_survive_save_and_load()
    {
        var sim = TestContent.NewGame();
        var keep = Hire(sim, "salesperson");
        var go = Hire(sim, "porter");
        InventoryTests.Run(sim, new FireCommand(go.Id));
        Assert.Null(sim.FindStaff(go.Id));

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        var again = Assert.Single(loaded.Staff);
        Assert.Equal(keep.Name, again.Name);
        Assert.Equal(keep.Traits, again.Traits);
        Assert.Equal(sim.State.Candidates.Count, loaded.State.Candidates.Count);
    }

    [Fact]
    public void Candidate_traits_are_scoped_to_their_role()
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var sim = TestContent.NewGame(seed: seed);
            foreach (var candidate in sim.State.Candidates)
            {
                foreach (var traitId in candidate.Traits)
                {
                    var trait = sim.Content.Traits.Get(traitId);
                    Assert.True(
                        trait.Roles.Count == 0 || trait.Roles.Contains(candidate.Role),
                        $"Trait '{traitId}' should not roll for role '{candidate.Role}'");
                }
            }
        }
    }

    [Fact]
    public void Interviewing_reveals_candidate_and_roundtrips_with_resume_band()
    {
        var sim = TestContent.NewGame(seed: 4);
        var candidate = Assert.IsType<StaffMember>(sim.State.Candidates.FirstOrDefault());
        Assert.False(candidate.Interviewed);
        Assert.InRange(candidate.SkillScore, 10, 95);
        Assert.InRange(candidate.ResumeEstimateLow, 1, candidate.SkillScore);
        Assert.InRange(candidate.ResumeEstimateHigh, candidate.SkillScore, 100);

        var events = InventoryTests.Run(sim, new InterviewCandidateCommand(candidate.Id));
        Assert.Contains(events, e => e is CandidateInterviewed ci && ci.CandidateId == candidate.Id);
        Assert.True(candidate.Interviewed);

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        var again = Assert.Single(loaded.State.Candidates, c => c.Id == candidate.Id);
        Assert.True(again.Interviewed);
        Assert.Equal(candidate.SkillScore, again.SkillScore);
        Assert.Equal(candidate.ResumeEstimateLow, again.ResumeEstimateLow);
        Assert.Equal(candidate.ResumeEstimateHigh, again.ResumeEstimateHigh);
    }

    [Fact]
    public void Staff_gain_experience_in_role_subskills_over_time()
    {
        var sim = TestContent.NewGame(seed: 5);
        var staff = Hire(sim, "porter");
        staff.DrivingSkill = 40;
        staff.RecalculatePrimarySkill();
        var startScore = staff.SkillScore;

        staff.SkillProgress = 0;
        var improved = staff.GainExperience(1.5);
        Assert.True(improved);
        Assert.True(staff.DrivingSkill > 40);
        Assert.True(staff.SkillScore >= startScore);
    }

    [Fact]
    public void Legacy_v30_staff_save_upgrades_subskills_and_interview_state()
    {
        var sim = TestContent.NewGame(seed: 6);
        var hired = Hire(sim, "salesperson");
        var save = sim.CreateSave();
        var raw = save.Extra.Staff.First(s => s.Id == hired.Id);
        var strippedStaff = new StaffSave
        {
            Id = raw.Id,
            Name = raw.Name,
            Role = raw.Role,
            HiredDay = raw.HiredDay,
            DailyWage = raw.DailyWage,
            Skill = raw.Skill,
            Traits = raw.Traits,
            Energy = raw.Energy,
            Hunger = raw.Hunger,
            Bladder = raw.Bladder,
            BadDays = raw.BadDays,
            CarsSold = raw.CarsSold,
            GrossProfit = raw.GrossProfit,
            Specialty = raw.Specialty,
        };
        var patchedSave = save with
        {
            Version = 30,
            Extra = save.Extra with
            {
                Staff = [strippedStaff],
            },
        };

        var loaded = Simulation.FromSave(TestContent.Database, patchedSave);
        var restored = Assert.Single(loaded.Staff);
        Assert.True(restored.Interviewed);
        Assert.InRange(restored.SkillScore, 1, 100);
        Assert.InRange(restored.SellingSkill, 1, 100);
        Assert.InRange(restored.NegotiationSkill, 1, 100);
    }
}
