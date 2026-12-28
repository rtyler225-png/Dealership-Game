using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class ReconPolicyLiveUpdateTests
{
    private static (Simulation Sim, Car Car) CarWithEditablePlan(long retailTarget = 3000)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "crossroads_mid", 101);
        var car = sim.Cars.Values.First(c => !c.IsFactoryNew && !c.IsServiceVehicle);
        car.WaitingForPartsUntilDay = 0;

        // Place car in the requested price band deterministically by finding/creating a fitting plan.
        var plan = new ReconPlan
        {
            AwaitingApproval = true,
            DiagnosedCount = 2,
        };
        plan.MutableItems.Add(new ReconPlanItem(PartId.Brakes, RepairTier.BudgetAftermarket, 0, 0, 0));
        plan.MutableItems.Add(new ReconPlanItem(PartId.Alternator, RepairTier.BudgetAftermarket, 0, 0, 0));
        plan.RecalculateTotals(sim.Content, sim.State.Catalog, car, sim.State.PartsMarket, DiagnosticEngine.CollectBayToolTags(sim));
        car.ActiveReconPlan = plan;
        return (sim, car);
    }

    [Fact]
    public void Changing_recon_policy_updates_untouched_parts_live_and_skips_manual_overrides()
    {
        var (sim, car) = CarWithEditablePlan();
        var band = sim.State.ReconPolicies.ForRetail(sim.Guide.Retail(car)).Band;
        var otherBand = band == ReconPolicyBand.Budget ? ReconPolicyBand.Premium : ReconPolicyBand.Budget;

        // Manually override Brakes; leave Alternator untouched.
        Assert.True(new SetReconPartTierCommand(car.Id, PartId.Brakes, RepairTier.Salvage).Execute(sim).Succeeded);
        Assert.True(car.ActiveReconPlan!.Items.First(i => i.PartId == PartId.Brakes).ManuallyEdited);
        Assert.False(car.ActiveReconPlan.Items.First(i => i.PartId == PartId.Alternator).ManuallyEdited);

        long costBefore = car.ActiveReconPlan.EstimatedTotalCost;

        // Changing a different price band must leave this car completely unchanged.
        Assert.True(new SetReconPolicyCommand(otherBand, ReconPreset.QualityBulletproof, false, 0.35).Execute(sim).Succeeded);
        Assert.Equal(RepairTier.Salvage, car.ActiveReconPlan.Items.First(i => i.PartId == PartId.Brakes).Tier);
        Assert.Equal(RepairTier.BudgetAftermarket, car.ActiveReconPlan.Items.First(i => i.PartId == PartId.Alternator).Tier);

        // Changing the matching band to QualityBulletproof updates Alternator live, skips manual Brakes, and recalculates cost.
        Assert.True(new SetReconPolicyCommand(band, ReconPreset.QualityBulletproof, false, 0.35).Execute(sim).Succeeded);
        Assert.Equal(RepairTier.Salvage, car.ActiveReconPlan.Items.First(i => i.PartId == PartId.Brakes).Tier);
        Assert.Equal(RepairTier.Oem, car.ActiveReconPlan.Items.First(i => i.PartId == PartId.Alternator).Tier);
        Assert.True(car.ActiveReconPlan.EstimatedTotalCost > costBefore);
    }

    [Fact]
    public void Locked_or_started_plans_are_not_changed_by_policy_updates()
    {
        var (sim, car) = CarWithEditablePlan();
        var band = sim.State.ReconPolicies.ForRetail(sim.Guide.Retail(car)).Band;

        // Simulate waiting on ordered parts so CanEditRepairMethods(car) is false.
        car.WaitingForPartsUntilDay = sim.Today + 2;
        Assert.False(sim.CanEditRepairMethods(car));

        Assert.True(new SetReconPolicyCommand(band, ReconPreset.QualityBulletproof, false, 0.35).Execute(sim).Succeeded);
        Assert.All(car.ActiveReconPlan!.Items, i => Assert.Equal(RepairTier.BudgetAftermarket, i.Tier));
    }

    [Fact]
    public void Manually_edited_flag_survives_save_v52_and_v51_defaults_false()
    {
        var (sim, car) = CarWithEditablePlan();
        Assert.True(new SetReconPartTierCommand(car.Id, PartId.Brakes, RepairTier.Salvage).Execute(sim).Succeeded);

        var save = sim.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save.Version);
        string json = SaveSerializer.Serialize(save);
        var loaded = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(json));
        var loadedPlan = loaded.FindCar(car.Id)!.ActiveReconPlan!;
        Assert.True(loadedPlan.Items.First(i => i.PartId == PartId.Brakes).ManuallyEdited);
        Assert.False(loadedPlan.Items.First(i => i.PartId == PartId.Alternator).ManuallyEdited);

        // Simulate a v51 save missing manuallyEdited.
        var node = JsonNode.Parse(json)!;
        node["version"] = 51;
        foreach (var carNode in node["extra"]!["cars"]!.AsArray())
        {
            if (carNode?["activeReconPlan"]?["items"] is JsonArray items)
            {
                foreach (var itemNode in items)
                {
                    itemNode!.AsObject().Remove("manuallyEdited");
                }
            }
        }
        var migrated = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(node.ToJsonString()));
        var migratedPlan = migrated.FindCar(car.Id)!.ActiveReconPlan!;
        Assert.All(migratedPlan.Items, i => Assert.False(i.ManuallyEdited));
    }
}
