using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Systems;

/// <summary>
/// Runs once at midnight: model-year advances, macro/segment market updates, floorplan interest scaled by
/// prime rate, upkeep, lot degradation, aged-car flags, semi-monthly auctions, month-end and bankruptcy checks.
/// </summary>
internal sealed class DailySystem : ISimSystem
{
    public void Tick(Simulation sim)
    {
        if (sim.Clock.Tick % SimTime.TicksPerDay != 0)
        {
            return;
        }

        RunDay(sim);
    }

    internal static void RunDay(Simulation sim)
    {
        var clock = sim.Clock;
        var currentDate = clock.CurrentDate;
        while (sim.State.Catalog.CurrentIndustryYear < currentDate.Year)
        {
            WorldCatalogGenerator.AdvanceModelYear(sim.Content, sim.State.Catalog, sim.State.Catalog.CurrentIndustryYear + 1);
        }

        IndustryNotices.CatchUp(sim, sim.Today > 0 && sim.Calendar.IsMonthStart(sim.Today));
        MarketSystem.TickDaily(sim);
        PartsMarketSystem.TickDaily(sim);
        sim.PartsMarket.PruneActivity(sim.Today);

        if (sim.State.Rules.Bankrupt && !sim.State.Rules.Sandbox)
        {
            // True Game Over: operations are shut down so wages, upkeep, and interest stop accruing.
            return;
        }

        if (sim.Calendar.IsMonthStart(sim.Today) && sim.Today > 0)
        {
            var prevMonth = sim.Calendar.MonthDate(clock.MonthIndex - 1);
            sim.Publish(new MonthStarted(clock.Tick, prevMonth.Year, prevMonth.Month, currentDate.Year, currentDate.Month));
        }

        var specialistReturns = TickSubletsAndPartsArrivals(sim);

        long interest = ChargeFloorplan(sim, out long curtailments);
        BankLoans.CollectDaily(sim);
        long upkeep = ChargeUpkeep(sim);
        long wages = StaffPayroll.PayDay(sim);
        TickLotDegradation(sim);
        // A specialist return wasn't on display before the midnight review. Give the owner a turn to inspect it.
        sim.ApplyScheduledWholesale(specialistReturns);
        sim.ApplyScheduledMarkdowns(specialistReturns);
        FlagAgedCars(sim);
        Unlocks.CheckDaily(sim);
        Comebacks.CheckDaily(sim);
        StoreLoans.CollectDaily(sim);
        CitySystem.TickDaily(sim, wages);
        sim.State.Rules.PartsRestock.Run(sim);

        if (sim.Calendar.IsAuctionDay(sim.Today))
        {
            AuctionSystem.PostList(sim);
        }
        else if (sim.State.Auction.ListDay >= 0 && AuctionHouses.All.Any(h =>
            h != AuctionHouseKind.Local && sim.IsAuctionHouseUnlocked(h) && sim.State.Auction.Lots.All(l => l.House != h)))
        {
            AuctionSystem.TopUp(sim);
        }

        sim.Publish(new DailyCharges(clock.Tick, interest, upkeep + wages, curtailments));
        sim.Log.Write(clock.Tick, SimLog.Categories.Day,
            $"New day {sim.Today}: cash {sim.Ledger.Cash:N0}, car loan {sim.Ledger.FloorplanBalance:N0}, {sim.Cars.Count} cars, "
            + $"{sim.State.ReconQueue.Count} waiting for the shop, {sim.State.Staff.Count} staff, reputation {sim.State.Reputation:P0}, "
            + $"interest {interest:N0}, upkeep {upkeep:N0}, wages {wages:N0}.");
        sim.Telemetry.WriteDailySummaries(sim, Math.Max(0, sim.Today - 1), interest, upkeep, wages, curtailments);
        CheckBankruptcy(sim);
        DealershipAnalytics.FinalizePreviousDayAndRecordToday(sim);
    }

    private static long ChargeFloorplan(Simulation sim, out long curtailments)
    {
        double effectiveDailyRate = FloorplanRate(sim);

        long interest = 0;
        curtailments = 0;
        foreach (var car in sim.State.Cars.Values.OrderBy(c => c.Id))
        {
            if (car.FloorplanOwed <= 0)
            {
                continue;
            }

            long carInterest = (long)Math.Round(car.FloorplanOwed * effectiveDailyRate);
            car.InterestPaid += carInterest;
            interest += carInterest;

            if (LoanPaydownDue(sim, car, sim.Today))
            {
                long due = LoanPaydown(sim, car);
                car.FloorplanOwed -= due;
                sim.Ledger.FloorplanBalance -= due;
                car.CurtailmentPaid = true;
                curtailments += due;
                sim.Pay(LedgerCategory.FloorplanCurtailment, due, $"Car loan early paydown: {sim.Describe(car)}");
            }
        }

        sim.Pay(LedgerCategory.FloorplanInterest, interest, $"Car loan interest ({sim.State.Cars.Count} cars)");
        return interest;
    }

    private static long ChargeUpkeep(Simulation sim)
    {
        long total = DailyUpkeep(sim);
        sim.Pay(LedgerCategory.Utilities, total, "Rent, power and phone");
        return total;
    }

    private static long DailyUpkeep(Simulation sim)
    {
        var upkeep = sim.Content.Balance.Upkeep;
        int indoorTiles = 0;
        int lights = 0;
        for (int level = 0; level < sim.World.Floors.Count; level++)
        {
            indoorTiles += sim.RoomsOn(level).Rooms.Sum(r => r.Tiles.Count);
            lights += sim.World.Floors[level].Objects.Count(o => o.DefId == "light_pole");
        }

        return (long)Math.Round(upkeep.DailyBase + indoorTiles * upkeep.PerIndoorTile + lights * upkeep.PerLightPole);
    }

    private static double FloorplanRate(Simulation sim)
    {
        double baselinePrime = Math.Max(0.01, sim.Content.Balance.Market.BaselinePrimeRate);
        double effectivePrime = sim.State.Rules.FreezeMarket ? baselinePrime : sim.Market.PrimeRate;
        double baselineApr = Math.Max(0.01, BankLoans.FloorplanApr(640, baselinePrime));
        double currentApr = BankLoans.FloorplanApr(sim.Ledger.CreditScore, effectivePrime);
        double rateMultiplier = Math.Clamp(currentApr / baselineApr, 0.4, 2.5);
        return sim.Content.Balance.Floorplan.DailyInterestRate * rateMultiplier;
    }

    private static bool LoanPaydownDue(Simulation sim, Car car, int day) =>
        !car.CurtailmentPaid && car.DaysInStock(day) >= sim.Content.Balance.Floorplan.CurtailmentDays;

    private static long LoanPaydown(Simulation sim, Car car) =>
        Math.Min(car.FloorplanOwed, (long)Math.Round(car.PurchaseCost * sim.Content.Balance.Floorplan.CurtailmentRate));

    internal static int? UpcomingPaydownDay(Simulation sim, Car car)
    {
        if (car.FloorplanOwed <= 0 || car.CurtailmentPaid || LoanPaydown(sim, car) <= 0) return null;
        int day = Math.Max(sim.NextBillingDay, car.AcquiredDay + sim.Content.Balance.Floorplan.CurtailmentDays);
        return day < sim.NextBillingDay + CashOutlook.Days ? day : null;
    }

    internal static (long Interest, long Paydown) ProjectCarLoan(Simulation sim, Car car, int firstBill, int days,
        double? rate = null, Span<CashOutlook> schedule = default)
    {
        if (car.FloorplanOwed <= 0) return (0, 0);
        int billsAtCurrentBalance = days;
        long paydown = 0;
        if (LoanPaydownDue(sim, car, firstBill + days - 1))
        {
            int paydownDay = car.AcquiredDay + sim.Content.Balance.Floorplan.CurtailmentDays;
            billsAtCurrentBalance = Math.Clamp(paydownDay - firstBill + 1, 1, days);
            paydown = LoanPaydown(sim, car);
        }
        double dailyRate = rate ?? FloorplanRate(sim);
        long before = (long)Math.Round(car.FloorplanOwed * dailyRate);
        long after = (long)Math.Round((car.FloorplanOwed - paydown) * dailyRate);
        long interest = before * billsAtCurrentBalance + after * (days - billsAtCurrentBalance);
        for (int i = 0; i < schedule.Length; i++)
        {
            var row = schedule[i];
            schedule[i] = row with { Interest = row.Interest + (i < billsAtCurrentBalance ? before : after),
                LoanPaydowns = row.LoanPaydowns + (i == billsAtCurrentBalance - 1 ? paydown : 0) };
        }
        return (interest, paydown);
    }

    internal static CashOutlook EstimateCashOutlook(Simulation sim, Span<CashOutlook> schedule = default)
    {
        if (sim.State.Rules.Sandbox)
        {
            var free = new CashOutlook(sim.Ledger.Cash, 0, 0, 0, 0);
            schedule.Fill(free);
            return free;
        }

        // At the first tick of a new day its midnight bill has not been processed yet.
        int firstBill = sim.NextBillingDay;
        long dailyWages = sim.Staff.Sum(staff => staff.DailyWage);
        long dailyUpkeep = DailyUpkeep(sim) + CitySystem.DailyAdvertisingCost(sim);
        Span<long> bank = stackalloc long[CashOutlook.Days];
        bank.Clear();
        long bankTotal = BankLoans.ProjectPayments(sim, CashOutlook.Days, bank);
        long wages = 0;
        for (int i = 0; i < CashOutlook.Days; i++)
        {
            int worked = firstBill + i - 1;
            long pay = worked >= 0 && sim.State.StoreHours.OpenDays.Contains(sim.Calendar.DayOfWeekOf(worked)) ? dailyWages : 0;
            wages += pay;
            if (!schedule.IsEmpty) schedule[i] = new(0, pay, dailyUpkeep, 0, 0, bank[i]);
        }
        double rate = FloorplanRate(sim);
        long interest = 0;
        long paydowns = 0;
        foreach (var car in sim.Cars.Values.Where(car => car.FloorplanOwed > 0))
        {
            var projection = ProjectCarLoan(sim, car, firstBill, CashOutlook.Days, rate, schedule);
            interest += projection.Interest;
            paydowns += projection.Paydown;
        }

        long cash = sim.Ledger.Cash;
        for (int i = 0; i < schedule.Length; i++)
        {
            schedule[i] = schedule[i] with { Cash = cash };
            cash = schedule[i].CashAfterBills;
        }
        return new CashOutlook(sim.Ledger.Cash, wages, dailyUpkeep * CashOutlook.Days, interest, paydowns, bankTotal);
    }

    private static void FlagAgedCars(Simulation sim)
    {
        int aged = sim.Content.Balance.Inventory.AgedCarDays;
        foreach (var car in sim.State.Cars.Values.OrderBy(c => c.Id))
        {
            if (car.IsServiceVehicle)
            {
                continue;
            }

            if (car.DaysInStock(sim.Today) == aged)
            {
                sim.Publish(new CarAged(sim.Clock.Tick, car.Id, aged));
            }
        }
    }

    /// <summary>
    /// Simulates idle lot wear once per day: weak batteries can go flat after 2-3 weeks unstarted, leaky parts
    /// leave visible puddles beneath stalls, and cars parked outdoors slowly weather paint and subframe.
    /// </summary>
    private static void TickLotDegradation(Simulation sim)
    {
        var rng = sim.State.Random;
        foreach (var car in sim.State.Cars.Values.OrderBy(c => c.Id))
        {
            if (car.Status is not (CarStatus.OnStall or CarStatus.AwaitingStall))
            {
                continue;
            }

            car.DaysSinceStarted++;

            CascadeEngine.TickPatchedParts(sim.Content, car, sim.Today);

            var battery = car.Part(PartId.Battery);
            if (!car.BatteryFlat && battery.Health < 45 && car.DaysSinceStarted >= 14)
            {
                double drainChance = Math.Clamp((car.DaysSinceStarted - 13) / 8.0, 0.15, 1.0);
                if (rng.Chance(drainChance))
                {
                    car.BatteryFlat = true;
                    if (sim.Content.Symptoms.TryGet("hard_cold_start", out var hardStart))
                    {
                        SymptomEngine.RecordObservation(car, hardStart);
                    }
                }
            }

            car.LotPuddleType = SymptomEngine.VisibleLotPuddle(car);
            string? puddleSymptom = car.LotPuddleType switch
            {
                "oil" => "oil_puddle",
                "coolant" => "coolant_puddle",
                "atf" => "trans_slip",
                _ => null,
            };
            if (puddleSymptom is not null && sim.Content.Symptoms.TryGet(puddleSymptom, out var sym))
            {
                SymptomEngine.RecordObservation(car, sym);
            }

            if (!IsIndoors(sim, car))
            {
                car.Part(PartId.BodyPanelsPaint).ApplyWear(0.05);
                car.Part(PartId.FrameSubframe).ApplyWear(0.03);
                car.RecalculateCondition(sim.Content);
            }
        }
    }

    private static HashSet<int>? TickSubletsAndPartsArrivals(Simulation sim)
    {
        HashSet<int>? returned = null;
        foreach (var car in sim.State.Cars.Values.OrderBy(c => c.Id).ToList())
        {
            if (car.Status == CarStatus.Sublet && sim.Today >= car.SubletReturnDay)
            {
                (returned ??= []).Add(car.Id);
                string shop = car.SubletShopType ?? "body_shop";
                int fixedCount = 0;
                for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
                {
                    var pid = (PartId)i;
                    var part = car.Parts[i];
                    if (!PartCategoryCatalog.MatchesSubletShop(pid, shop))
                    {
                        continue;
                    }

                    // The specialist checks everything in its area: suspicions are confirmed or cleared.
                    if (part.FaultState is not (PartFaultState.Failing or PartFaultState.Failed))
                    {
                        if (part.Knowledge is PartKnowledge.Suspected or PartKnowledge.Diagnosed)
                        {
                            part.Knowledge = PartKnowledge.Verified;
                        }

                        continue;
                    }

                    part.ReplaceWith(PartQualityTier.Oem, 100, car.ActualMileage, curesQuirk: false);
                    part.Knowledge = PartKnowledge.Verified;
                    if (sim.Content.VehicleParts[i].LegacyDefectId is { } legacyId)
                    {
                        car.MutableDefects.RemoveAll(d => d.DefectId == legacyId);
                    }

                    fixedCount++;
                }

                car.SubletShopType = null;
                car.SubletReturnDay = 0;
                car.RecalculateCondition(sim.Content);
                SymptomEngine.PruneResolvedSymptoms(sim.Content, car);
                car.Status = CarStatus.AwaitingStall;
                sim.ReleaseIfUpToStandard(car);
                if (sim.FreeStallFor(car) is { } freeStall)
                {
                    sim.ParkCar(car, freeStall);
                }

                var price = sim.FollowRepairWithPrice(car);
                sim.Publish(new CarSubletReturned(sim.Clock.Tick, car.Id, shop, fixedCount, price.Old, price.New));
                if (fixedCount > 0) sim.CompleteGoal(Goals.FixOne);
            }
            else if (car.WaitingForPartsUntilDay > 0 && sim.Today >= car.WaitingForPartsUntilDay && car.ActiveReconPlan is not null)
            {
                // Queue parked cars even if the bay or mechanic is missing. The ordinary queue reports
                // the blocker and resumes when it clears, without another midnight's delay.
                if (car.Status is CarStatus.OnStall or CarStatus.AwaitingStall && !car.ActiveReconPlan.AwaitingApproval)
                {
                    car.WaitingForPartsUntilDay = -1;
                    if (!sim.State.ReconQueue.Contains(car.Id))
                    {
                        sim.State.MutableReconQueue.Add(car.Id);
                    }

                    sim.Publish(new CarPartsArrived(sim.Clock.Tick, car.Id));
                }
            }
        }
        return returned;
    }

    private static bool IsIndoors(Simulation sim, Car car)
    {
        if (car.StallId == 0 || sim.World.FindStall(car.StallId) is not { } stall)
        {
            return false;
        }

        return sim.RoomsOn(stall.Level).RoomAt(new TileCoord(stall.Rect.X, stall.Rect.Y)) is not null;
    }

    private static void CheckBankruptcy(Simulation sim)
    {
        var ledger = sim.Ledger;
        var rules = sim.State.Rules;
        if (rules.Sandbox || rules.Bankrupt)
        {
            ledger.DaysNegativeCash = 0;
            return;
        }

        if (ledger.Cash >= 0)
        {
            ledger.DaysNegativeCash = 0;
            return;
        }

        ledger.DaysNegativeCash++;
        ledger.AdjustCredit(-4);
        BankLoans.RecalculateFloorplanLimit(sim);
        int allowed = sim.Content.Balance.Career.BankruptcyDaysNegativeCash;
        if (ledger.DaysNegativeCash >= allowed)
        {
            rules.Bankrupt = true;
            foreach (var shopper in sim.People.Values.Where(p => p.Kind == People.PersonKind.Customer).ToList())
            {
                sim.RemovePerson(shopper);
            }

            sim.Publish(new WentBankrupt(sim.Clock.Tick));
        }
        else
        {
            sim.Publish(new CashNegative(sim.Clock.Tick, ledger.DaysNegativeCash, allowed));
        }
    }
}

/// <summary>Posts the auction list, on the 1st and mid-month.</summary>
internal static class AuctionSystem
{
    public static void PostList(Simulation sim)
    {
        var house = sim.State.Auction;

        // A car still on the block is settled before the list it belongs to goes away.
        sim.AuctionPass();

        // The store's own consigned cars run first, in the sale that's starting today.
        sim.RunConsignmentSales();

        sim.SettleUnplayedLots();
        house.MutableLots.Clear();
        sim.State.MutableAuctionCars.Clear();
        house.ListDay = sim.Today;
        TopUp(sim);

        sim.Publish(new AuctionListPosted(sim.Clock.Tick, house.Lots.Count));
    }

    /// <summary>Adds cars until each unlocked house's list is as long as a store this size draws. Local always runs first for RNG parity.</summary>
    public static void TopUp(Simulation sim)
    {
        foreach (var houseKind in AuctionHouses.All)
        {
            if (!sim.IsAuctionHouseUnlocked(houseKind))
            {
                continue;
            }

            int have = sim.State.Auction.Lots.Count(l => l.House == houseKind);
            int wanted = sim.AuctionLotsFor(houseKind);
            for (int i = have; i < wanted; i++)
            {
                AddLot(sim, houseKind);
            }
        }
    }

    private static void AddLot(Simulation sim, AuctionHouseKind houseKind)
    {
        var house = sim.State.Auction;
        var profile = AuctionHouses.Profile(houseKind);
        var rng = sim.State.Random;
        var balance = sim.Content.Balance;
        int year = sim.Clock.CurrentDate.Year;
        var car = houseKind == AuctionHouseKind.Local
            ? CarFactory.Create(sim.Content, sim.State.Catalog, rng, sim.State.NewId(), year)
            : CarFactory.CreateForAuctionHouse(sim.Content, sim.State.Catalog, rng, sim.State.NewId(), year, houseKind);

        // The auction announces some problems; the rest stay hidden. What it announced is remembered for
        // arbitration: a serious problem it didn't announce lets the buyer send the car back (when the house allows it).
        foreach (var defect in car.Defects)
        {
            defect.Known = rng.Chance(profile.AnnouncedDefectChance);
            if (defect.Known && profile.AllowsArbitration)
            {
                car.MutableAnnouncedAtSale.Add(defect.DefectId);
            }
        }

        SymptomEngine.ObserveOnAuctionPreview(sim.Content, car, rng, inspectorSkill: profile.PreviewInspectorSkill);
        sim.State.MutableAuctionCars.Add(car.Id, car);

        double grade = profile.HasGrade
            ? Math.Clamp(Math.Round((car.Condition / 20.0 + CarFactory.Normal(rng, 0, 0.3)) * 2) / 2, 1, 5)
            : 0;

        long announced = sim.Guide.AuctionWholesale(car);
        var rivals = MakeRivals(sim, car, announced, rng, houseKind);

        // Open where the room will take it, while keeping salvage-floor opening + buyer fee >= salvage value for Local.
        double openingShare = profile.OpeningShare > 0 ? profile.OpeningShare : balance.Auction.OpeningShare;
        long antiArbitrageFloor = houseKind == AuctionHouseKind.Local
            ? Math.Max(100, MarketGuide.RoundTo(MarketGuide.SalvageFloor - sim.BuyerFeeFor(MarketGuide.SalvageFloor, houseKind) + 25, 25))
            : 100;
        double cap = rivals.Count == 0 ? announced : rivals.Min(r => r.MaxBid) * 0.85;
        long rawOpening = MarketGuide.RoundTo(Math.Min(announced * openingShare, cap), 25);
        long maxAllowedByRivals = rivals.Count == 0 ? long.MaxValue : Math.Max(100, rivals.Min(r => r.MaxBid) - 25);
        long opening = Math.Clamp(rawOpening, Math.Min(antiArbitrageFloor, maxAllowedByRivals), Math.Max(antiArbitrageFloor, maxAllowedByRivals));
        house.MutableLots.Add(new AuctionLot(sim.State.NewId(), car.Id, grade, rivals, opening, houseKind));
    }

    /// <summary>
    /// Two to four other dealers who want <paramref name="car"/>. Each half-sees the hidden problems (some see more
    /// than others) and has their own limit and nerve. Used for the auction's lots and the store's consigned cars.
    /// </summary>
    internal static List<AuctionRival> MakeRivals(
        Simulation sim,
        Car car,
        long announced,
        Core.SimRandom rng,
        AuctionHouseKind houseKind = AuctionHouseKind.Local)
    {
        var balance = sim.Content.Balance;
        var profile = AuctionHouses.Profile(houseKind);
        double truth = sim.Guide.TrueRetail(car) * balance.Market.WholesaleRate;
        double spread = profile.RivalBidSpread > 0 ? profile.RivalBidSpread : balance.Auction.RivalBidSpread;
        int count = rng.Range(balance.Auction.MinRivals, balance.Auction.MaxRivals + 1);
        var names = profile.SpecialistRivals.Count > 0
            ? profile.SpecialistRivals.ToList()
            : sim.State.RivalDealers.Select(d => d.Name).ToList();
        var rivals = new List<AuctionRival>();
        for (int r = 0; r < count && names.Count > 0; r++)
        {
            string name = names[rng.NextInt(names.Count)];
            names.Remove(name);
            double sharp = 0.3 + rng.NextDouble() * 0.4;
            double estimate = (announced * (1 - sharp) + truth * sharp) * profile.RivalBidMultiplier;
            long minMax = houseKind == AuctionHouseKind.Local ? MarketGuide.SalvageFloor : 150;
            long max = Math.Max(minMax, MarketGuide.RoundTo(estimate * (1 + (rng.NextDouble() * 2 - 1) * spread), 25));
            rivals.Add(new AuctionRival(name, max, 0.2 + rng.NextDouble() * 0.75));
        }

        return rivals;
    }
}
