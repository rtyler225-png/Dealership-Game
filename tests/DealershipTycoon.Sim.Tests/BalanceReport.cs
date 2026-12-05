using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

/// <summary>
/// Not a pass/fail test: prints how a stocked lot performs at different markups, for tuning balance.json.
/// Run with: dotnet test --filter BalanceReport --logger "console;verbosity=detailed"
/// </summary>
public class BalanceReport
{
    private readonly ITestOutputHelper _output;

    public BalanceReport(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public void Published_notices_diagnosis_comparison_with_same_cars_and_random_seeds()
    {
        var content = TestContent.Database;
        var tech = new People.StaffMember(1, "Mechanic", "recon_tech", .35, [], 80);
        var policy = new Vehicles.ReconPolicyRule(Vehicles.ReconPolicyBand.Retail, Vehicles.ReconPreset.StandardRetail);
        int[] correct = [0, 0], wrong = [0, 0];
        long[] costs = [0, 0];
        int affected = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var baseline = Catalog.WorldCatalogGenerator.Generate(content, seed, 1985);
            var published = Catalog.WorldCatalogGenerator.Generate(content, seed, 1985);
            foreach (var n in Catalog.IndustryNotices.Generate(published).Where(n => n.IsPublished(new GameDate(1985, 3, 1)))) published.MarkBulletin(n.QuirkId, 0);
            for (int i = 0; i < 100; i++)
            {
                for (int run = 0; run < 2; run++)
                {
                    var catalog = run == 0 ? baseline : published;
                    var car = Inventory.CarFactory.Create(content, catalog, new SimRandom(seed * 10000 + (ulong)i), i + 1, 1985);
                    if (run == 1 && car.ActiveQuirkIds.Any(published.IsKnownIssue)) affected++;
                    var plan = Vehicles.DiagnosticEngine.BuildReconPlan(content, catalog, car, tech, new HashSet<string>(), policy, false, 5000,
                        new SimRandom(seed * 20000 + (ulong)i));
                    correct[run] += plan.DiagnosedCount;
                    wrong[run] += plan.MisdiagnosedCount;
                    costs[run] += plan.EstimatedTotalCost;
                }
            }
        }
        _output.WriteLine($"Same-seed diagnosis, 1,000 cars ({affected} with published active faults): correct {correct[0]} -> {correct[1]}, wrong {wrong[0]} -> {wrong[1]}, planned repairs ${costs[0]:N0} -> ${costs[1]:N0}.");
        Assert.True(affected > 0);
        // Successful diagnosis changes later random draws; paired outcomes need not be monotonic.
        Assert.InRange(correct[1] - correct[0], -50, 50);
        Assert.InRange(wrong[1] - wrong[0], -50, 50);
    }

    [Fact]
    public void Demo_store_over_two_weeks_without_restocking()
    {
        int totalSales = 0;
        for (ulong seed = 1; seed <= 3; seed++)
        {
            var sim = TestContent.NewGame(seed);
            Dev.DemoSetup.Build(sim);
            sim.ProcessCommands();
            long startCash = sim.Ledger.Cash;
            var events = new List<SimEvent>();
            for (int day = 1; day <= 14; day++)
            {
                for (int i = 0; i < SimTime.TicksPerDay; i++)
                {
                    sim.Tick();
                    sim.DrainEvents(events);
                }

                if (day is 3 or 7 or 14)
                {
                    var sales = events.OfType<CarSold>().ToList();
                    _output.WriteLine($"seed {seed} day {day,2}: cash {sim.Ledger.Cash - startCash,8:N0} vs start, {sales.Count} sold "
                                      + $"(avg profit {(sales.Count == 0 ? 0 : sales.Average(s => s.Profit)),5:N0}), {sim.Cars.Count} in stock, "
                                      + $"{events.OfType<CarStolen>().Count()} stolen, {events.OfType<StaffLeft>().Count()} staff left, rep {sim.State.Reputation:P0}");
                }
            }

            totalSales += events.OfType<CarSold>().Count();
        }

        Assert.True(totalSales > 0, "Expected at least some sales across the three 14-day demo runs.");
    }

    [Fact]
    public void Buyers_guide_as_is_vs_warranty_over_six_weeks()
    {
        const int Seeds = 6;
        foreach (var guide in new[] { Inventory.BuyersGuide.AsIs, Inventory.BuyersGuide.Warranty30 })
        {
            foreach (bool fixFirst in new[] { false, true })
            {
                int sold = 0, came = 0, refused = 0, withHidden = 0;
                long revenue = 0, comebackCost = 0, hiddenAtSale = 0, cashDelta = 0;
                double rep = 0;
                for (ulong seed = 1; seed <= Seeds; seed++)
                {
                    var sim = TestContent.NewGame(seed);
                    Dev.DemoSetup.Build(sim);
                    sim.ProcessCommands();
                    var ids = sim.Cars.Keys.ToList();
                    sim.Commands.Enqueue(new Commands.SetBuyersGuidesCommand(ids, guide));
                    if (fixFirst)
                    {
                        sim.Commands.Enqueue(new Commands.SendCarsToReconCommand(ids));
                    }

                    sim.ProcessCommands();
                    long startCash = sim.Ledger.Cash;
                    var events = new List<SimEvent>();
                    for (int day = 1; day <= 42; day++)
                    {
                        for (int i = 0; i < SimTime.TicksPerDay; i++)
                        {
                            sim.Tick();
                            sim.DrainEvents(events);
                        }
                    }

                    var sales = events.OfType<CarSold>().ToList();
                    sold += sales.Count;
                    revenue += sales.Sum(e => e.Price);
                    var backs = events.OfType<CarCameBack>().ToList();
                    came += backs.Count;
                    refused += backs.Count(b => !b.StorePaid);
                    comebackCost += backs.Where(b => b.StorePaid).Sum(b => b.Cost);
                    withHidden += sim.State.SoldCars.Count + backs.Select(b => b.CarId).Distinct().Count();
                    hiddenAtSale += backs.Sum(b => b.Cost) + sim.State.SoldCars.Sum(c => c.Problems.Sum(p => p.RepairCost));
                    cashDelta += sim.Ledger.Cash - startCash;
                    rep += sim.State.Reputation / Seeds;
                }

                _output.WriteLine($"{guide,-10} {(fixFirst ? "fixed up" : "as bought"),-9}: {sold} sold, avg price {(sold == 0 ? 0 : revenue / sold),6:N0}, comebacks cost {(sold == 0 ? 0 : comebackCost / sold),4:N0}/sale, "
                                  + $"~{withHidden} sold with hidden problems; {came} came back ({refused} refused), store paid {comebackCost:N0}, "
                                  + $"hidden total {hiddenAtSale:N0}; cash {cashDelta / Seeds,8:N0}/run, rep {rep:P0}");
            }
        }
    }

    [Fact]
    public void Trim_lineup_sample()
    {
        var content = TestContent.Database;
        var catalog = Catalog.WorldCatalogGenerator.Generate(content, 7, 1985);
        var years = catalog.ModelYearSpecs.Where(s => s.Year == 1985).GroupBy(s => s.ModelId).ToList();
        _output.WriteLine($"1985: {years.Count} models, trims per model: "
            + string.Join(", ", years.GroupBy(g => g.Count()).OrderBy(g => g.Key).Select(g => $"{g.Key} trims x{g.Count()}")));
        foreach (var model in years.Take(12))
        {
            var m = catalog.FindModel(model.Key)!;
            string maker = catalog.FindManufacturer(m.ManufacturerId)!.Name;
            _output.WriteLine($"{maker} {m.Name} ({m.BodyType}): " + string.Join(" | ", model.OrderBy(s => s.TrimLevel).Select(s =>
                $"{(s.TrimName.Length > 0 ? s.TrimName : "base")} ${s.Msrp:N0} {s.Horsepower}hp {s.Equipment.Count} items")));
        }
    }

    [Fact]
    public void Disclosing_vs_hiding_known_problems_over_six_weeks()
    {
        const int Seeds = 6;
        foreach (bool disclose in new[] { true, false })
        {
            int sold = 0, spotted = 0, came = 0, complaints = 0, suspensions = 0, withKnown = 0;
            long revenue = 0, profit = 0, comebackCost = 0;
            double rep = 0;
            for (ulong seed = 1; seed <= Seeds; seed++)
            {
                var sim = TestContent.NewGame(seed);
                Dev.DemoSetup.Build(sim);
                sim.ProcessCommands();
                withKnown += sim.Cars.Values.Count(c => sim.Guide.KnownRepairCost(c) > 0);
                foreach (var car in sim.Cars.Values)
                {
                    sim.Commands.Enqueue(new Commands.SetDisclosureCommand(car.Id, disclose));
                }

                sim.ProcessCommands();
                var events = new List<SimEvent>();
                for (int day = 1; day <= 42; day++)
                {
                    for (int i = 0; i < SimTime.TicksPerDay; i++)
                    {
                        sim.Tick();
                        sim.DrainEvents(events);
                    }
                }

                var sales = events.OfType<CarSold>().ToList();
                sold += sales.Count;
                revenue += sales.Sum(e => e.Price);
                profit += sales.Sum(e => e.Profit);
                spotted += events.OfType<ConcealedProblemSpotted>().Count();
                var backs = events.OfType<CarCameBack>().ToList();
                came += backs.Count(b => b.Concealed);
                comebackCost += backs.Where(b => b.StorePaid).Sum(b => b.Cost) + events.OfType<ComplaintFiled>().Sum(c => c.Fine);
                complaints += events.OfType<ComplaintFiled>().Count();
                suspensions += events.OfType<LicenceSuspended>().Count();
                rep += sim.State.Reputation / Seeds;
            }

            _output.WriteLine($"{(disclose ? "tell buyers" : "keep quiet"),-11}: {withKnown} cars with known problems, {sold} sold, avg price {(sold == 0 ? 0 : revenue / sold),6:N0}, "
                              + $"sale profit {profit / Seeds,7:N0}/run, comebacks+fines {comebackCost / Seeds,6:N0}/run; spotted on test drives {spotted}, "
                              + $"concealed comebacks {came}, complaints {complaints}, suspensions {suspensions}, rep {rep:P0}");
        }
    }

    /// <summary>Bids live on one lot: one step whenever outbid while the next bid is at most <paramref name="limit"/>.</summary>
    internal static void BidLive(Simulation sim, Inventory.AuctionLot lot, long limit, bool jumpAtGoingOnce = false, List<SimEvent>? events = null)
    {
        sim.Commands.Enqueue(new Commands.StartAuctionCommand(lot.Id));
        sim.ProcessCommands();
        for (int i = 0; i < 3000 && sim.LiveAuction is { Finished: false } run; i++)
        {
            if (!run.PlayerLeads && run.NextBid <= limit)
            {
                bool jump = jumpAtGoingOnce && run.Calls >= 1 && run.HasBid && run.NextBid * 1.1 < limit;
                sim.Commands.Enqueue(new Commands.AuctionBidCommand(jump ? Commands.AuctionBidCommand.JumpSteps : 1));
            }

            sim.Commands.Enqueue(new Commands.AuctionBeatCommand());
            sim.ProcessCommands();
            sim.DrainEvents(events ?? []);
        }
    }

    [Fact]
    public void Auction_strategies()
    {
        var strategies = new (string Name, Action<Simulation, Inventory.AuctionLot> Play)[]
        {
            ("absentee max = book", (sim, lot) => { sim.Commands.Enqueue(new Commands.PlaceBidCommand(lot.Id, sim.Guide.AuctionWholesale(sim.FindAnyCar(lot.CarId)!))); sim.ProcessCommands(); }),
            ("live up to book", (sim, lot) => BidLive(sim, lot, sim.Guide.AuctionWholesale(sim.FindAnyCar(lot.CarId)!))),
            ("live up to book, jumps", (sim, lot) => BidLive(sim, lot, sim.Guide.AuctionWholesale(sim.FindAnyCar(lot.CarId)!), jumpAtGoingOnce: true)),
            ("inspect, live up to book", (sim, lot) =>
            {
                sim.Commands.Enqueue(new Commands.InspectLotCommand(lot.Id));
                sim.ProcessCommands();
                BidLive(sim, lot, sim.Guide.AuctionWholesale(sim.FindAnyCar(lot.CarId)!));
            }),
            ("live up to book +10%", (sim, lot) => BidLive(sim, lot, (long)(sim.Guide.AuctionWholesale(sim.FindAnyCar(lot.CarId)!) * 1.1))),
        };

        int totalWon = 0;
        foreach (var (name, play) in strategies)
        {
            int lots = 0, won = 0;
            double paidVsRetail = 0, lemonsBought = 0;
            for (ulong seed = 1; seed <= 8; seed++)
            {
                var sim = TestContent.NewGame(seed);
                sim.State.Rules.Sandbox = true;
                InventoryTests.Run(sim, new Commands.PaintFloorCommand(0, new Grid.TileRect(8, 20, 40, 15), "asphalt"));
                InventoryTests.AddStalls(sim, sim.State.Auction.Lots.Count);
                foreach (var lot in sim.State.Auction.Lots.ToList())
                {
                    lots++;
                    play(sim, lot);
                    if (lot.Status == Inventory.LotStatus.Won)
                    {
                        won++;
                        var car = sim.FindAnyCar(lot.CarId)!;
                        // Floor-value junk bought at opening + buyerFee must not turn an automatic instant wholesale profit.
                        if (car.Year <= 1980 && sim.Guide.Wholesale(car) <= Inventory.MarketGuide.SalvageFloor)
                        {
                            long minAcquisition = lot.OpeningBid + sim.BuyerFeeFor(lot.OpeningBid);
                            Assert.True(minAcquisition >= Inventory.MarketGuide.SalvageFloor,
                                $"Opening bid {lot.OpeningBid} + fee <= salvage floor on car {car.Id}.");
                        }

                        // What the car is really worth once every problem is known, at retail.
                        paidVsRetail += (double)lot.SoldFor / Math.Max(1, sim.Guide.TrueRetail(car));
                        lemonsBought += car.Defects.Any(d => !d.Known) ? 1 : 0;
                    }
                }
            }

            totalWon += won;
            _output.WriteLine($"{name,-26}: won {won,3}/{lots} ({(double)won / lots,4:P0}), paid {(won == 0 ? 0 : paidVsRetail / won),5:P0} of true retail, "
                              + $"{(won == 0 ? 0 : lemonsBought / won),4:P0} still had hidden problems");
        }

        Assert.True(totalWon > 0, "Expected auction strategies to win at least some lots.");
    }

    /// <summary>
    /// A sensible new player from the starter lot: adds six stalls and a break room, hires a salesperson on day one,
    /// buys live at the auction up to book value + 5% each Monday to fill empty stalls, prices at the default markup.
    /// </summary>
    /// <summary>
    /// Selling at auction has to earn something over a dealer's offer today (it takes days and may not sell), and
    /// buying lots just to send them back must still lose money.
    /// </summary>
    [Fact]
    public void Auction_selling_beats_a_dealer_but_flipping_lots_does_not_pay()
    {
        double ratio = 0, flip = 0;
        int cars = 0, flips = 0;
        for (ulong seed = 1; seed <= 60; seed++)
        {
            var sim = TestContent.NewGame(seed);
            foreach (var lot in sim.State.Auction.Lots)
            {
                var car = sim.FindAnyCar(lot.CarId)!;
                var (hammer, _) = sim.DrawConsignmentSale(car, sim.State.Random);
                long net = hammer - sim.SellerFeeFor(hammer);
                ratio += (double)net / sim.Guide.Wholesale(car);
                cars++;

                // Bought with the starting bid and sent straight back.
                long max = Commands.PlaceBidsCommand.MaxBidFor(sim.Guide.AuctionWholesale(car), Commands.PlaceBidsCommand.DefaultPctOfDealerPrice);
                if (max > lot.RivalTopBid)
                {
                    long price = Math.Max(lot.OpeningBid, Math.Min(max, lot.RivalTopBid + Inventory.AuctionHouse.Step(lot.RivalTopBid)));
                    flip += net - price - sim.BuyerFeeFor(price);
                    flips++;
                }
            }
        }

        _output.WriteLine($"consigned: {ratio / cars:0.00}x a dealer's offer; bought and sent back: {flip / flips:N0} a car over {flips}");
        Assert.InRange(ratio / cars, 1.04, 1.15);
        Assert.True(flip / flips < 0, "Flipping auction lots pays.");
    }

    [Fact]
    public void New_career_first_three_weeks()
    {
        int totalBought = 0, totalSold = 0;
        for (ulong seed = 1; seed <= 3; seed++)
        {
            var sim = TestContent.NewGame(seed);
            Building.StarterLot.Build(sim);
            long startCash = sim.Ledger.Cash;
            for (int i = 0; i < 6; i++)
            {
                sim.Commands.Enqueue(new Commands.PlaceStallCommand(0, new Grid.TileCoord(29 + i * 3, 28), Grid.GridRotation.R180));
            }

            // A break room beside the washroom, as the warnings ask.
            var breakRoom = new Grid.TileRect(20, 21, 4, 3);
            sim.Commands.Enqueue(new Commands.BuildRoomCommand(0, breakRoom, "linoleum", Grid.Direction.South));
            sim.Commands.Enqueue(new Commands.PlaceObjectCommand(0, "break_table", new Grid.TileCoord(20, 21), Grid.GridRotation.R0));
            sim.Commands.Enqueue(new Commands.PlaceObjectCommand(0, "coffee_machine", new Grid.TileCoord(23, 21), Grid.GridRotation.R0));

            if (sim.State.Candidates.FirstOrDefault(c => c.Role == "salesperson") is { } seller)
            {
                sim.Commands.Enqueue(new Commands.HireCommand(seller.Id));
            }

            sim.ProcessCommands();
            var events = new List<SimEvent>();
            for (int day = 0; day < 21; day++)
            {
                if (sim.Calendar.IsAuctionDay(day))
                {
                    foreach (var lot in sim.State.Auction.Lots.Where(l => l.Status == Inventory.LotStatus.Open).ToList())
                    {
                        if (sim.World.Ground.Stalls.Count(s => s.IsFree) <= sim.Cars.Values.Count(c => c.Status == Inventory.CarStatus.AwaitingStall))
                        {
                            break;
                        }

                        BidLive(sim, lot, (long)(sim.Guide.AuctionWholesale(sim.FindAnyCar(lot.CarId)!) * 1.05), events: events);
                    }
                }

                for (int i = 0; i < SimTime.TicksPerDay; i++)
                {
                    sim.Tick();
                    sim.DrainEvents(events);
                }

                if (day is 6 or 13 or 20)
                {
                    var sales = events.OfType<CarSold>().ToList();
                    long equity = sim.Ledger.Cash + sim.Cars.Values.Sum(c => c.TotalInvested) - sim.Ledger.FloorplanBalance;
                    _output.WriteLine($"seed {seed} week {day / 7 + 1}: equity {equity - startCash,7:N0}, cash {sim.Ledger.Cash - startCash,7:N0} vs start, floorplan {sim.Ledger.FloorplanBalance,7:N0}, "
                                      + $"{events.OfType<AuctionWon>().Count()} bought, {sales.Count} sold (avg profit {(sales.Count == 0 ? 0 : sales.Average(s => s.Profit)),5:N0}), "
                                      + $"{sim.Cars.Count} in stock, rep {sim.State.Reputation:P0}, staff left: "
                                      + string.Join(", ", events.OfType<StaffLeft>().Select(e => $"{e.Reason} (day {e.Tick / SimTime.TicksPerDay})")));
                    foreach (var s in sim.Staff)
                    {
                        _output.WriteLine($"    {s.Role}: energy {s.Energy:0} hunger {s.Hunger:0} bladder {s.Bladder:0} bad days {s.BadDays}");
                    }
                }
            }

            totalBought += events.OfType<AuctionWon>().Count();
            totalSold += events.OfType<CarSold>().Count();
            Assert.False(sim.State.Rules.Bankrupt, $"Seed {seed} went bankrupt in first 3 weeks.");
        }

        Assert.True(totalBought > 0 && totalSold > 0, $"Expected active starter lot buying ({totalBought}) and selling ({totalSold}).");
    }

    [Fact]
    public void Demo_store_sales_by_markup_with_a_salesperson()
    {
        var salesByMarkup = new List<int>();
        foreach (double markup in new[] { 0.0, 0.05, 0.08, 0.12, 0.16 })
        {
            int sales = 0, unhappy = 0, days = 0, daysCount = 0, left = 0;
            long profit = 0;
            double rep = 0;
            for (ulong seed = 1; seed <= 4; seed++)
            {
                var sim = TestContent.NewGame(seed);
                Dev.DemoSetup.Build(sim);
                sim.ProcessCommands();
                sim.Commands.Enqueue(new Commands.PriceAllAtGuideCommand(markup));
                sim.ProcessCommands();
                var events = new List<SimEvent>();
                for (int i = 0; i < SimTime.TicksPerDay * 12; i++)
                {
                    sim.Tick();
                    sim.DrainEvents(events);
                }

                sales += events.OfType<CarSold>().Count();
                unhappy += events.OfType<CustomerLeft>().Count(e => e.Unhappy);
                profit += events.OfType<CarSold>().Sum(e => e.Profit);
                rep += sim.State.Reputation;
                var retail = sim.Ledger.Disposals.Where(d => d.Kind == Economy.DisposalKind.Retail).ToList();
                days += retail.Sum(d => d.DaysInStock);
                daysCount += retail.Count;
                left += sim.Cars.Count;
            }

            salesByMarkup.Add(sales);
            _output.WriteLine($"markup {markup,5:P0}: {sales / 4.0,4:0.0} sold per store in 12 days (8 cars + trade-ins), {(daysCount == 0 ? 0 : (double)days / daysCount),4:0.0} days to sell, "
                              + $"{left / 4.0,3:0.0} left, avg profit {(sales == 0 ? 0 : profit / sales),6:N0}, profit {profit / 4,7:N0}, {unhappy / 48.0,4:0.0} unhappy/day, rep {rep / 4,4:P0}");
        }

        Assert.True(salesByMarkup[0] >= salesByMarkup[^1], $"Expected 0% markup sales ({salesByMarkup[0]}) >= 16% markup sales ({salesByMarkup[^1]}).");
    }

    [Fact]
    public void Sales_by_markup_over_five_days()
    {
        var salesByMarkup = new List<int>();
        foreach (double markup in new[] { -0.05, 0.0, 0.05, 0.12, 0.2 })
        {
            int arrivals = 0, sales = 0, walkouts = 0;
            long profit = 0;
            for (ulong seed = 1; seed <= 3; seed++)
            {
                var sim = CustomerTests.StockedLot(cars: 12, markup: markup, seed: seed);
                var events = new List<SimEvent>();
                for (int i = 0; i < SimTime.TicksPerDay * 5; i++)
                {
                    sim.Tick();
                    sim.DrainEvents(events);
                }

                arrivals += events.OfType<CustomerArrived>().Count();
                sales += events.OfType<CarSold>().Count();
                walkouts += events.OfType<CustomerLeft>().Count(e => e.Unhappy);
                profit += events.OfType<CarSold>().Sum(e => e.Profit);
            }

            salesByMarkup.Add(sales);
            _output.WriteLine($"markup {markup,6:P0}: {arrivals / 15.0,5:0.0} visits/day, {sales / 15.0,4:0.0} sales/day, "
                              + $"{walkouts / 15.0,4:0.0} unhappy/day, avg profit/sale {(sales == 0 ? 0 : profit / sales),6:N0}");
        }

        Assert.True(salesByMarkup[0] >= salesByMarkup[^1], $"Expected -5% markup sales ({salesByMarkup[0]}) >= +20% markup sales ({salesByMarkup[^1]}).");
    }

    /// <summary>
    /// Layer 3 Realism Audit: generates 20 procedural career histories (1970-1985) x 500 used vehicles = 10,000 cars
    /// and asserts national reliability rankings, plausible failure rates, cascade rates, and dealer recon margins.
    /// </summary>
    [Fact]
    public void Vehicle_realism_audit_ten_thousand_cars()
    {
        var content = TestContent.Database;
        var nationHealthSum = new Dictionary<string, double>(StringComparer.Ordinal);
        var nationCount = new Dictionary<string, int>(StringComparer.Ordinal);
        long totalCascades = 0;
        long totalCars = 0;

        for (ulong seed = 1; seed <= 20; seed++)
        {
            var catalog = Catalog.WorldCatalogGenerator.Generate(content, seed, 1985);
            int activeMakers = catalog.Manufacturers.Count(m => !m.IsOrphan);
            int orphanMakers = catalog.Manufacturers.Count(m => m.IsOrphan);
            Assert.InRange(activeMakers, 8, 12);
            Assert.InRange(orphanMakers, 0, 2);

            var guide = new Inventory.MarketGuide(content, 1985, catalog);
            var rng = new SimRandom(seed * 1009 + 7);

            int fourYrCount = 0;
            int fourYrFailingSum = 0;
            double reconPctSum = 0;
            int seedCascades = 0;

            for (int i = 0; i < 500; i++)
            {
                var car = Inventory.CarFactory.Create(content, catalog, rng, i + 1, 1985);
                var spec = catalog.FindSpec(car.ModelYearSpecId)!;
                var maker = catalog.FindManufacturer(spec.ManufacturerId)!;

                double ptHealth = (car.SystemHealth(Vehicles.VehicleSystem.EngineCore, content)
                                   + car.SystemHealth(Vehicles.VehicleSystem.TransmissionDrivetrain, content)) / 2.0;
                nationHealthSum[maker.NationId] = nationHealthSum.GetValueOrDefault(maker.NationId) + ptHealth;
                nationCount[maker.NationId] = nationCount.GetValueOrDefault(maker.NationId) + 1;

                int failingOrFailed = car.Parts.Count(p => p.FaultState is Vehicles.PartFaultState.Failing or Vehicles.PartFaultState.Failed);
                if (1985 - car.Year is >= 3 and <= 5)
                {
                    fourYrCount++;
                    fourYrFailingSum += failingOrFailed;
                }

                long reconCost = car.Defects.Sum(d => (long)(content.Defects.TryGet(d.DefectId, out var def) ? def.RepairCost : 0));
                reconPctSum += reconCost / (double)Math.Max(300, guide.Retail(car));
                if (car.PriorLifeCascadesCount > 0)
                {
                    seedCascades++;
                }
            }

            totalCascades += seedCascades;
            totalCars += 500;

            double meanFourYrFaults = fourYrCount == 0 ? 0 : fourYrFailingSum / (double)fourYrCount;
            double meanReconPct = reconPctSum / 500.0;
            _output.WriteLine($"seed {seed,2}: {activeMakers} makers (+{orphanMakers} orphan), {catalog.Quirks.Count,2} quirks, "
                              + $"3-5yr mean failing parts {meanFourYrFaults:0.00}, recon/retail {meanReconPct:P1}, cascades {seedCascades}/500");

            Assert.InRange(meanFourYrFaults, 0.25, 3.00);
            Assert.InRange(meanReconPct, 0.01, 0.35);
        }

        double japanAvg = nationHealthSum["japan"] / nationCount["japan"];
        double usaAvg = nationHealthSum["usa"] / nationCount["usa"];
        double europeAvg = nationHealthSum["europe"] / nationCount["europe"];
        double cascadeRate = totalCascades / (double)totalCars;

        _output.WriteLine($"Aggregate 10,000-car powertrain health: Japan {japanAvg:0.0}, USA {usaAvg:0.0}, Europe {europeAvg:0.0}; cascade rate {cascadeRate:P2}");

        Assert.True(japanAvg > usaAvg, $"Expected Japan ({japanAvg:0.0}) > USA ({usaAvg:0.0}) powertrain health.");
        Assert.True(japanAvg > europeAvg, $"Expected Japan ({japanAvg:0.0}) > Europe ({europeAvg:0.0}) powertrain health.");
        Assert.InRange(cascadeRate, 0.002, 0.30);
    }

    /// <summary>
    /// Simulates a full 12-short-month year (96 days, Mar 1985 -> Mar 1986) verifying segment index stability,
    /// monthly book updates, smooth daily book transitions (no Jan-1 cliff), emerging makers arriving in 1986,
    /// and ensuring holding a collector car on floorplan does NOT yield free carrying arbitrage.
    /// </summary>
    [Fact]
    public void Market_moves_across_twelve_short_months_1985_to_1986()
    {
        var sim = TestContent.NewGame(seed: 1985);
        var events = new List<SimEvent>();

        var sedanSpec = sim.State.Catalog.ModelYearSpecs
            .First(s => s.Year == 1983 && s.MarketSegmentId == "family");
        var sampleSedan = new Inventory.Car(99001, sedanSpec.ModelId, sedanSpec.Year, 35_000, 80, "blue", [])
        {
            ModelYearSpecId = sedanSpec.Id,
        };
        var collectorCar = new Inventory.Car(99002, sedanSpec.ModelId, 1964, 48_000, 88, "red", [])
        {
            ModelYearSpecId = sedanSpec.Id,
        };

        long prevSedanBook = sim.Guide.Retail(sampleSedan);
        long initialCollectorRetail = sim.Guide.Retail(collectorCar);
        double maxSingleDayDropPct = 0.0;

        int totalDays = sim.Calendar.DaysPerMonth * 12; // 96 days = 1 full short year
        for (int day = 0; day < totalDays; day++)
        {
            for (int tick = 0; tick < SimTime.TicksPerDay; tick++)
            {
                sim.Tick();
                sim.DrainEvents(events);
            }

            long bookToday = sim.Guide.Retail(sampleSedan);
            if (prevSedanBook > 0)
            {
                double dropPct = (prevSedanBook - bookToday) / (double)prevSedanBook;
                maxSingleDayDropPct = Math.Max(maxSingleDayDropPct, dropPct);
            }

            prevSedanBook = bookToday;
            foreach (var seg in sim.Market.Segments.Values)
            {
                Assert.InRange(seg.WholesaleIndex, 0.65, 1.45);
                Assert.InRange(seg.RetailIndex, 0.65, 1.45);
                Assert.InRange(seg.PublishedBookIndex, 0.65, 1.45);
            }
        }

        int bookUpdates = events.OfType<MarketBookUpdated>().Count();
        long endCollectorRetail = sim.Guide.Retail(collectorCar);
        double collectorGainPct = (endCollectorRetail - initialCollectorRetail) / (double)Math.Max(1, initialCollectorRetail);
        double annualFloorplanCostPct = sim.Content.Balance.Floorplan.DailyInterestRate * totalDays;

        _output.WriteLine($"96-day market sweep -> {sim.Clock.CurrentDate.FormatMonthYear()}: {bookUpdates} book updates, "
                          + $"{sim.Market.News.Count} news items, makers={sim.State.Catalog.Manufacturers.Count}, "
                          + $"max single-day book drop={maxSingleDayDropPct:P2}, collector change={collectorGainPct:P1} vs floorplan {annualFloorplanCostPct:P1}");

        Assert.Equal(12, bookUpdates);
        Assert.True(sim.Clock.CurrentDate.Year >= 1986);
        Assert.Equal(1986, sim.State.Catalog.CurrentIndustryYear);
        Assert.True(sim.State.Catalog.Manufacturers.Any(m => m.NationId == "emerging"), "Expected emerging automakers in 1986.");
        Assert.True(maxSingleDayDropPct < 0.08, $"Expected smooth depreciation without severe cliff (got {maxSingleDayDropPct:P2}).");
        Assert.True(collectorGainPct < annualFloorplanCostPct * 0.6, $"Collector appreciation ({collectorGainPct:P1}) must remain well below floorplan cost ({annualFloorplanCostPct:P1}).");
    }

    /// <summary>Shoppers can only buy what turns up used, so no kind of buyer may want far more than the market offers.</summary>
    [Fact]
    public void BalanceReport_used_cars_on_offer_against_the_buyers_who_want_them()
    {
        const int seeds = 8, draws = 600;
        var supply = Market.Demographics.All.ToDictionary(id => id, _ => 0);
        var price = Market.Demographics.All.ToDictionary(id => id, _ => new List<long>());
        for (ulong seed = 1; seed <= seeds; seed++)
        {
            var sim = TestContent.NewGame(seed: seed);
            var rng = new Core.SimRandom(seed);
            for (int i = 0; i < draws; i++)
            {
                var car = Inventory.CarFactory.Create(sim.Content, sim.State.Catalog, rng, i + 1, 1985);
                string id = sim.Guide.SegmentIdFor(car);
                supply[id]++;
                price[id].Add(sim.Guide.Retail(car));
            }
        }

        var wanted = TestContent.Database.Segments.ToDictionary(d => d.Id, d => d.BuyerShare);
        double allWanted = wanted.Values.Sum();
        foreach (string id in Market.Demographics.All)
        {
            double offered = supply[id] / (double)(seeds * draws), asked = wanted[id] / allWanted;
            var sorted = price[id].Order().ToList();
            _output.WriteLine($"{id}: {offered:P1} of used cars, {asked:P1} of buyers who want one thing, middle price {sorted[sorted.Count / 2]:N0}");
            Assert.True(offered >= asked * 0.6, $"{id}: {offered:P1} offered against {asked:P1} wanted.");
        }
    }

    /// <summary>A kind of buyer who can rarely afford the cars they came for is a kind the player can't sell to.</summary>
    [Theory]
    [InlineData("used_lot_1985")]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void BalanceReport_shoppers_who_can_afford_the_cars_they_came_for(string scenario)
    {
        const int seeds = 6, cars = 150, shoppers = 400;
        var results = new Dictionary<string, double>();
        foreach (string id in Market.Demographics.All)
        {
            long within = 0, pairs = 0;
            var prices = new List<long>();
            for (ulong seed = 1; seed <= seeds; seed++)
            {
                var sim = Building.PlayableScenarios.Create(TestContent.Database, scenario, seed);
                var rng = new Core.SimRandom(seed * 31);
                var asked = Enumerable.Range(0, cars).Select(i => Inventory.MarketGuide.StickerFor(
                    sim.Guide.Retail(Inventory.CarFactory.Create(sim.Content, sim.State.Catalog, rng, 100_000 + i, 1985, id)),
                    sim.Content.Balance.Inventory.DefaultMarkup)).ToList();
                prices.AddRange(asked);
                for (int i = 0; i < shoppers; i++)
                {
                    double budget = sim.TypicalBudgetFor(id)
                        * Math.Exp(Inventory.CarFactory.Normal(rng, 0, sim.Content.Balance.Customers.BudgetSpread));
                    within += asked.Count(price => price <= budget * 1.1);
                    pairs += asked.Count;
                }
            }

            results[id] = within / (double)pairs;
            prices.Sort();
            _output.WriteLine($"{scenario} {id}: middle asking price {prices[prices.Count / 2]:N0}, within budget {results[id]:P0}");
        }

        foreach (var (id, share) in results)
        {
            Assert.True(share >= 0.35, $"{scenario}: only {share:P0} of {id} cars are within a {id} shopper's budget.");
        }
    }
}
