using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;
public class PlayableScenarioTests
{
    [Theory]
    [InlineData("route9_early", 8, 0, 1, 3)]
    [InlineData("crossroads_mid", 26, 8, 2, 7)]
    [InlineData("regional_late", 60, 24, 6, 15)]
    public void Premade_businesses_have_working_facilities_staff_and_saved_stock(string id,int cars,int fresh,int bays,int staff)
    {
        var sim=PlayableScenarios.Create(TestContent.Database,id,3);
        Assert.Equal(cars,sim.Cars.Count); Assert.Equal(fresh,sim.Cars.Values.Count(c=>c.IsFactoryNew));
        Assert.Equal(bays,sim.ReconLifts().Count()); Assert.Equal(staff,sim.Staff.Count);
        Assert.True(sim.CanRecon); Assert.True(sim.IsStoreOpen); Assert.True(sim.Ledger.Cash>0); Assert.True(sim.Ledger.FloorplanAvailable>0);
        foreach(var type in new[]{"showroom","sales_office","break_room","restroom","parts_room"}) Assert.Contains(sim.RoomsOn(0).Rooms,r=>r.TypeId==type);
        Assert.All(sim.Cars.Values,c=>Assert.NotEqual(0,c.StallId));
        Assert.Equal(cars,sim.World.Ground.Stalls.Count(s=>s.CarId!=0));
        if(id=="regional_late") Assert.True(sim.World.Ground.Stalls.Count>=100);
        var restored=Simulation.FromSave(sim.Content,SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(fresh,restored.Cars.Values.Count(c=>c.IsFactoryNew)); Assert.Equal(bays,restored.ReconLifts().Count());
        Assert.Equal(sim.Ledger.FloorplanBalance,restored.Ledger.FloorplanBalance);
        Assert.All(restored.Cars.Values.Where(c=>c.IsFactoryNew),c=>{Assert.Equal(0,c.ActualMileage);Assert.Empty(c.OwnerHistory);Assert.True(c.ReconInspected);});
    }
    [Theory]
    [InlineData("route9_early")]
    [InlineData("crossroads_mid")]
    [InlineData("regional_late")]
    public void Premade_parking_is_lit_at_night(string id)
    {
        var sim=PlayableScenarios.Create(TestContent.Database,id,3);
        var outdoors=sim.World.Ground.Stalls.Where(s=>!sim.RoomsOn(0).IsIndoor(new(s.Rect.X,s.Rect.Y))).ToList();
        Assert.NotEmpty(outdoors);
        Assert.All(outdoors,s=>Assert.Contains(sim.World.Ground.Objects,o=>o.DefId=="light_pole"
            && new WorldPos(o.Footprint.X+0.5,o.Footprint.Y+0.5).DistanceTo(s.Center)<=Simulation.LightPoleRadius));
    }
    [Fact]
    public void Factory_orders_can_restock_a_dealer_and_rejections_do_not_spend_or_advance_rng()
    {
        var sim=PlayableScenarios.Create(TestContent.Database,"crossroads_mid",8);
        var spec=sim.State.Catalog.ModelYearSpecs.First(s=>s.Year==1985 && !(sim.State.Catalog.FindManufacturer(s.ManufacturerId)?.DefunctYear<=1985));
        int before=sim.Cars.Count; long cash=sim.Ledger.Cash, loan=sim.Ledger.FloorplanBalance;
        Assert.True(new OrderNewCarCommand(spec.Id).Execute(sim).Succeeded);
        Assert.Equal(before+1,sim.Cars.Count); Assert.Equal(cash-OrderNewCarCommand.DeliveryFee,sim.Ledger.Cash);
        Assert.Equal(loan+OrderNewCarCommand.Invoice(spec),sim.Ledger.FloorplanBalance);
        var random=sim.State.Random.GetState();
        Assert.False(new OrderNewCarCommand("missing").Execute(sim).Succeeded); Assert.Equal(random,sim.State.Random.GetState());
        var starter=TestContent.NewGame(); Assert.False(new OrderNewCarCommand(spec.Id).Execute(starter).Succeeded);
    }
}
