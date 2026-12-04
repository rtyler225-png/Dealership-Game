using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

/// <summary>When a repair finishes the sticker rises with what buyers think the car is worth.</summary>
public class RepairPriceTests
{
    private static (Simulation Sim, Car Car) CarInShop()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 3);
        var car = sim.Cars.Values.First(c => !c.IsFactoryNew && c.Status == CarStatus.OnStall);
        car.Condition = 50;
        return (sim, car);
    }

    private static void Price(Simulation sim, Car car, long price)
    {
        sim.Commands.Enqueue(new SetStickerPriceCommand(car.Id, price));
        sim.ProcessCommands();
    }

    [Fact]
    public void A_gain_in_value_keeps_the_markup_the_price_was_set_with()
    {
        var (sim, car) = CarInShop();
        Price(sim, car, MarketGuide.StickerFor(sim.Guide.BuyerValue(car), 0.20));
        long sticker = car.StickerPrice, before = sim.Guide.BuyerValue(car);

        car.Condition = 90;
        var price = sim.FollowRepairWithPrice(car);

        long after = sim.Guide.BuyerValue(car);
        Assert.True(after > before);
        Assert.Equal((sticker, car.StickerPrice), price);
        Assert.InRange(car.StickerPrice / (double)after, sticker / (double)before - 0.03, sticker / (double)before + 0.03);
        Assert.Equal(after, car.PricedAtValue);
    }

    [Fact]
    public void A_fault_found_after_pricing_does_not_inflate_the_price_when_fixed()
    {
        var (sim, car) = CarInShop();
        car.Condition = 90;
        Price(sim, car, MarketGuide.StickerFor(sim.Guide.BuyerValue(car), 0.08));
        long sticker = car.StickerPrice;

        car.Condition = 20; // the problem turns up: worth much less, same sticker
        car.Condition = 90; // and is put right
        sim.FollowRepairWithPrice(car);

        Assert.Equal(sticker, car.StickerPrice);
    }

    [Fact]
    public void A_price_never_comes_down_after_a_repair()
    {
        var (sim, car) = CarInShop();
        long sticker = car.StickerPrice;

        car.Condition = 20;
        sim.FollowRepairWithPrice(car);

        Assert.Equal(sticker, car.StickerPrice);
    }

    [Fact]
    public void The_value_at_pricing_survives_save_and_load()
    {
        var (sim, car) = CarInShop();
        Price(sim, car, 3_000);

        var loaded = Simulation.FromSave(TestContent.Database, Save.SaveSerializer.Deserialize(Save.SaveSerializer.Serialize(sim.CreateSave())));

        Assert.True(car.PricedAtValue > 0);
        Assert.Equal(car.PricedAtValue, loaded.FindCar(car.Id)!.PricedAtValue);
    }

    [Fact]
    public void A_specialist_repair_raises_the_price_when_the_car_comes_back()
    {
        var (sim, car) = CarInShop();
        var panels = car.Part(PartId.BodyPanelsPaint);
        panels.ExactHealth = 24;
        panels.FaultState = PartFaultState.Failing;
        panels.Knowledge = PartKnowledge.Diagnosed;
        Price(sim, car, MarketGuide.StickerFor(sim.Guide.BuyerValue(car), 0.08));
        long sticker = car.StickerPrice;
        sim.Commands.Enqueue(new SubletCarCommand(car.Id, "body_shop"));
        sim.ProcessCommands();

        var events = new List<SimEvent>();
        for (int tick = 0; tick < SimTime.TicksPerDay * 5 && !events.OfType<CarSubletReturned>().Any(); tick++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }

        var back = events.OfType<CarSubletReturned>().First(e => e.CarId == car.Id);
        Assert.Equal(sticker, back.OldPrice);
        Assert.Equal(car.StickerPrice, back.NewPrice);
        Assert.True(car.StickerPrice > sticker);
    }

    [Fact]
    public void Our_own_shop_raises_the_price_when_it_finishes()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 3);
        var car = sim.Cars.Values.Where(c => !c.IsFactoryNew && c.Status == CarStatus.OnStall)
            .OrderBy(c => c.Condition).First();
        Price(sim, car, MarketGuide.StickerFor(sim.Guide.BuyerValue(car), 0.08));
        long sticker = car.StickerPrice;
        sim.Commands.Enqueue(new SendToReconCommand(car.Id));
        sim.ProcessCommands();

        var events = new List<SimEvent>();
        ReconFinished? done = null;
        for (int tick = 0; tick < SimTime.TicksPerDay * 12 && done is null; tick++)
        {
            if (car.ActiveReconPlan is { AwaitingApproval: true })
            {
                sim.Commands.Enqueue(new ApproveReconPlanCommand(car.Id));
                sim.ProcessCommands();
            }

            sim.Tick();
            sim.DrainEvents(events);
            done = events.OfType<ReconFinished>().FirstOrDefault(e => e.CarId == car.Id);
        }

        Assert.NotNull(done);
        Assert.Equal(sticker, done.OldPrice);
        Assert.True(done.NewPrice > done.OldPrice, $"Price stayed at {done.OldPrice} after cleaning and repairs.");
        Assert.False(sim.Guide.IsPricedHigh(car));
    }
}
