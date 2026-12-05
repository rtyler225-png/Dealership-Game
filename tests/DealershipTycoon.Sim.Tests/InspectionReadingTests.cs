using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

/// <summary>Owner: "how do we even inspect and learn these parts' conditions?" A fix-up now checks every part.</summary>
public class InspectionReadingTests
{
    private static (Simulation Sim, Car Car) UsedCar()
    {
        var sim = TestContent.NewGame(seed: 88);
        var spec = sim.State.Catalog.ModelYearSpecs.First();
        var car = new Car(1, spec.ModelId, spec.Year, 68_000, 62, "red", []) { ModelYearSpecId = spec.Id };
        foreach (var part in car.Parts)
        {
            part.ExactHealth = 80;
            part.FaultState = PartFaultState.Healthy;
        }

        car.Part(PartId.Tires).ExactHealth = 50;
        car.Part(PartId.Tires).FaultState = PartFaultState.Worn;
        return (sim, car);
    }

    private static void Inspect(Simulation sim, Car car, double skill, bool full, ulong seed = 5) =>
        DiagnosticEngine.BuildReconPlan(sim.Content, sim.State.Catalog, car, new StaffMember(99, "Tech", "recon_tech", skill, [], 80),
            new HashSet<string>(StringComparer.Ordinal), new ReconPolicyRule(ReconPolicyBand.Retail, ReconPreset.StandardRetail),
            full, sim.Guide.Retail(car), new SimRandom(seed));

    [Fact]
    public void A_fix_up_inspection_leaves_no_part_unchecked_and_reads_close_to_the_truth()
    {
        var (sim, car) = UsedCar();
        Inspect(sim, car, skill: 0.9, full: false);

        Assert.DoesNotContain(car.Parts, p => p.Knowledge == PartKnowledge.Unknown);
        Assert.All(car.Parts.Where(p => p.Knowledge == PartKnowledge.Checked), p => Assert.InRange(p.CheckedHealth, p.Health - 10, p.Health + 10));
        Assert.True(car.Part(PartId.Tires).CheckedHealth < 65, "worn tires should read as worn");
    }

    [Fact]
    public void A_full_inspection_measures_every_sound_part_exactly()
    {
        var (sim, car) = UsedCar();
        Inspect(sim, car, skill: 0.2, full: true);
        Assert.All(car.Parts, p => Assert.Equal(PartKnowledge.Verified, p.Knowledge));
    }

    [Fact]
    public void A_fault_nobody_flagged_reads_as_fine_and_one_with_symptoms_stays_suspected()
    {
        var (_, car) = UsedCar();
        var head = car.Part(PartId.CylinderHeadGasket);
        head.ExactHealth = 25;
        head.FaultState = PartFaultState.Failing;
        var pump = car.Part(PartId.WaterPump);
        pump.Knowledge = PartKnowledge.Suspected;

        DiagnosticEngine.RecordReadings(car, new StaffMember(99, "Tech", "recon_tech", 0.5, [], 80), deepTeardown: false, new SimRandom(3));

        Assert.Equal(PartKnowledge.Checked, head.Knowledge);
        Assert.InRange(head.CheckedHealth, 55, 75);
        Assert.Equal(PartKnowledge.Suspected, pump.Knowledge);
    }

    [Fact]
    public void Readings_survive_a_save()
    {
        var (sim, _) = UsedCar();
        InventoryTests.AddStalls(sim, 1);
        var stocked = sim.Cars.Values.FirstOrDefault() ?? InventoryTests.BuyCar(sim);
        stocked.Part(PartId.Battery).Knowledge = PartKnowledge.Checked;
        stocked.Part(PartId.Battery).CheckedHealth = 70;

        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));

        var part = loaded.FindCar(stocked.Id)!.Part(PartId.Battery);
        Assert.Equal(PartKnowledge.Checked, part.Knowledge);
        Assert.Equal(70, part.CheckedHealth);
    }
}
