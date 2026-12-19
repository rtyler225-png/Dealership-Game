using DealershipTycoon.Game.UI;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using Xunit.Abstractions;

namespace DealershipTycoon.Sim.Tests;

public class RegionalManagementTests(ITestOutputHelper output)
{
    [Fact]
    public void Regional_shop_and_stock_policies_coexist_across_a_mid_inspection_reload()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "regional_late", 17);
        var events = new List<SimEvent>();
        void Issue(ISimCommand command)
        {
            var result = command.Execute(sim);
            Assert.True(result.Succeeded, result.Error);
        }
        var used = sim.Cars.Values.Where(c => !c.IsFactoryNew && !c.IsServiceVehicle && sim.IsForSale(c)).ToList();
        int protectedId = used[0].Id;
        var jobs = used.Skip(1).Take(3).Select(c => c.Id).ToArray();
        int mechanic = sim.Staff.First(s => s.Role == "recon_tech").Id;
        Issue(new SetSkipAutoWholesaleCommand(protectedId, true));
        Issue(new SetSkipMarkdownsCommand(protectedId, true));
        Issue(new SetStickerPriceCommand(protectedId, 500_000));
        Issue(new SetMarkdownPolicyCommand(new(true, 1, 2, 3, 200)));
        Issue(new SetWholesalePolicyCommand(new(true, 3, -500, 1)));
        Issue(new SetAuctionBuyingRuleCommand(new(true, MaxAge: 18, RequireInspection: true)));
        foreach (int id in jobs) Issue(new SendToReconCommand(id, true));
        Issue(new MoveRepairsCommand([jobs[2]], RepairMove.Front));
        Issue(new AssignRepairMechanicCommand(jobs, mechanic));
        bool reloaded = false;
        var finish = sim.Clock.Tick + SimTime.TicksPerDay * sim.Calendar.DaysPerMonth;
        int lastDay = -1;
        while (sim.Clock.Tick < finish)
        {
            if (lastDay != sim.Today)
            {
                lastDay = sim.Today;
                if (sim.ParkingRoom > 0 && sim.Calendar.IsAuctionDay(lastDay))
                {
                    var lots = sim.State.Auction.Lots.Where(l => l.Status == LotStatus.Open).Take(6).ToArray();
                    if (lots.Length > 0)
                    {
                        var ids = lots.Select(l => l.Id).ToArray();
                        Issue(new InspectLotsCommand(ids));
                        Issue(new PlaceBidsCommand(ids, 1.2, Budget: 25_000, MaxCars: 2, MinimumGross: 200));
                        var won = lots.Where(l => l.Status == LotStatus.Won).ToList();
                        Assert.True(won.Count <= 2);
                        Assert.All(won, lot => Assert.True(lot.Inspected));
                        Assert.True(won.Sum(l => l.SoldFor + sim.BuyerFeeFor(l.SoldFor)) <= 25_000);
                    }
                }
            }
            sim.Tick();
            sim.DrainEvents(events);
            if (!reloaded && sim.FindCar(jobs[2]) is { ReconStep: "teardown" } car)
            {
                Assert.Equal(mechanic, Assert.Single(sim.People.Values, p => p.Staff?.Task == StaffTask.Inspecting).Staff!.StaffId);
                long left = car.ReconTicksLeft;
                var save = sim.CreateSave();
                Assert.Equal(SaveData.CurrentVersion, save.Version);
                sim = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(save)));
                Assert.Equal(left, sim.ForecastRepair(sim.Cars[jobs[2]]).LaborTicks);
                Assert.All(jobs, id => Assert.Equal(mechanic, sim.Cars[id].RepairMechanicId));
                Assert.True(sim.State.Rules.Markdowns.Enabled && sim.State.Rules.AutoWholesale.Enabled && sim.State.Rules.AuctionBuying.Enabled);
                reloaded = true;
            }
            if (sim.Clock.Tick % SimTime.TicksPerHour == 0)
            {
                foreach (var id in jobs)
                    if (sim.FindCar(id)?.ActiveReconPlan?.AwaitingApproval == true) Issue(new ApproveReconPlanCommand(id));
                Assert.Equal(sim.Cars.Values.Sum(c => c.FloorplanOwed), sim.Ledger.FloorplanBalance);
                Assert.Equal(sim.State.ReconQueue.Count, sim.State.ReconQueue.Distinct().Count());
            }
        }
        var repaired = events.OfType<ReconFinished>().Where(e => jobs.Contains(e.CarId)).ToList();
        var wholesale = events.OfType<CarWholesaled>().ToList();
        var cuts = events.OfType<StockMarkedDown>().ToList();
        output.WriteLine($"Reserved jobs finished {repaired.Count}, markdowns {cuts.Sum(c => c.Count)}, dealer sales {wholesale.Count}, auction wins {events.OfType<AuctionWon>().Count()}, retail sales {events.OfType<CarSold>().Count()}");
        Assert.True(reloaded);
        Assert.NotEmpty(wholesale);
        Assert.NotEmpty(events.OfType<AuctionWon>());
        Assert.NotEmpty(events.OfType<CarSold>());
        Assert.Equal(jobs.Length, repaired.Count);
        Assert.Equal(jobs.Length, repaired.Select(e => e.CarId).Distinct().Count());
        Assert.All(wholesale, e => Assert.True(e.Profit >= -500 && e.CarId != protectedId));
        Assert.All(wholesale.GroupBy(e => e.Tick / SimTime.TicksPerDay), day => Assert.Single(day));
        Assert.NotEmpty(cuts);
        Assert.Equal(500_000, sim.Cars[protectedId].StickerPrice);
        Assert.False(sim.State.Rules.Bankrupt);
        var history = sim.State.WorldHistory.Where(e => e.Category == "Inventory automation").ToArray();
        Assert.Equal(cuts.Count + wholesale.Count, history.Length);
        foreach (var cut in cuts)
            Assert.Equal(cut.Count, Assert.Single(history, h => h.Tick == cut.Tick && h.Headline.StartsWith("Automatic price cuts")).Detail.Split('\n').Length);
        foreach (var sale in wholesale)
            Assert.Contains(sale.Description, Assert.Single(history, h => h.Tick == sale.Tick && h.Headline.StartsWith("Automatic dealer sales")).Detail);
        var restored = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(history, restored.State.WorldHistory.Where(e => e.Category == "Inventory automation"));
        var wiki = new WikiDatabase(restored);
        Assert.Equal(history.Length, wiki.Query(new(WikiCategory.WorldLog, "Inventory automation")).Count);
        var soldVin = used.First(c => c.Id == wholesale[0].CarId).Vin;
        Assert.NotEmpty(soldVin);
        Assert.Single(wiki.Query(new(WikiCategory.WorldLog, $"Inventory automation dealer {soldVin}")));
        Assert.Equal(restored.Cars.Values.Sum(c => c.FloorplanOwed), restored.Ledger.FloorplanBalance);
    }
}
