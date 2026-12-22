using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class ComebackTests
{
    private static Simulation Demo()
    {
        var sim = TestContent.NewGame(3);
        DemoSetup.Build(sim);
        sim.ProcessCommands();
        sim.DrainEvents([]);
        return sim;
    }

    /// <summary>A car with one hidden defect and nothing else wrong that the store doesn't know about.</summary>
    private static Car CarWithOneHiddenDefect(Simulation sim, out string defectName)
    {
        var car = sim.Cars.Values.First(c => !c.IsFactoryNew);
        car.MutableDefects.Clear();
        foreach (var part in car.Parts)
        {
            part.FaultState = PartFaultState.Healthy;
        }

        var def = sim.Content.Defects[0];
        car.MutableDefects.Add(new CarDefect(def.Id, known: false));
        defectName = def.Name;
        return car;
    }

    /// <summary>Records a sale whose hidden problem is certain to show up the next day.</summary>
    private static SoldCar Sell(Simulation sim, BuyersGuide guide, long cost)
    {
        var sold = new SoldCar(77, "1979 Test Car", sim.Today, 3000, guide, [new HiddenProblem("Bad radiator", cost, Chance: 1.0)]);
        sim.State.MutableSoldCars.Add(sold);
        return sold;
    }

    private static CarCameBack RunDay(Simulation sim)
    {
        Comebacks.CheckDaily(sim);
        var events = new List<SimEvent>();
        sim.DrainEvents(events);
        return events.OfType<CarCameBack>().Single();
    }

    [Fact]
    public void Repair_preview_matches_patch_claim_and_goodwill_without_revealing_skipped_part_health()
    {
        var sim = Demo();
        var car = CarWithOneHiddenDefect(sim, out _);
        car.MutableDefects.Clear();
        var part = car.Parts.First(p => sim.Content.VehicleParts[(int)p.PartId].CanHackPatch);
        part.Knowledge = PartKnowledge.Diagnosed;
        var plan = car.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        var item = new ReconPlanItem(part.PartId, RepairTier.HackPatch, 100, 1, 0);
        plan.MutableItems.Add(item);
        RepairOutcome Preview(RepairTier tier) => sim.Guide.CompareRepairMethods(sim, car, part.PartId).Single(x => x.Tier == tier).Outcome;
        Assert.Null(Preview(RepairTier.Skip).ComebackChance);
        Assert.Null(Preview(RepairTier.Skip).MinHealth);
        var patch = Preview(RepairTier.HackPatch);
        Assert.Null(patch.MinHealth);
        Assert.Equal(Comebacks.PatchedChance, patch.ComebackChance);
        sim.State.Rules.AsIsGoodwillLimit = patch.ClaimCost - 1;
        Assert.False(Preview(RepairTier.HackPatch).StorePays);
        sim.State.Rules.AsIsGoodwillLimit++;
        Assert.True(Preview(RepairTier.HackPatch).StorePays);
        DiagnosticEngine.ApplyPartRepair(sim.Content, sim.State.Catalog, car, item, sim.State.Random, sim.Today);
        Comebacks.RecordSale(sim, car, "patched", 3000);
        var problem = Assert.Single(Assert.Single(sim.State.SoldCars).Problems);
        Assert.Equal(patch.ClaimCost, problem.RepairCost);
        Assert.Equal(patch.ComebackChance, problem.Chance);
    }

    [Fact]
    public void Used_part_preview_averages_the_actual_warranty_risk_across_installed_health()
    {
        var sim = Demo();
        var car = CarWithOneHiddenDefect(sim, out _);
        car.MutableDefects.Clear();
        var plan = car.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        plan.MutableItems.Add(new ReconPlanItem(PartId.Tires, RepairTier.Salvage, 100, 1, 0));
        RepairOutcome Preview(RepairTier tier) => sim.Guide.CompareRepairMethods(sim, car, PartId.Tires).Single(x => x.Tier == tier).Outcome;
        Assert.Equal(0d, Preview(RepairTier.Salvage).ComebackChance);
        car.BuyersGuide = BuyersGuide.Warranty30;
        var used = Preview(RepairTier.Salvage);
        Assert.Equal(48, used.MinHealth);
        Assert.Equal(74, used.MaxHealth);
        Assert.True(used.StorePays);
        Assert.Equal(0d, Preview(RepairTier.Oem).ComebackChance);
        Assert.Equal(85, Preview(RepairTier.BudgetAftermarket).MaxHealth);
        double total = 0;
        for (int health = 48; health <= 74; health++)
        {
            car.Part(PartId.Tires).ReplaceWith(PartQualityTier.Salvage, health, 0, false);
            var problem = sim.Guide.HiddenProblems(car, includeWear: true).SingleOrDefault();
            if (problem is null) continue;
            Assert.Equal(used.ClaimCost, problem.RepairCost);
            total += problem.Chance;
        }
        Assert.Equal(total / 27, used.ComebackChance!.Value, 10);
    }

    [Fact]
    public void A_sale_remembers_only_the_problems_nobody_knew_about()
    {
        var sim = Demo();
        var car = CarWithOneHiddenDefect(sim, out string name);
        car.MutableDefects.Add(new CarDefect(sim.Content.Defects[1].Id, known: true)); // disclosed: priced in

        Comebacks.RecordSale(sim, car, "the car", 4000);

        var sold = Assert.Single(sim.State.SoldCars);
        Assert.Equal(name, Assert.Single(sold.Problems).Name);
        Assert.Equal(BuyersGuide.AsIs, sold.Guide);
    }

    [Fact]
    public void Clean_cars_and_factory_new_cars_leave_nothing_to_come_back()
    {
        var sim = Demo();
        var car = CarWithOneHiddenDefect(sim, out _);
        car.MutableDefects.Clear();
        Comebacks.RecordSale(sim, car, "clean", 4000);
        Assert.Empty(sim.State.SoldCars);

        var other = CarWithOneHiddenDefect(sim, out _);
        other.IsFactoryNew = true;
        Comebacks.RecordSale(sim, other, "new", 9000);
        Assert.Empty(sim.State.SoldCars);
    }

    [Fact]
    public void Worn_parts_only_count_on_a_warranty_sale()
    {
        var sim = Demo();
        var car = CarWithOneHiddenDefect(sim, out _);
        car.MutableDefects.Clear();
        car.Parts[0].FaultState = PartFaultState.Worn;

        Comebacks.RecordSale(sim, car, "as is", 4000);
        Assert.Empty(sim.State.SoldCars);

        car.BuyersGuide = BuyersGuide.Warranty30;
        Comebacks.RecordSale(sim, car, "warranty", 4000);
        var problem = Assert.Single(Assert.Single(sim.State.SoldCars).Problems);
        Assert.True(problem.WarrantyOnly);
        Assert.Equal(Comebacks.WornChance, problem.Chance);
    }

    [Fact]
    public void Under_warranty_the_store_pays_and_its_reputation_rises()
    {
        var sim = Demo();
        Sell(sim, BuyersGuide.Warranty30, 900);
        long cash = sim.Ledger.Cash;
        double rep = sim.State.Reputation;

        var back = RunDay(sim);

        Assert.True(back.StorePaid);
        Assert.Equal(cash - 900, sim.Ledger.Cash);
        Assert.Contains(sim.Ledger.Entries, e => e.Category == LedgerCategory.Comebacks && e.Amount == -900);
        Assert.True(sim.State.Reputation > rep);
        Assert.Empty(sim.State.SoldCars);
        Assert.True(sim.IsUnlocked(Unlocks.Comebacks));
        var history = Assert.Single(sim.State.WorldHistory, entry => entry.Category == Comebacks.HistoryCategory);
        Assert.StartsWith("Warranty repair", history.Headline);
        Assert.Contains("paid $900", history.Detail);
    }

    [Fact]
    public void As_is_buyers_get_goodwill_up_to_the_limit_and_are_refused_above_it()
    {
        var sim = Demo();
        Assert.True(new SetSalesPolicyCommand(BuyersGuide.AsIs, 300).Execute(sim).Succeeded);

        Sell(sim, BuyersGuide.AsIs, 250);
        long cash = sim.Ledger.Cash;
        Assert.True(RunDay(sim).StorePaid);
        Assert.Equal(cash - 250, sim.Ledger.Cash);
        var goodwill = Assert.Single(sim.State.WorldHistory, entry => entry.Category == Comebacks.HistoryCategory);
        Assert.Contains("paid $250", goodwill.Detail);
        Assert.Contains("limit at the time was $300", goodwill.Detail);

        Sell(sim, BuyersGuide.AsIs, 1200);
        cash = sim.Ledger.Cash;
        double rep = sim.State.Reputation;
        Assert.False(RunDay(sim).StorePaid);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.True(sim.State.Reputation < rep);
    }

    [Fact]
    public void Sales_are_forgotten_once_the_window_closes()
    {
        var sim = Demo();
        sim.State.MutableSoldCars.Add(new SoldCar(5, "old sale", sim.Today - Comebacks.WindowDays, 3000, BuyersGuide.AsIs,
            [new HiddenProblem("Leak", 100, Chance: 0.0)]));
        Comebacks.CheckDaily(sim);
        Assert.Empty(sim.State.SoldCars);
    }

    [Fact]
    public void A_refused_comeback_keeps_its_original_policy_after_reload_and_is_hidden_before_the_return()
    {
        var sim = Demo();
        Assert.True(new SetSalesPolicyCommand(BuyersGuide.AsIs, 300).Execute(sim).Succeeded);
        Sell(sim, BuyersGuide.AsIs, 1200);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.DoesNotContain(loaded.State.WorldHistory, entry => entry.Category == Comebacks.HistoryCategory);

        long cash = loaded.Ledger.Cash;
        Assert.False(RunDay(loaded).StorePaid);
        Assert.Equal(cash, loaded.Ledger.Cash);
        Assert.True(new SetSalesPolicyCommand(BuyersGuide.AsIs, 1500).Execute(loaded).Succeeded);
        var resumed = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(loaded.CreateSave())));
        var refusal = Assert.Single(resumed.State.WorldHistory, entry => entry.Category == Comebacks.HistoryCategory);
        Assert.StartsWith("Goodwill declined", refusal.Headline);
        Assert.Contains("Bad radiator", refusal.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("$1,200", refusal.Detail);
        Assert.Contains("$300 goodwill limit at the time", refusal.Detail);
        Assert.Contains("paid $0", refusal.Detail);
    }

    [Fact]
    public void New_stock_gets_the_store_default_and_single_cars_can_change_it()
    {
        var sim = Demo();
        new SetSalesPolicyCommand(BuyersGuide.Warranty30, 100).Execute(sim);
        var car = InventoryTests.BuyCar(sim);
        Assert.Equal(BuyersGuide.Warranty30, car.BuyersGuide);

        Assert.True(new SetBuyersGuideCommand(car.Id, BuyersGuide.AsIs).Execute(sim).Succeeded);
        Assert.Equal(BuyersGuide.AsIs, car.BuyersGuide);

        car.IsFactoryNew = true;
        Assert.False(new SetBuyersGuideCommand(car.Id, BuyersGuide.Warranty30).Execute(sim).Succeeded);
        Assert.False(new SetSalesPolicyCommand(BuyersGuide.AsIs, -1).Execute(sim).Succeeded);
    }

    [Fact]
    public void Buyers_guides_policy_and_pending_comebacks_survive_a_save()
    {
        var sim = Demo();
        new SetSalesPolicyCommand(BuyersGuide.Warranty30, 400).Execute(sim);
        var car = sim.Cars.Values.First();
        new SetBuyersGuideCommand(car.Id, BuyersGuide.Warranty30).Execute(sim);
        sim.State.MutableSoldCars.Add(new SoldCar(9, "sold", sim.Today, 3500, BuyersGuide.Warranty30,
            [new HiddenProblem("Worn shocks", 220, Comebacks.WornChance, WarrantyOnly: true)]));

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        Assert.Equal(BuyersGuide.Warranty30, loaded.State.Rules.DefaultBuyersGuide);
        Assert.Equal(400, loaded.State.Rules.AsIsGoodwillLimit);
        Assert.Equal(BuyersGuide.Warranty30, loaded.FindCar(car.Id)!.BuyersGuide);
        var sold = Assert.Single(loaded.State.SoldCars);
        Assert.Equal(new HiddenProblem("Worn shocks", 220, Comebacks.WornChance, WarrantyOnly: true), Assert.Single(sold.Problems));
    }
}
