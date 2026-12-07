using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class DisclosureTests
{
    private static Simulation Demo()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        sim.DrainEvents([]);
        return sim;
    }

    /// <summary>A used car whose only problem is one defect the store already knows about.</summary>
    private static Car CarWithOneKnownDefect(Simulation sim, out string defectName)
    {
        var car = sim.Cars.Values.First(c => !c.IsFactoryNew);
        car.MutableDefects.Clear();
        foreach (var part in car.Parts)
        {
            part.FaultState = PartFaultState.Healthy;
        }

        var def = sim.Content.Defects.First(d => d.RepairCost > 0);
        car.MutableDefects.Add(new CarDefect(def.Id, known: true));
        defectName = def.Name;
        return car;
    }

    private static List<SimEvent> SellConcealedAndRunDay(Simulation sim, long cost)
    {
        sim.State.MutableSoldCars.Add(new SoldCar(77, "1979 Test Car", sim.Today, 3000, BuyersGuide.AsIs,
            [new HiddenProblem("Bad radiator", cost, Chance: 1.0, Concealed: true)]));
        Comebacks.CheckDaily(sim);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        return events;
    }

    [Fact]
    public void Keeping_quiet_lets_buyers_value_the_car_as_clean_and_the_sale_remembers_what_was_hidden()
    {
        var sim = Demo();
        var car = CarWithOneKnownDefect(sim, out string name);
        Assert.True(car.DiscloseProblems);
        Assert.Equal(sim.Guide.Retail(car), sim.Guide.BuyerValue(car));

        Assert.True(new SetDisclosureCommand(car.Id, false).Execute(sim).Succeeded);
        Assert.True(sim.Guide.BuyerValue(car) > sim.Guide.Retail(car));

        Comebacks.RecordSale(sim, car, "the car", 4000);
        var problem = Assert.Single(Assert.Single(sim.State.SoldCars).Problems);
        Assert.Equal(name, problem.Name);
        Assert.True(problem.Concealed);
        Assert.False(new SetDisclosureCommand(999_999, true).Execute(sim).Succeeded);
    }

    [Fact]
    public void A_disclosed_known_problem_never_comes_back()
    {
        var sim = Demo();
        var car = CarWithOneKnownDefect(sim, out _);
        Comebacks.RecordSale(sim, car, "the car", 4000);
        Assert.Empty(sim.State.SoldCars);
    }

    [Fact]
    public void A_hidden_problem_found_after_the_sale_costs_half_again_the_repair_even_as_is()
    {
        var sim = Demo();
        new SetSalesPolicyCommand(BuyersGuide.AsIs, 0).Execute(sim); // no goodwill at all
        long cash = sim.Ledger.Cash;
        double rep = sim.State.Reputation;

        var events = SellConcealedAndRunDay(sim, 1000);

        var back = events.OfType<CarCameBack>().Single();
        Assert.True(back.Concealed);
        Assert.True(back.StorePaid);
        Assert.Equal(1500, back.Cost);
        Assert.Contains(sim.Ledger.Entries, e => e.Category == LedgerCategory.Comebacks && e.Amount == -1500);
        long fines = events.OfType<ComplaintFiled>().Sum(c => c.Fine);
        Assert.Equal(cash - 1500 - fines, sim.Ledger.Cash);
        Assert.True(sim.State.Reputation <= rep + Comebacks.ConcealedReputation + 1e-9);
    }

    [Fact]
    public void Complaints_bring_growing_fines_and_the_third_suspends_the_licence()
    {
        var sim = Demo();
        var complaints = new List<ComplaintFiled>();
        LicenceSuspended? suspended = null;
        for (int i = 0; i < 200 && suspended is null; i++)
        {
            var events = SellConcealedAndRunDay(sim, 200);
            complaints.AddRange(events.OfType<ComplaintFiled>());
            suspended = events.OfType<LicenceSuspended>().SingleOrDefault();
        }

        Assert.NotNull(suspended);
        Assert.Equal([750L, 1500L, 2250L], complaints.Select(c => c.Fine));
        Assert.Equal([1, 2, 3], complaints.Select(c => c.ComplaintsThisYear));
        Assert.Equal(sim.Today + Comebacks.SuspensionDays, suspended.UntilDay);
        Assert.True(Comebacks.Suspended(sim));
        Assert.Equal(0, Comebacks.ComplaintsThisYear(sim));
        var records = sim.State.WorldHistory.Where(entry => entry.Category == Comebacks.HistoryCategory).ToList();
        Assert.Equal(3, records.Count(entry => entry.Headline.StartsWith("State complaint", StringComparison.Ordinal)));
        Assert.Contains(records, entry => entry.Detail.Contains("paid a $2,250 fine", StringComparison.Ordinal));
        Assert.Equal("Dealer licence suspended", records[^1].Headline);
    }

    [Fact]
    public void Old_complaints_drop_off_after_a_year()
    {
        var sim = Demo();
        sim.State.MutableComplaints.Add(sim.Today - Comebacks.ComplaintMemoryDays);
        sim.State.MutableComplaints.Add(sim.Today - 10);
        Assert.Equal(1, Comebacks.ComplaintsThisYear(sim));
    }

    [Fact]
    public void No_customers_come_while_the_licence_is_suspended()
    {
        var sim = CustomerTests.StockedLot(cars: 8, markup: -0.05);
        sim.State.LicenceSuspendedUntilDay = sim.Today + 3;
        int most = 0;
        for (int i = 0; i < SimTime.TicksPerDay * 2; i++)
        {
            sim.Tick();
            most = Math.Max(most, sim.CustomersOnLot);
            if (sim.PendingEventCount > 100)
            {
                sim.DrainEvents([]);
            }
        }

        Assert.Equal(0, most);
    }

    [Fact]
    public void Disclosure_complaints_and_suspension_survive_a_save()
    {
        var sim = Demo();
        var car = sim.Cars.Values.First(c => !c.IsFactoryNew);
        new SetDisclosureCommand(car.Id, false).Execute(sim);
        sim.State.MutableComplaints.Add(sim.Today);
        sim.State.LicenceSuspendedUntilDay = sim.Today + 4;
        sim.State.MutableSoldCars.Add(new SoldCar(9, "sold", sim.Today, 3500, BuyersGuide.AsIs,
            [new HiddenProblem("Slipping clutch", 400, 0.5, Concealed: true)]));

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        Assert.False(loaded.FindCar(car.Id)!.DiscloseProblems);
        Assert.Equal([sim.Today], loaded.State.Complaints);
        Assert.Equal(sim.Today + 4, loaded.State.LicenceSuspendedUntilDay);
        Assert.True(Assert.Single(Assert.Single(loaded.State.SoldCars).Problems).Concealed);
    }
}
