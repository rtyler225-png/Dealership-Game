using DealershipTycoon.Game.UI;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Tests;

public class PeopleWikiTests
{
    [Fact]
    public void Career_registers_candidates_staff_and_rival_owners_with_demographics()
    {
        var sim = TestContent.NewGame(seed: 19);
        Assert.NotEmpty(sim.State.Candidates);
        Assert.NotEmpty(sim.State.RivalDealers);

        foreach (var candidate in sim.State.Candidates)
        {
            Assert.True(sim.State.PeopleRegistry.TryGetValue(candidate.Id, out var bio));
            Assert.Equal(PersonRoleTag.Candidate, bio!.Role);
            Assert.InRange(bio.Age(sim.Clock.CurrentDate.Year), 18, 70);
            Assert.InRange(bio.AnnualIncome, 5_000, 150_000);
            Assert.InRange(bio.CreditScore, Ledger.MinCreditScore, Ledger.MaxCreditScore);
        }

        foreach (var dealer in sim.State.RivalDealers)
        {
            var ownerBio = sim.State.PeopleRegistry.Values.FirstOrDefault(p => p.RivalDealerId == dealer.Id);
            Assert.NotNull(ownerBio);
            Assert.Equal(PersonRoleTag.RivalOwner, ownerBio!.Role);
            Assert.Equal(dealer.Owner, ownerBio.Name);
        }

        var pick = sim.State.Candidates[0];
        InventoryTests.Run(sim, new HireCommand(pick.Id));
        Assert.Equal(PersonRoleTag.Staff, sim.State.PeopleRegistry[pick.Id].Role);
    }

    [Fact]
    public void Sales_store_loans_and_repossessions_link_people_and_car_title_history()
    {
        var sim = TestContent.NewGame(seed: 22);
        sim.State.Rules.MinSaleCondition = 0;
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));

        // 1. Retail cash sale
        var retailCar = StoreLoanTests.AddUsedCar(sim);
        Assert.True(retailCar.TitleHistory.Count >= 1);
        var cashBuyer = CustomerSystem.Spawn(sim, loanBuyer: false)!;
        int cashProfileId = cashBuyer.Customer!.PersonProfileId;
        sim.CompleteSale(cashBuyer, retailCar, retailCar.StickerPrice, 0);

        Assert.True(sim.State.PeopleRegistry.TryGetValue(cashProfileId, out var cashProfile));
        Assert.Equal(cashBuyer.Customer.Name, cashProfile!.Name);
        Assert.Contains(cashProfile.OwnershipHistory, h => h.CarId == retailCar.Id && h.How == "Retail purchase");
        Assert.Contains(retailCar.TitleHistory, t => t.PersonId == cashProfileId && t.Event == "Bought retail");
        Assert.Equal(cashProfileId, sim.Ledger.Disposals[^1].BuyerPersonId);

        // 2. Store loan sale + repossession updates borrower ownership record & car title timeline
        var loanCar = StoreLoanTests.AddUsedCar(sim);
        var borrower = CustomerSystem.Spawn(sim, loanBuyer: true)!;
        int borrowerProfileId = borrower.Customer!.PersonProfileId;
        var loan = sim.CompleteLoanSale(borrower, loanCar, 0);
        Assert.Equal(borrowerProfileId, loan.BuyerPersonId);

        var borrowerProfile = sim.State.PeopleRegistry[borrowerProfileId];
        Assert.Single(borrowerProfile.OwnershipHistory, h => h.CarId == loanCar.Id && h.DisposedDay is null);

        sim.State.Rules.OwnsTowTruck = true;
        loan.Stopped = true;
        StoreLoanTests.RunOut(sim, loan);
        if (loan.Status == LoanStatus.Repossessed)
        {
            Assert.Contains(borrowerProfile.OwnershipHistory, h => h.CarId == loanCar.Id && h.How == "Repossessed" && h.DisposedDay is not null);
            Assert.Contains(loanCar.TitleHistory, t => t.PersonId == borrowerProfileId && t.Event == "Repossessed by dealership");
        }

        string json = SaveSerializer.Serialize(sim.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch });
        var loaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
        Assert.Equal(json, SaveSerializer.Serialize(loaded.CreateSave() with { SavedAtUtc = DateTime.UnixEpoch }));
    }

    [Fact]
    public void Trade_in_records_seller_in_people_directory_and_car_title_history()
    {
        var (sim, staff) = ShopperHelpTests.StoreWithSalesperson();
        var shopper = CustomerSystem.Spawn(sim, loanBuyer: false)!;
        var tradeCar = CarFactory.Create(sim.Content, sim.State.Catalog, sim.State.Random, sim.State.NewId(), sim.Clock.CurrentDate.Year);
        sim.AcquireCar(tradeCar, 2_000, "auction");
        // Verify direct PeopleDirectory.RecordTradeIn cross-links trade car and customer
        var customerProfile = shopper.Customer!;
        PeopleDirectory.RecordTradeIn(sim, shopper, tradeCar, 2_100);
        Assert.True(sim.State.PeopleRegistry.TryGetValue(customerProfile.PersonProfileId, out var bio));
        Assert.Contains(bio!.OwnershipHistory, h => h.CarId == tradeCar.Id && h.How == "Traded in to store");
        Assert.Contains(tradeCar.TitleHistory, t => t.PersonId == bio.Id && t.Event == "Traded in");
        _ = staff;
    }

    [Fact]
    public void Legacy_v33_save_backfills_people_registry_on_load()
    {
        var sim = TestContent.NewGame(seed: 25);
        var save = sim.CreateSave();
        var legacy = save with
        {
            Version = 33,
            Extra = save.Extra with { PeopleRegistry = [] },
        };

        var loaded = Simulation.FromSave(TestContent.Database, legacy);
        Assert.NotEmpty(loaded.State.PeopleRegistry);
        Assert.All(loaded.State.Candidates, c => Assert.True(loaded.State.PeopleRegistry.ContainsKey(c.Id)));
        Assert.All(loaded.State.RivalDealers, d => Assert.Contains(loaded.State.PeopleRegistry.Values, p => p.RivalDealerId == d.Id));
    }

    [Fact]
    public void Candidate_wiki_credit_score_does_not_leak_exact_hidden_skill()
    {
        var sim = TestContent.NewGame(seed: 31);
        var mismatch = sim.State.Candidates
            .Count(c => sim.State.PeopleRegistry[c.Id].CreditScore != Math.Clamp(610 + c.SkillScore * 2, 520, 810));
        Assert.True(mismatch > 0);
    }

    [Fact]
    public void Repossessed_borrower_does_not_return_and_repeat_buyer_trade_in_closes_prior_ownership()
    {
        var sim = TestContent.NewGame(seed: 32);
        sim.State.Rules.MinSaleCondition = 0;
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 10));

        // 1. Repossessed borrower should never appear in returning pool.
        var badCar = StoreLoanTests.AddUsedCar(sim);
        var badBuyer = CustomerSystem.Spawn(sim, loanBuyer: true)!;
        int badId = badBuyer.Customer!.PersonProfileId;
        var loan = sim.CompleteLoanSale(badBuyer, badCar, 0);
        sim.State.Rules.OwnsTowTruck = true;
        loan.Stopped = true;
        StoreLoanTests.RunOut(sim, loan);
        sim.RemovePerson(badBuyer);

        // 2. Register a satisfied prior buyer with an active car on record, then call RecordTradeIn for that model.
        var happyCar = StoreLoanTests.AddUsedCar(sim);
        var happyBuyer = CustomerSystem.Spawn(sim, loanBuyer: false)!;
        int happyId = happyBuyer.Customer!.PersonProfileId;
        sim.CompleteSale(happyBuyer, happyCar, happyCar.StickerPrice, 0);
        var happyBio = sim.State.PeopleRegistry[happyId];
        Assert.Contains(happyBio.OwnershipHistory, r => r.CarId == happyCar.Id && r.DisposedDay is null);

        var tradedCar = new Car(sim.State.NewId(), happyCar.ModelId, happyCar.Year, 55_000, 75, happyCar.PaintId, []);
        PeopleDirectory.RecordTradeIn(sim, happyBuyer, tradedCar, 2_000);
        var updatedRecord = Assert.Single(happyBio.OwnershipHistory, r => r.CarId == happyCar.Id);
        Assert.NotNull(updatedRecord.DisposedDay);
        Assert.Equal("Traded in toward next car", updatedRecord.How);

        if (loan.Status == LoanStatus.Repossessed)
        {
            Assert.Contains(sim.State.PeopleRegistry[badId].OwnershipHistory, h => h.How == "Repossessed");
            for (int i = 0; i < 20; i++)
            {
                var spawned = CustomerSystem.Spawn(sim, loanBuyer: true);
                if (spawned?.Customer is { } m)
                {
                    Assert.NotEqual(badId, m.PersonProfileId);
                    sim.RemovePerson(spawned);
                }
            }
        }
    }

    [Fact]
    public void People_wiki_role_filter_and_tow_truck_illustration_work()
    {
        var sim = TestContent.NewGame(seed: 33);
        InventoryTests.Run(sim, new HireCommand(sim.State.Candidates[0].Id), new BuyTowTruckCommand(false));

        var db = new WikiDatabase(sim);
        var employees = db.Query(new WikiQuery(WikiCategory.People, RoleFilter: "Employee"));
        var applicants = db.Query(new WikiQuery(WikiCategory.People, RoleFilter: "Applicant"));
        var rivals = db.Query(new WikiQuery(WikiCategory.People, RoleFilter: "Rival owner"));
        Assert.Single(employees);
        Assert.Equal(sim.State.Candidates.Count, applicants.Count);
        Assert.Equal(sim.State.RivalDealers.Count, rivals.Count);

        var truck = sim.FindTowTruck()!;
        var fig = new WikiPages(sim).Illustration("car:" + truck.Id);
        Assert.NotNull(fig);
        Assert.True(fig!.IsTowTruck);
    }
}
