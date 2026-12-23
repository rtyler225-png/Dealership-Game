using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class MarkdownTests
{
    private static void Midnight(Simulation sim)
    {
        do sim.Clock.Advance(); while (sim.Clock.Tick % SimTime.TicksPerDay != 0);
        sim.Tick();
    }

    [Fact]
    public void Midnight_cuts_current_stickers_on_schedule_after_interest_and_only_once()
    {
        var sim = CustomerTests.StockedLot(1);
        var car = Assert.Single(sim.Cars.Values);
        Assert.True(sim.IsForSale(car));
        sim.SetSticker(car, 100_000);
        Midnight(sim);
        Assert.Equal(100_000, car.StickerPrice);
        var policy = new MarkdownPolicy(true, 2, 2, 10, 500);
        Assert.True(new SetMarkdownPolicyCommand(policy).Execute(sim).Succeeded);
        Assert.Equal((1, 10_000L), sim.PreviewMarkdowns(sim.Today + 1));
        Midnight(sim);
        sim.Tick();
        Assert.Equal(90_000, car.StickerPrice);
        var log = Assert.Single(sim.State.WorldHistory, e => e.Category == "Inventory automation");
        Assert.Contains("$100,000 → $90,000", log.Detail);
        Assert.Contains(car.Vin, log.Detail);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        Assert.Equal(10_000, Assert.Single(events.OfType<StockMarkedDown>()).Reduction);
        Midnight(sim);
        Assert.Equal(90_000, car.StickerPrice);
        sim.SetSticker(car, car.TotalInvested + 600);
        Midnight(sim);
        Assert.Equal(car.TotalInvested + 500, car.StickerPrice);
        Assert.Equal(sim.Guide.BuyerValue(car), car.PricedAtValue);
    }

    [Fact]
    public void Holds_shop_new_stock_and_underpriced_cars_skip_review()
    {
        var sim = CustomerTests.StockedLot(5);
        var cars = sim.Cars.Values.ToArray();
        foreach (var car in cars)
        {
            car.AcquiredDay = sim.Today - 30;
            sim.SetSticker(car, 100_000);
        }
        cars[0].HeldOffSale = true;
        cars[1].IsFactoryNew = true;
        sim.State.MutableReconQueue.Add(cars[2].Id);
        sim.SetSticker(cars[3], 1);
        Assert.True(new SetMarkdownPolicyCommand(new(true)).Execute(sim).Succeeded);
        Assert.Equal((1, 3_000L), sim.PreviewMarkdowns(sim.Today));
        sim.ApplyScheduledMarkdowns();
        Assert.Equal(new long[] { 100_000, 100_000, 100_000, 1, 97_000 }, cars.Select(c => c.StickerPrice));
        cars[0].HeldOffSale = false;
        Assert.Equal((0, 0L), sim.PreviewMarkdowns(sim.Today + 1));
        Assert.Equal(2, sim.PreviewMarkdowns(sim.Today + 7).Count);
    }

    [Fact]
    public void Staff_discount_is_a_hard_cap_even_between_dollars_and_respects_aged_stock_protection()
    {
        var sim = CustomerTests.StockedLot(1);
        var car = Assert.Single(sim.Cars.Values);
        car.AcquiredDay = sim.Today - 29;
        long sticker = (car.TotalInvested + 10_000) / 100 * 100 + 1;
        sim.SetSticker(car, sticker);
        Assert.Equal(0.08m, sim.StaffDiscountRate);
        Assert.Equal(sticker - sticker * 8 / 100, sim.StaffPriceFloor(car));
        var staff = new StaffMember(1, "Sales", "salesperson", 1, [], 100);
        var buyer = new CustomerMind { Budget = 1_000_000, TargetMaxPay = 1_000_000, CarsToBrowse = 1,
            Entrance = default, Haggle = HaggleStyle.Grinder, PatienceMinutes = 10, WantedDemographic = null };
        Assert.True(new SetStaffDiscountCommand(0).Execute(sim).Succeeded);
        Assert.Equal(sticker, SalesWork.Negotiate(sim, staff, buyer, car).Price);
        Assert.True(new SetStaffDiscountCommand(1).Execute(sim).Succeeded);
        Assert.Equal(sticker - sticker / 100, SalesWork.Negotiate(sim, staff, buyer, car).Price);
        Assert.True(new SetStaffDiscountCommand(50).Execute(sim).Succeeded);
        foreach (int invalid in new[] { -1, 51 }) Assert.False(new SetStaffDiscountCommand(invalid).Execute(sim).Succeeded);
        Assert.Equal(0.5m, sim.StaffDiscountRate);
        sim.SetSticker(car, car.TotalInvested + 700);
        Assert.True(new SetMarkdownPolicyCommand(new(true)).Execute(sim).Succeeded);
        Assert.True(new SetSkipMarkdownsCommand(car.Id, true).Execute(sim).Succeeded);
        Assert.Equal(car.TotalInvested + 100, sim.StaffPriceFloor(car));
        car.AcquiredDay--;
        Assert.Equal(car.TotalInvested + 500, sim.StaffPriceFloor(car));
        sim.SetSticker(car, car.TotalInvested - 25);
        Assert.Equal(car.StickerPrice, sim.StaffPriceFloor(car));
        Assert.True(new SetStaffDiscountCommand(null).Execute(sim).Succeeded);
        Assert.Equal(0.08m, sim.StaffDiscountRate);
    }

    [Fact]
    public void Staff_discount_survives_reload_and_legacy_or_invalid_settings_use_the_default()
    {
        var sim = CustomerTests.StockedLot(1);
        Assert.True(new SetStaffDiscountCommand(0).Execute(sim).Succeeded);
        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        var root = JsonNode.Parse(SaveSerializer.Serialize(save))!;
        decimal Load() => Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(root.ToJsonString())).StaffDiscountRate;
        Assert.Equal(0m, Load());
        root["rules"]!["staffDiscountPercent"] = 77;
        Assert.Equal(0.08m, Load());
        root["version"] = 49;
        root["rules"]!.AsObject().Remove("staffDiscountPercent");
        Assert.Equal(0.08m, Load());
    }

    [Fact]
    public void Staff_respect_gross_floor_and_owner_stickers()
    {
        var sim = CustomerTests.StockedLot(1);
        var car = Assert.Single(sim.Cars.Values);
        car.AcquiredDay = sim.Today - 30;
        sim.SetSticker(car, car.TotalInvested + 500);
        var staff = new StaffMember(1, "Sales", "salesperson", 1, [], 100);
        var buyer = new CustomerMind { Budget = 1_000_000, TargetMaxPay = 1_000_000, CarsToBrowse = 1,
            Entrance = default, Haggle = HaggleStyle.Grinder, PatienceMinutes = 10, WantedDemographic = null };
        Assert.True(new SetMarkdownPolicyCommand(new(true)).Execute(sim).Succeeded);
        Assert.Equal(car.StickerPrice, SalesWork.Negotiate(sim, staff, buyer, car).Price);
        sim.OpenDeal(new Person(2, PersonKind.Customer, default), buyer, new Person(3, PersonKind.Staff, default), staff, car);
        sim.SetSticker(car, 100_000);
        Assert.Equal((0, 0L), sim.PreviewMarkdowns(sim.Today));
        sim.SetSticker(car, car.TotalInvested - 25);
        Assert.Equal(car.StickerPrice, SalesWork.Negotiate(sim, staff, buyer, car).Price);
    }

    [Fact]
    public void Policy_round_trips_and_old_or_invalid_saves_start_disabled()
    {
        var sim = CustomerTests.StockedLot(1);
        var car = Assert.Single(sim.Cars.Values);
        sim.SetSticker(car, 100_000);
        Assert.True(new SetSkipMarkdownsCommand(car.Id, true).Execute(sim).Succeeded);
        var policy = new MarkdownPolicy(true, 15, 3, 7, 1234);
        Assert.True(new SetMarkdownPolicyCommand(policy).Execute(sim).Succeeded);
        foreach (var invalid in new[] { policy with { IntervalDays = 0 }, policy with { StartDays = -1 },
            policy with { CutPercent = 101 }, policy with { MinimumGross = -1 } })
            Assert.False(new SetMarkdownPolicyCommand(invalid).Execute(sim).Succeeded);
        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        var json = SaveSerializer.Serialize(save);
        MarkdownPolicy Load(string data) => Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(data)).State.Rules.Markdowns;
        Assert.Equal(policy, Load(json));
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(json));
        Assert.True(loaded.Cars[car.Id].SkipMarkdowns);
        Assert.Equal(0, loaded.PreviewMarkdowns(sim.Today + 15).Count);
        Assert.True(new SetSkipMarkdownsCommand(car.Id, false).Execute(loaded).Succeeded);
        Assert.Equal(1, loaded.PreviewMarkdowns(sim.Today + 15).Count);
        var root = JsonNode.Parse(json)!;
        root["rules"]!["markdowns"]!["intervalDays"] = 0;
        Assert.False(Load(root.ToJsonString()).Enabled);
        root["version"] = 41;
        root["rules"]!.AsObject().Remove("markdowns");
        Assert.False(Load(root.ToJsonString()).Enabled);
    }
}
