using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class WindowSheetTests
{
    [Fact]
    public void Factory_new_cars_get_pristine_monroney_sticker_with_exact_msrp_sum()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 3);
        var fresh = sim.Cars.Values.First(c => c.IsFactoryNew);
        var sheet = WindowSheetBuilder.Build(sim, fresh);

        Assert.True(sheet.IsFactoryNew);
        Assert.True(sheet.IsOwnedByStore);
        Assert.Equal(OriginalStickerState.Pristine, sheet.OriginalSticker.State);
        Assert.Empty(sheet.OriginalSticker.MissingReason);
        Assert.False(string.IsNullOrWhiteSpace(sheet.OriginalSticker.Vin));
        Assert.Equal(
            sheet.OriginalSticker.BaseMsrp
            + sheet.OriginalSticker.OptionalEquipment.Sum(o => o.Price)
            + sheet.OriginalSticker.DestinationCharge,
            sheet.OriginalSticker.TotalOriginalMsrp);
        Assert.True(sheet.OriginalSticker.CityMpg > 0 && sheet.OriginalSticker.HighwayMpg > sheet.OriginalSticker.CityMpg);
    }

    [Fact]
    public void Junkers_and_salvage_cars_have_missing_original_sticker_with_reason()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", 7);
        var junker = sim.Cars.Values.First(c => !c.IsFactoryNew && !c.IsServiceVehicle);
        junker.Condition = 22;

        var sheet = WindowSheetBuilder.Build(sim, junker);
        Assert.Equal(OriginalStickerState.Missing, sheet.OriginalSticker.State);
        Assert.False(string.IsNullOrWhiteSpace(sheet.OriginalSticker.MissingReason));
        Assert.Equal(
            sheet.OriginalSticker.BaseMsrp
            + sheet.OriginalSticker.OptionalEquipment.Sum(o => o.Price)
            + sheet.OriginalSticker.DestinationCharge,
            sheet.OriginalSticker.TotalOriginalMsrp);

        junker.Condition = 85;
        junker.TitleBrand = "Salvage";
        var salvageSheet = WindowSheetBuilder.Build(sim, junker);
        Assert.Equal(OriginalStickerState.Missing, salvageSheet.OriginalSticker.State);
        Assert.Contains("Salvage", salvageSheet.OriginalSticker.MissingReason);

        // Five-digit odometer rollover: missing reason never leaks true unrolled mileage
        junker.TitleBrand = "Clean";
        junker.Condition = 40;
        junker.ActualMileage = 247_891;
        var rolloverSheet = WindowSheetBuilder.Build(sim, junker);
        Assert.Equal(OriginalStickerState.Missing, rolloverSheet.OriginalSticker.State);
        Assert.DoesNotContain("247,891", rolloverSheet.OriginalSticker.MissingReason);
    }

    [Fact]
    public void Lot_window_sheet_reflects_live_buyers_guide_and_disclosure_settings()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", 7);
        var car = sim.Cars.Values.First(c => !c.IsFactoryNew && !c.IsServiceVehicle);
        car.MutableDefects.Clear();
        car.MutableDefects.Add(new CarDefect(sim.Content.Defects[0].Id, known: true));
        InventoryTests.Run(sim,
            new SetBuyersGuideCommand(car.Id, BuyersGuide.Warranty30),
            new SetDisclosureCommand(car.Id, true));

        var disclosedSheet = WindowSheetBuilder.Build(sim, car);
        Assert.Equal(BuyersGuide.Warranty30, disclosedSheet.BuyersGuide);
        Assert.True(disclosedSheet.DiscloseProblems);
        Assert.NotEmpty(disclosedSheet.DisclosedIssues);
        Assert.False(disclosedSheet.HasUndisclosedKnownIssues);

        InventoryTests.Run(sim,
            new SetBuyersGuideCommand(car.Id, BuyersGuide.AsIs),
            new SetDisclosureCommand(car.Id, false));

        var quietSheet = WindowSheetBuilder.Build(sim, car);
        Assert.Equal(BuyersGuide.AsIs, quietSheet.BuyersGuide);
        Assert.False(quietSheet.DiscloseProblems);
        Assert.Empty(quietSheet.DisclosedIssues);
        Assert.True(quietSheet.HasUndisclosedKnownIssues);
    }

    [Fact]
    public void Building_window_sheets_consumes_zero_rng_and_is_save_deterministic()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 5);
        var rngBefore = sim.State.Random.GetState();
        var sheetsBefore = sim.Cars.Values
            .OrderBy(c => c.Id)
            .Select(c => WindowSheetBuilder.Build(sim, c))
            .ToList();
        Assert.Equal(rngBefore, sim.State.Random.GetState());

        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        var sheetsAfter = loaded.Cars.Values
            .OrderBy(c => c.Id)
            .Select(c => WindowSheetBuilder.Build(loaded, c))
            .ToList();

        Assert.Equal(sheetsBefore.Count, sheetsAfter.Count);
        for (int i = 0; i < sheetsBefore.Count; i++)
        {
            Assert.Equal(sheetsBefore[i].VehicleTitle, sheetsAfter[i].VehicleTitle);
            Assert.Equal(sheetsBefore[i].Vin, sheetsAfter[i].Vin);
            Assert.Equal(sheetsBefore[i].OriginalSticker.State, sheetsAfter[i].OriginalSticker.State);
            Assert.Equal(sheetsBefore[i].OriginalSticker.TotalOriginalMsrp, sheetsAfter[i].OriginalSticker.TotalOriginalMsrp);
            Assert.Equal(sheetsBefore[i].OriginalSticker.MissingReason, sheetsAfter[i].OriginalSticker.MissingReason);
        }
    }
}
