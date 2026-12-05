using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

/// <summary>The shop is only offered while it could still do something the store knows about.</summary>
public class ShopCheckTests
{
    private static Car Checked(Simulation sim, ShopCheck level)
    {
        var car = InventoryTests.BuyCar(sim);
        car.MutableDefects.Clear();
        car.MutableObservedSymptoms.Clear();
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++) car.Parts[i].Knowledge = PartKnowledge.Unknown;
        car.ShopChecked = level;
        return car;
    }

    private static Simulation Lot()
    {
        var sim = TestContent.NewGame();
        InventoryTests.AddStalls(sim, 2);
        return sim;
    }

    [Fact]
    public void A_checked_car_with_nothing_known_wrong_is_offered_only_the_deeper_look()
    {
        var sim = Lot();
        var car = Checked(sim, ShopCheck.Standard);

        Assert.False(sim.ShopCouldHelp(car));
        Assert.True(sim.ShopCouldHelp(car, fullInspection: true));

        car.ShopChecked = ShopCheck.Full;
        Assert.False(sim.ShopCouldHelp(car, fullInspection: true));
        Assert.False(sim.QueueRecon(car.Id).Succeeded);
    }

    [Fact]
    public void A_new_symptom_or_a_known_problem_offers_the_shop_again()
    {
        var sim = Lot();
        var car = Checked(sim, ShopCheck.Full);
        var symptom = sim.Content.Symptoms.First();

        SymptomEngine.RecordObservation(car, symptom);
        Assert.Equal(ShopCheck.None, car.ShopChecked);
        Assert.True(sim.ShopCouldHelp(car));

        car = Checked(sim, ShopCheck.Full);
        car.MutableDefects.Add(new CarDefect(sim.Content.Defects.First().Id, true));
        Assert.True(sim.ShopCouldHelp(car));
    }

    [Fact]
    public void A_hidden_fault_does_not_change_what_is_offered()
    {
        var sim = Lot();
        var car = Checked(sim, ShopCheck.Full);

        car.MutableDefects.Add(new CarDefect(sim.Content.Defects.First().Id, false));

        Assert.False(sim.ShopCouldHelp(car, fullInspection: true));
    }
}
