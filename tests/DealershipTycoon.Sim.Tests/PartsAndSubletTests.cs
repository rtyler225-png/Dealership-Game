using System.Text.Json.Nodes;
using DealershipTycoon.Sim.Building;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Grid;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Parts;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Sim.Vehicles;

namespace DealershipTycoon.Sim.Tests;

public class PartsAndSubletTests
{
    [Fact]
    public void Repair_review_is_independent_per_band_and_old_saves_keep_it_off()
    {
        var sim = CustomerTests.StockedLot(1);
        var band = ReconPolicyBand.Retail;
        Assert.All(sim.State.ReconPolicies.Rules, r => Assert.False(r.NeedsReview(-1)));
        Assert.True(new SetRepairReviewCommand(band, true, 375).Execute(sim).Succeeded);
        Assert.True(new SetReconPolicyCommand(band, ReconPreset.StandardRetail, true, 0.25).Execute(sim).Succeeded);
        Assert.False(new SetRepairReviewCommand(band, false, -1).Execute(sim).Succeeded);
        Assert.False(new SetRepairReviewCommand((ReconPolicyBand)99, true, 0).Execute(sim).Succeeded);
        var json = SaveSerializer.Serialize(sim.CreateSave());
        var saved = SaveSerializer.Deserialize(json);
        Assert.Equal(SaveData.CurrentVersion, saved.Version);
        var copy = Simulation.FromSave(sim.Content, saved);
        var rule = copy.State.ReconPolicies.ForBand(band);
        Assert.True(rule.EnableAutoCutoff);
        Assert.True(rule.NeedsReview(374));
        Assert.False(rule.NeedsReview(375));
        Assert.False(copy.State.ReconPolicies.ForBand(ReconPolicyBand.Budget).NeedsReview(-1));
        var old = JsonNode.Parse(json)!;
        old["version"] = 47;
        var policies = old["extra"]!["reconPolicies"]!.AsArray();
        foreach (var policy in policies)
        {
            policy!.AsObject().Remove("reviewLowAdvantage");
            policy.AsObject().Remove("minimumAdvantage");
        }
        var legacy = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(old.ToJsonString()));
        Assert.All(legacy.State.ReconPolicies.Rules, r => Assert.False(r.ReviewLowAdvantage));
        Assert.True(legacy.State.ReconPolicies.ForBand(band).EnableAutoCutoff);
    }

    [Fact]
    public void Low_advantage_pauses_before_parts_and_approval_resumes_without_rechecking()
    {
        var sim = CustomerTests.StockedLot(cars: 2, markup: 0.05, seed: 44);
        StaffTests.BuildStore(sim);
        StaffTests.Hire(sim, "recon_tech");
        var car = sim.Cars.Values.First();
        car.Part(PartId.EngineMounts).ExactHealth = 22;
        car.Part(PartId.EngineMounts).FaultState = PartFaultState.Failing;
        foreach (var band in Enum.GetValues<ReconPolicyBand>())
        {
            Assert.True(new SetReconPolicyCommand(band, ReconPreset.StandardRetail, false).Execute(sim).Succeeded);
            Assert.True(new SetRepairReviewCommand(band, true, 999_999).Execute(sim).Succeeded);
        }
        long spent = car.ReconSpent;
        InventoryTests.Run(sim, new SendToReconCommand(car.Id, DeepTeardown: true));
        var events = new List<SimEvent>();
        for (int i = 0; i < SimTime.TicksPerDay * 3 && car.ActiveReconPlan is null; i++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }
        var approval = Assert.Single(events.OfType<ReconApprovalNeeded>());
        Assert.Equal(999_999L, approval.MinimumAdvantage);
        Assert.Equal(sim.Guide.EstimateReconRoi(sim, car).RepairAdvantage, approval.RepairAdvantage);
        Assert.True(car.ActiveReconPlan!.AwaitingApproval);
        Assert.Equal(0, car.WaitingForPartsUntilDay);
        Assert.Equal(spent, car.ReconSpent);
        Assert.True(new ApproveReconPlanCommand(car.Id).Execute(sim).Succeeded);
        for (int i = 0; i < SimTime.TicksPerDay * 5 && car.ReconSpent == spent; i++) sim.Tick();
        Assert.True(car.ReconSpent > spent);
        Assert.False(car.ActiveReconPlan?.AwaitingApproval == true);
    }

    [Fact]
    public void Comparing_methods_matches_each_live_edit_without_changing_the_plan_or_reserving_parts()
    {
        var sim = CustomerTests.StockedLot(1);
        var car = sim.Cars.Values.Single();
        var plan = car.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        var pair = car.Parts.GroupBy(p => PartCategoryCatalog.CategoryOf(p.PartId)).First(g => g.Count() >= 2);
        foreach (var p in pair.Take(2)) plan.MutableItems.Add(new ReconPlanItem(p.PartId, RepairTier.Oem, 0, 0, 0));
        var part = plan.Items[0].PartId;
        sim.PartsMarket.MutableStockUnits[pair.Key] = 1;
        Assert.True(new SetReconPartTierCommand(car.Id, part, RepairTier.Oem).Execute(sim).Succeeded);
        string Snapshot() => SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = default });
        var before = Snapshot();
        var choices = sim.Guide.CompareRepairMethods(sim, car, part);
        Assert.Equal(before, Snapshot());
        Assert.Equal(Enum.GetValues<RepairTier>().Where(t => DiagnosticEngine.IsRepairTierAllowed(sim.Content, car, part, t)),
            choices.Select(q => q.Tier));
        Assert.Equal(0, choices.Single(q => q.Tier == RepairTier.Skip).ItemCost);
        foreach (var choice in choices)
        {
            Assert.True(new SetReconPartTierCommand(car.Id, part, choice.Tier).Execute(sim).Succeeded);
            Assert.Equal(choice.ItemCost, plan.Items[0].EstimatedCost);
            Assert.Equal(choice.LaborHours, plan.Items[0].LaborHours);
            Assert.Equal(choice.Plan, sim.Guide.EstimateReconRoi(sim, car));
            Assert.Equal(RepairTier.Oem, plan.Items[1].Tier);
        }
        Assert.Equal(1, sim.PartsMarket.StockCount(pair.Key));
        Assert.True(new SetReconPartTierCommand(car.Id, part, RepairTier.Oem).Execute(sim).Succeeded);
        long originalCost = plan.Items[0].EstimatedCost;
        sim.PartsMarket.MutableCategories[pair.Key].PriceIndex = 1.75;
        var repriced = sim.Guide.CompareRepairMethods(sim, car, part);
        var kept = repriced.Single(q => q.Tier == RepairTier.Oem);
        Assert.Equal(originalCost, kept.ItemCost);
        Assert.Equal(sim.Guide.EstimateReconRoi(sim, car), kept.Plan);
        var alternative = repriced.Single(q => q.Tier == RepairTier.Salvage);
        Assert.True(new SetReconPartTierCommand(car.Id, part, alternative.Tier).Execute(sim).Succeeded);
        Assert.Equal(alternative.Plan, sim.Guide.EstimateReconRoi(sim, car));
        car.WaitingForPartsUntilDay = sim.Today + 1;
        Assert.Empty(sim.Guide.CompareRepairMethods(sim, car, part));
    }

    [Fact]
    public void Quick_stock_purchase_respects_the_price_shown_at_checkout()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", 44);
        var brakes = sim.Content.PartCategories.Get("brakes");
        long quote = OrderPartsStockCommand.UnitPrice(sim, brakes);
        long cash = sim.Ledger.Cash;
        sim.PartsMarket.MutableCategories[brakes.Id].PriceIndex = 1.65;

        var events = InventoryTests.Run(sim, new BuyPartsStockCommand(brakes.Id, 1, quote));

        Assert.Single(events.OfType<CommandRejected>());
        Assert.Equal(0, sim.PartsMarket.StockCount(brakes.Id));
        Assert.Equal(cash, sim.Ledger.Cash);
    }
    [Fact]
    public void Mixed_stock_order_buys_every_line_and_records_one_purchase()
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", 44);
        Dictionary<string, int> quantities = new() { ["engine"] = 2, ["brakes"] = 3 };
        var quote = OrderPartsStockCommand.Quote(sim, quantities);
        long cash = sim.Ledger.Cash;
        int entries = sim.Ledger.Entries.Count;

        // A lower live price should still go through, at the lower amount.
        sim.PartsMarket.MutableCategories["brakes"].PriceIndex = 0.75;
        var current = OrderPartsStockCommand.Quote(sim, quantities);
        Assert.True(current.Cost < quote.Cost);
        var events = InventoryTests.Run(sim, new OrderPartsStockCommand(quantities, quote.Cost));

        Assert.Equal(2, sim.PartsMarket.StockCount("engine"));
        Assert.Equal(3, sim.PartsMarket.StockCount("brakes"));
        Assert.Equal(cash - current.Cost, sim.Ledger.Cash);
        Assert.Single(sim.Ledger.Entries.Skip(entries));
        var order = Assert.Single(events.OfType<PartsStockOrderPlaced>());
        Assert.Equal((5L, 2, current.Cost), (order.Units, order.Categories, order.Cost));
        var loaded = Simulation.FromSave(sim.Content, sim.CreateSave());
        Assert.Equal(5, loaded.PartsMarket.TotalStockUnits);
    }

    [Theory]
    [InlineData("category", "Unknown part category")]
    [InlineData("quantity", "invalid quantity")]
    [InlineData("space", "free storage spaces")]
    [InlineData("cash", "cash to buy")]
    [InlineData("price", "prices rose")]
    public void Mixed_stock_order_leaves_cash_and_stock_intact_if_any_line_cannot_clear(string change, string reason)
    {
        var sim = PlayableScenarios.Create(TestContent.Database, "route9_early", 44);
        Dictionary<string, int> quantities = new() { ["engine"] = 2, ["brakes"] = 3 };
        long maxCost = OrderPartsStockCommand.Quote(sim, quantities).Cost;
        switch (change)
        {
            case "category": quantities["missing"] = 1; break;
            case "quantity": quantities["brakes"] = 0; break;
            case "space":
                int free = PartsMarketState.PartsCapacity(sim);
                InventoryTests.Run(sim, new BuyPartsStockCommand("brakes", free - 4));
                Assert.Equal(free - 4, sim.PartsMarket.TotalStockUnits);
                break;
            case "cash": sim.Pay(LedgerCategory.Recon, sim.Ledger.Cash, "Test expense"); break;
            case "price": sim.PartsMarket.MutableCategories["engine"].PriceIndex = 1.65; break;
        }

        long cash = sim.Ledger.Cash;
        int stock = sim.PartsMarket.TotalStockUnits;
        int entries = sim.Ledger.Entries.Count;
        sim.Commands.Enqueue(new OrderPartsStockCommand(quantities, maxCost));
        sim.ProcessCommands();
        var events = new List<SimEvent>();
        sim.DrainEvents(events);

        Assert.Contains(reason, Assert.Single(events.OfType<CommandRejected>()).Reason);
        Assert.DoesNotContain(events, e => e is PartsStockOrderPlaced);
        Assert.Equal(cash, sim.Ledger.Cash);
        Assert.Equal(stock, sim.PartsMarket.TotalStockUnits);
        Assert.Equal(0, sim.PartsMarket.StockCount("engine"));
        Assert.Equal(entries, sim.Ledger.Entries.Count);
    }

    [Fact]
    public void PartCategoryCatalog_maps_all_thirty_parts_to_valid_categories()
    {
        var content = TestContent.Database;
        Assert.Equal(10, content.PartCategories.Count);

        foreach (PartId pid in Enum.GetValues<PartId>())
        {
            string cat = PartCategoryCatalog.CategoryOf(pid);
            Assert.True(content.PartCategories.Contains(cat), $"Part {pid} mapped to unknown category '{cat}'.");
        }
    }

    [Fact]
    public void PartsMarket_moves_triggers_and_expires_shocks_and_impacts_retail_and_estimates()
    {
        var sim = TestContent.NewGame(seed: 123);
        var events = new List<SimEvent>();

        var spec = sim.State.Catalog.ModelYearSpecs.First();
        var car = new Car(99, spec.ModelId, spec.Year, 72_000, 62, "red", []) { ModelYearSpecId = spec.Id };
        car.Part(PartId.Brakes).ExactHealth = 20;
        car.Part(PartId.Brakes).FaultState = PartFaultState.Failing;
        car.Part(PartId.Brakes).Knowledge = PartKnowledge.Diagnosed;

        long baselineBook = sim.Guide.Retail(car);
        var (baseEstimate, _, _) = DiagnosticEngine.EstimateItem(sim.Content, sim.State.Catalog, car, PartId.Brakes, RepairTier.Oem, sim.PartsMarket);

        // Run 40 days to observe daily pricing walks and shocks.
        for (int i = 0; i < SimTime.TicksPerDay * 40; i++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }

        foreach (var cat in sim.PartsMarket.Categories.Values)
        {
            Assert.InRange(cat.PriceIndex, 0.75, 1.65);
        }

        // Inflate brakes price explicitly -> guide retail drops and repair estimate rises.
        sim.PartsMarket.MutableCategories["brakes"].PriceIndex = 1.60;
        long inflatedBook = sim.Guide.Retail(car);
        var (inflatedEstimate, _, _) = DiagnosticEngine.EstimateItem(sim.Content, sim.State.Catalog, car, PartId.Brakes, RepairTier.Oem, sim.PartsMarket);
        Assert.True(inflatedBook <= baselineBook);
        Assert.True(inflatedEstimate > baseEstimate);
    }

    [Fact]
    public void Parts_room_stock_skips_lead_time_while_unstocked_oem_waits_and_arrives()
    {
        var sim = CustomerTests.StockedLot(cars: 2, markup: 0.05, seed: 44);
        StaffTests.BuildStore(sim);
        StaffTests.Hire(sim, "recon_tech");

        // Build a Parts Room with 1 shelf (+10 stock capacity).
        InventoryTests.Run(sim,
            new BuildRoomCommand(0, new TileRect(26, 21, 3, 3), "linoleum", Direction.South),
            new PlaceObjectCommand(0, "parts_shelf", new TileCoord(26, 21), GridRotation.R0));
        Assert.Equal(10, PartsMarketState.PartsCapacity(sim));

        InventoryTests.Run(sim, new BuyPartsStockCommand("engine", 2));
        Assert.Equal(2, sim.PartsMarket.StockCount("engine"));

        var car = sim.Cars.Values.First();
        car.Part(PartId.EngineMounts).ExactHealth = 22;
        car.Part(PartId.EngineMounts).FaultState = PartFaultState.Failing;
        car.Part(PartId.TransmissionCore).ExactHealth = 18; // transmission NOT stocked -> triggers >= 1d lead time on OEM!
        car.Part(PartId.TransmissionCore).FaultState = PartFaultState.Failing;

        InventoryTests.Run(sim,
            new SetReconPolicyCommand(ReconPolicyBand.Budget, ReconPreset.StandardRetail, false, 0.5),
            new SetReconPolicyCommand(ReconPolicyBand.Retail, ReconPreset.StandardRetail, false, 0.5),
            new SetReconPolicyCommand(ReconPolicyBand.Premium, ReconPreset.StandardRetail, false, 0.5),
            new SendToReconCommand(car.Id, DeepTeardown: true));

        var events = new List<SimEvent>();
        ReconPlan? observedPlan = null;
        long? engineRepairSpend = null;
        bool testedCancellation = false, testedAfterArrival = false;
        for (int i = 0; i < SimTime.TicksPerDay * 4; i++)
        {
            long spentBeforeTick = car.ReconSpent;
            sim.Tick();
            sim.DrainEvents(events);
            observedPlan ??= car.ActiveReconPlan;
            if (!testedCancellation && car.WaitingForPartsUntilDay > sim.Today)
            {
                var copy = Simulation.FromSave(sim.Content, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
                var waiting = copy.Cars[car.Id];
                Assert.Equal(1, PartsMarketState.ReservedKits(copy));
                Assert.Equal(1, PartsMarketState.ReservedKits(copy, "engine"));
                Assert.Equal(0, PartsMarketState.ReservedKits(copy, "transmission"));
                Assert.Equal(new KitUsage(1, 0, 0, 1, 0), copy.PartsMarket.RecentUsage("engine", copy.Today));
                var shortage = copy.PartsMarket.RecentUsage("transmission", copy.Today);
                Assert.True(shortage.Shortages > 0 && shortage.LongestWait > 0);
                Assert.Equal(8, OrderPartsStockCommand.Quote(copy, new Dictionary<string, int> { ["engine"] = 1 }).FreeSpaces);
                Assert.False(copy.CanEditRepairMethods(waiting));
                Assert.False(copy.ApproveReconPlan(car.Id).Succeeded);
                Assert.DoesNotContain(car.Id, copy.State.ReconQueue);
                Assert.False(new SetReconPartTierCommand(car.Id, PartId.EngineMounts, RepairTier.Skip).Execute(copy).Succeeded);
                waiting.WaitingForPartsUntilDay = copy.Today;
                Assert.False(copy.QueueRecon(car.Id, true).Succeeded);
                Assert.NotNull(waiting.ActiveReconPlan);
                Assert.True(copy.SkipRepairs(car.Id).Succeeded);
                Assert.False(copy.SkipRepairs(car.Id).Succeeded);
                Assert.Equal(0, PartsMarketState.ReservedKits(copy));
                Assert.Equal(2, copy.PartsMarket.StockCount("engine"));
                Assert.Equal(0, copy.PartsMarket.RecentUsage("engine", copy.Today).Installed);
                Assert.Equal(0, waiting.ReconSpent);
                testedCancellation = true;
            }
            if (!testedAfterArrival && car.WaitingForPartsUntilDay < 0 && car.Status == CarStatus.InRecon)
            {
                Assert.False(sim.CanEditRepairMethods(car));
                Assert.False(new SetReconPartTierCommand(car.Id, PartId.TransmissionCore, RepairTier.Skip).Execute(sim).Succeeded);
                testedAfterArrival = true;
            }
            if (engineRepairSpend is null && observedPlan?.Items.Any(item => item.PartId == PartId.EngineMounts && item.Completed) == true)
                engineRepairSpend = car.ReconSpent - spentBeforeTick;
        }

        // The engine kit came off the shelf (no wait for it), the unstocked transmission waited and arrived, and the
        // repair that used the kit was billed once: anything over the kit, not the full parts price again.
        Assert.True(testedCancellation);
        Assert.True(testedAfterArrival);
        Assert.Equal(0, PartsMarketState.ReservedKits(sim));
        Assert.Equal(1, sim.PartsMarket.StockCount("engine"));
        Assert.Equal(new KitUsage(1, 0, 1, 1, 0), sim.PartsMarket.RecentUsage("engine", sim.Today));
        Assert.Equal(0, sim.PartsMarket.RecentUsage("transmission", sim.Today).Installed);
        Assert.Contains(events, e => e is CarWaitingForParts w && w.CarId == car.Id);
        Assert.Contains(events, e => e is CarPartsArrived a && a.CarId == car.Id);
        // (StockedLot is a sandbox store, so the ledger stays empty; check the plan item instead.)
        var repairPlan = Assert.IsType<ReconPlan>(observedPlan);
        var engineItem = repairPlan.Items.Single(i => i.PartId == PartId.EngineMounts);
        Assert.True(engineItem.Completed);
        Assert.Equal(sim.Content.PartCategories.Get("engine").StockUnitCost, engineItem.StockKitCredit);
        Assert.Equal(0, repairPlan.Items.Single(i => i.PartId == PartId.TransmissionCore).StockKitCredit);
        // The kit was paid for when it was shelved, so the car carries its estimate once, not estimate + kit.
        Assert.Equal(Math.Max(engineItem.EstimatedCost, engineItem.StockKitCredit), engineRepairSpend);
    }

    [Fact]
    public void Known_repair_cost_counts_what_the_tech_diagnosed_and_never_hidden_faults()
    {
        var sim = CustomerTests.StockedLot(cars: 1, markup: 0.05, seed: 12);
        var car = sim.Cars.Values.First();
        var known = car.KnownDefects.Select(d => d.DefectId).ToHashSet(StringComparer.Ordinal);
        int index = Enumerable.Range(0, VehicleComponentCatalog.PartCount).First(i =>
            car.Parts[i].Knowledge == PartKnowledge.Unknown
            && car.Parts[i].FaultState is PartFaultState.Healthy
            && (sim.Content.VehicleParts[i].LegacyDefectId is not { } legacy || !known.Contains(legacy)));
        var part = car.Parts[index];

        long baseCost = sim.Guide.KnownRepairCost(car);
        long baseRetail = sim.Guide.Retail(car);

        // A fault nobody has found changes nothing the player can see.
        part.FaultState = PartFaultState.Failing;
        part.ExactHealth = 15;
        Assert.Equal(baseCost, sim.Guide.KnownRepairCost(car));
        Assert.Equal(baseRetail, sim.Guide.Retail(car));

        // Once the tech calls it, the store prices the repair whether or not the call is right.
        part.Knowledge = PartKnowledge.Diagnosed;
        long diagnosedCost = sim.Guide.KnownRepairCost(car);
        Assert.True(diagnosedCost > baseCost);
        part.FaultState = PartFaultState.Healthy;
        part.ExactHealth = 90;
        Assert.Equal(diagnosedCost, sim.Guide.KnownRepairCost(car));
    }

    [Fact]
    public void Tech_specialties_and_bay_equipment_boost_speed_cost_and_accuracy()
    {
        var sim = TestContent.NewGame(seed: 7);
        var spec = sim.State.Catalog.ModelYearSpecs.First();
        var car = new Car(10, spec.ModelId, spec.Year, 60_000, 70, "black", []) { ModelYearSpecId = spec.Id };

        var engineTech = new StaffMember(1, "E", "recon_tech", 0.7, [], 100) { Specialty = StaffSpecialty.Engine };
        var bodyTech = new StaffMember(2, "B", "recon_tech", 0.7, [], 100) { Specialty = StaffSpecialty.BodyPaint };

        Assert.True(DiagnosticEngine.SpecialtyBonus(sim.State.Catalog, engineTech, car, PartId.CylinderHeadGasket)
                    > DiagnosticEngine.SpecialtyBonus(sim.State.Catalog, bodyTech, car, PartId.CylinderHeadGasket));
        Assert.True(DiagnosticEngine.SpecialtyLaborMultiplier(sim.State.Catalog, engineTech, car, PartId.CylinderHeadGasket) < 1.0);

        var (baseCost, baseHrs, _) = DiagnosticEngine.EstimateItem(sim.Content, sim.State.Catalog, car, PartId.Tires, RepairTier.Oem);
        var withMachine = new HashSet<string>(["equip_tires"], StringComparer.Ordinal);
        var (eqCost, eqHrs, _) = DiagnosticEngine.EstimateItem(sim.Content, sim.State.Catalog, car, PartId.Tires, RepairTier.Oem, null, withMachine);
        Assert.True(eqCost < baseCost);
        Assert.True(eqHrs < baseHrs);
    }

    [Fact]
    public void Sublet_sends_car_off_site_and_returns_repaired_without_requiring_a_bay()
    {
        var sim = CustomerTests.StockedLot(cars: 2, markup: 0.05, seed: 31);
        var car = sim.Cars.Values.First();
        car.Part(PartId.BodyPanelsPaint).ExactHealth = 24;
        car.Part(PartId.BodyPanelsPaint).FaultState = PartFaultState.Failing;
        car.Part(PartId.BodyPanelsPaint).Knowledge = PartKnowledge.Diagnosed;

        InventoryTests.Run(sim, new SubletCarCommand(car.Id, "body_shop"));
        Assert.Equal(CarStatus.Sublet, car.Status);
        Assert.Equal("body_shop", car.SubletShopType);

        var events = new List<SimEvent>();
        for (int i = 0; i < SimTime.TicksPerDay * 4; i++)
        {
            sim.Tick();
            sim.DrainEvents(events);
        }

        Assert.Contains(events, e => e is CarSubletReturned ret && ret.CarId == car.Id && ret.PartsFixed >= 1);
        Assert.True(sim.IsGoalDone(Goals.FixOne));
        Assert.Equal(CarStatus.OnStall, car.Status);
        Assert.Equal(100, car.Part(PartId.BodyPanelsPaint).Health);
        Assert.Equal(PartKnowledge.Verified, car.Part(PartId.BodyPanelsPaint).Knowledge);

        var roi = sim.Guide.EstimateReconRoi(sim, car);
        Assert.True(roi.ImmediateWholesaleValue >= MarketGuide.SalvageFloor);
    }

    [Fact]
    public void A_second_cleaning_adds_no_condition_and_the_estimate_counts_the_first()
    {
        var sim = CustomerTests.StockedLot(cars: 1, seed: 44);
        var car = sim.Cars.Values.Single();
        car.MutableDefects.Clear();
        foreach (var part in car.Parts)
        {
            part.ExactHealth = 80;
            part.FaultState = PartFaultState.Healthy;
        }

        car.Condition = 60;
        car.Detailed = false;
        var before = sim.Guide.EstimateReconRoi(sim, car);
        Assert.True(before.ProjectedRetailValue > sim.Guide.Retail(car), "cleaning should raise the projected price");
        Assert.Equal((long)sim.Content.Balance.Staff.DetailCost, before.EstReconCost);

        car.Condition = 66; // as the first cleaning leaves it
        car.Detailed = true;
        var after = sim.Guide.EstimateReconRoi(sim, car);

        Assert.Equal(sim.Guide.Retail(car), after.ProjectedRetailValue);
        Assert.Equal(0, after.EstReconCost);
        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.True(loaded.FindCar(car.Id)!.Detailed);
    }

    [Fact]
    public void Specialist_quotes_one_known_symptom_and_prefers_a_part_diagnosis()
    {
        var sim = CustomerTests.StockedLot(cars: 1, seed: 44);
        var car = sim.Cars.Values.Single();
        car.MutableDefects.Clear();
        foreach (var part in car.Parts)
            part.Knowledge = PartKnowledge.Unknown;
        car.MutableDefects.Add(new CarDefect("rough_engine", known: true));
        car.Part(PartId.Valvetrain).Knowledge = PartKnowledge.Suspected;
        car.Part(PartId.TimingSystem).Knowledge = PartKnowledge.Suspected;

        double priceIndex = sim.PartsMarket.Categories.Values.Average(category => category.PriceIndex);
        long symptomEstimate = (long)Math.Round(sim.Content.Defects.Get("rough_engine").RepairCost * priceIndex);
        Assert.Equal((long)Math.Round(symptomEstimate * 1.35), SubletCarCommand.EstimateSubletCost(sim, car, "machine_shop"));

        car.Part(PartId.CarbEfi).Knowledge = PartKnowledge.Diagnosed;
        var (inHouseParts, hours, _) = DiagnosticEngine.EstimateItem(
            sim.Content, sim.State.Catalog, car, PartId.CarbEfi, RepairTier.Oem, sim.PartsMarket);
        long outsideLabor = (long)Math.Round(hours * 20);
        Assert.Equal((long)Math.Round((inHouseParts + outsideLabor) * 1.35), SubletCarCommand.EstimateSubletCost(sim, car, "machine_shop"));
    }

    [Fact]
    public void Sublet_quote_ignores_hidden_faults_the_dealership_has_not_found()
    {
        var sim = CustomerTests.StockedLot(cars: 1, markup: 0.05, seed: 47);
        var car = sim.Cars.Values.First();
        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            car.Parts[i].Knowledge = PartKnowledge.Unknown;
        }

        var trans = car.Part(PartId.TransmissionCore);
        trans.ExactHealth = 18;
        trans.FaultState = PartFaultState.Failed;

        Assert.Equal(0, SubletCarCommand.EstimateSubletCost(sim, car, "transmission_shop"));
        Assert.False(new SubletCarCommand(car.Id, "transmission_shop").Execute(sim).Succeeded);

        trans.Knowledge = PartKnowledge.Suspected;
        Assert.True(SubletCarCommand.EstimateSubletCost(sim, car, "transmission_shop") > 0);

        // A known defect on the legacy list (e.g. "Bald tires") also counts, even before per-part diagnosis.
        string tiresLegacy = sim.Content.VehicleParts[(int)PartId.Tires].LegacyDefectId!;
        car.Part(PartId.Tires).ExactHealth = 10;
        car.Part(PartId.Tires).FaultState = PartFaultState.Failed;
        Assert.Equal(0, SubletCarCommand.EstimateSubletCost(sim, car, "alignment_tire_shop"));
        car.MutableDefects.RemoveAll(d => d.DefectId == tiresLegacy);
        car.MutableDefects.Add(new CarDefect(tiresLegacy, known: true));
        Assert.True(SubletCarCommand.EstimateSubletCost(sim, car, "alignment_tire_shop") > 0);
    }

    [Fact]
    public void Recon_quote_compares_the_repair_with_selling_at_guide_without_it()
    {
        var sim = CustomerTests.StockedLot(cars: 3, markup: 0.05, seed: 61);
        var car = sim.Cars.Values.First(c => sim.Guide.Retail(c) - sim.Guide.Wholesale(c) > 500);
        var plan = new ReconPlan();
        plan.MutableItems.Add(new ReconPlanItem(PartId.Tires, RepairTier.Oem, 100, 1, 0));
        car.ActiveReconPlan = plan;
        car.Detailed = true; // already cleaned, so the visit adds only what the tires add: nothing

        var quote = sim.Guide.EstimateReconRoi(sim, car);

        Assert.True(quote.ProjectedRetailProfit > quote.ImmediateWholesaleProfit);
        Assert.True(quote.UnrepairedRetailProfit > quote.ProjectedRetailProfit);
        Assert.Equal(quote.ProjectedRetailProfit - quote.UnrepairedRetailProfit, quote.RepairAdvantage);
        Assert.False(quote.RecommendRecon);
    }

    [Fact]
    public void Repair_preview_uses_kits_once_and_only_counts_outstanding_wait_and_cost()
    {
        var sim = CustomerTests.StockedLot(1);
        sim.State.Rules.Sandbox = false;
        var car = Assert.Single(sim.Cars.Values);
        car.FloorplanOwed = 25_000;
        car.AcquiredDay = sim.Today - sim.Content.Balance.Floorplan.CurtailmentDays + 1;
        var plan = car.ActiveReconPlan = new ReconPlan { AwaitingApproval = true };
        var pair = car.Parts.GroupBy(p => PartCategoryCatalog.CategoryOf(p.PartId)).First(g => g.Count() >= 2);
        foreach (var part in pair.Take(2))
            plan.MutableItems.Add(new ReconPlanItem(part.PartId, RepairTier.Upgraded, 300, 1, 0));
        ReconRoiEstimate Quote() => sim.Guide.EstimateReconRoi(sim, car);
        sim.PartsMarket.MutableStockUnits[pair.Key] = 1;
        Assert.True(Quote().EstLeadDays > 0);
        Assert.Equal(1, sim.PartsMarket.StockCount(pair.Key));
        sim.PartsMarket.MutableStockUnits[pair.Key] = 2;
        Assert.Equal(0, Quote().EstLeadDays);
        Assert.Equal(2, sim.PartsMarket.StockCount(pair.Key));
        plan.AwaitingApproval = false;
        car.WaitingForPartsUntilDay = sim.Today + 1;
        var ordered = Quote();
        Assert.Equal(1, ordered.EstLeadDays);
        Assert.Equal(DailySystem.ProjectCarLoan(sim, car, sim.NextBillingDay, 3).Interest, ordered.EstCarryInterest);
        car.WaitingForPartsUntilDay = -1;
        sim.PartsMarket.MutableStockUnits[pair.Key] = 0;
        plan.MutableItems[0].Completed = true;
        car.ReconSpent += 300;
        var arrived = Quote();
        Assert.Equal(0, arrived.EstLeadDays);
        Assert.Equal(ordered.EstReconCost - 300, arrived.EstReconCost);
        Assert.Equal(arrived.ProjectedRetailValue - car.TotalInvested - arrived.EstReconCost - arrived.EstCarryInterest, arrived.ProjectedRetailProfit);
    }

    [Fact]
    public void Recon_roi_never_projects_above_clean_retail_and_rejects_hopeless_cars()
    {
        var sim = CustomerTests.StockedLot(cars: 3, markup: 0.05, seed: 61);
        var car = sim.Cars.Values.OrderBy(c => c.Year).ThenBy(c => c.Id).First();
        long before = sim.Guide.EstimateReconRoi(sim, car).ProjectedRetailValue;

        for (int i = 0; i < VehicleComponentCatalog.PartCount; i++)
        {
            car.Parts[i].ExactHealth = 5;
            car.Parts[i].FaultState = PartFaultState.Failed;
            car.Parts[i].Knowledge = PartKnowledge.Diagnosed;
        }

        var roi = sim.Guide.EstimateReconRoi(sim, car);
        Assert.True(roi.ProjectedRetailValue <= Math.Max(before, MarketGuide.SalvageFloor) + 25,
            $"Projected {roi.ProjectedRetailValue} should not exceed clean projection {before}");
        Assert.True(roi.EstReconCost > roi.ProjectedRetailValue, $"Fixing all 30 parts ({roi.EstReconCost}) should cost more than the car lists for");
        Assert.False(roi.RecommendRecon);
    }

    [Fact]
    public void Save_v7_rejects_v6_and_preserves_parts_market_and_sublet_state()
    {
        var sim = CustomerTests.StockedLot(cars: 1, markup: 0.05, seed: 55);
        var car = sim.Cars.Values.First();
        car.Part(PartId.TransmissionCore).ExactHealth = 18;
        car.Part(PartId.TransmissionCore).FaultState = PartFaultState.Failed;
        car.Part(PartId.TransmissionCore).Knowledge = PartKnowledge.Diagnosed;
        InventoryTests.Run(sim, new SubletCarCommand(car.Id, "transmission_shop"));

        string json = SaveSerializer.Serialize(sim.CreateSave());
        var restored = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
        Assert.Equal(CarStatus.Sublet, restored.FindCar(car.Id)!.Status);
        Assert.Equal("transmission_shop", restored.FindCar(car.Id)!.SubletShopType);
        Assert.Equal(sim.PartsMarket.Categories.Count, restored.PartsMarket.Categories.Count);

        string oldV6 = json.Replace($"\"version\":{SaveData.CurrentVersion}", "\"version\":6", StringComparison.Ordinal);
        Assert.Throws<SaveLoadException>(() => SaveSerializer.Deserialize(oldV6));
    }
}
