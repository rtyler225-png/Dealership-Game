using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Deals;
using DealershipTycoon.Sim.Dev;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Save;
using DealershipTycoon.Sim.Systems;
using DealershipTycoon.Game.UI;

namespace DealershipTycoon.Sim.Tests;

public class StoreLoanAndDealPolishTests
{
    private static (Simulation Sim, StoreLoan Loan) CreateBehindLoan(ulong seed = 71, double? apr = null)
    {
        var sim = TestContent.NewGame(seed);
        sim.State.Rules.MinSaleCondition = 0;
        InventoryTests.Run(sim, new SetLendingPolicyCommand(true, CreditGrade.Bad, 20));
        if (apr is { } rate)
        {
            InventoryTests.Run(sim, new SetStoreLoanAprCommand(rate));
        }

        var car = StoreLoanTests.AddUsedCar(sim);
        var buyer = CustomerSystem.Spawn(sim, loanBuyer: true)!;
        var loan = sim.CompleteLoanSale(buyer, car, 0);
        loan.PaymentsMissed = 1;
        loan.NextDueDay = sim.Today;
        return (sim, loan);
    }

    [Fact]
    public void Grace_extension_pushes_due_date_reduces_missed_and_boosts_city_sentiment()
    {
        var (sim, loan) = CreateBehindLoan(seed: 72);
        var citizen = sim.City.FindCitizenByProfile(loan.BuyerPersonId);
        double beforeSent = citizen?.DealershipSentiment ?? 0;

        var res = new ExtendLoanCommand(loan.Id).Execute(sim);
        Assert.True(res.Succeeded);
        Assert.True(loan.GraceUsed);
        Assert.Equal(0, loan.PaymentsMissed);
        Assert.Equal(sim.Today + StoreLoans.DaysBetweenPayments, loan.NextDueDay);
        if (citizen is not null)
        {
            Assert.True(citizen.DealershipSentiment > beforeSent);
        }

        // Cannot be granted twice
        loan.PaymentsMissed = 1;
        Assert.False(new ExtendLoanCommand(loan.Id).Execute(sim).Succeeded);
    }

    [Fact]
    public void Early_repossession_recovers_delinquent_car_and_updates_loan_status()
    {
        var (sim, loan) = CreateBehindLoan(seed: 73);
        long cashBefore = sim.Ledger.Cash;

        var res = new RepossessLoanCommand(loan.Id).Execute(sim);
        Assert.True(res.Succeeded);
        Assert.Equal(LoanStatus.Towing, loan.Status);
        Assert.Equal(cashBefore - StoreLoans.RepossessionFee, sim.Ledger.Cash);
    }

    [Fact]
    public void Selling_store_loan_note_pays_buyout_cash_and_closes_loan()
    {
        var (sim, loan) = CreateBehindLoan(seed: 74);
        long unpaid = loan.Owed;
        long expectedBuyout = StoreLoans.BuyoutValue(loan);
        Assert.True(expectedBuyout > 0 && expectedBuyout < loan.Owed);
        long cashBefore = sim.Ledger.Cash;
        int month = sim.Calendar.MonthIndexOf(sim.Today);
        long profitBefore = DealershipAnalytics.ComputeMonthNetProfit(sim, month);
        int disposalsBefore = sim.Ledger.Disposals.Count;

        var res = new SellLoanCommand(loan.Id).Execute(sim);
        Assert.True(res.Succeeded);
        Assert.Equal(LoanStatus.Sold, loan.Status);
        Assert.Equal(0, loan.Owed);
        Assert.Equal(cashBefore + expectedBuyout, sim.Ledger.Cash);
        Assert.False(sim.State.LoanCars.ContainsKey(loan.CarId));
        var adjustment = Assert.Single(sim.Ledger.Disposals.Skip(disposalsBefore));
        Assert.True(adjustment.IsNoteSale);
        Assert.Equal(loan.Id, adjustment.LoanId);
        Assert.Equal(expectedBuyout - unpaid, adjustment.Profit);
        Assert.Equal(profitBefore + adjustment.Profit, DealershipAnalytics.ComputeMonthNetProfit(sim, month));
        Assert.False(new SellLoanCommand(loan.Id).Execute(sim).Succeeded);

        var reloaded = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim.CreateSave())));
        Assert.Equal(adjustment, reloaded.Ledger.Disposals.Last());
        Assert.True(reloaded.Ledger.Disposals.Last().IsNoteSale);
        var history = Assert.Single(new WikiDatabase(reloaded).Timeline(),
            item => item.Headline.EndsWith("store loan note sold", StringComparison.Ordinal));
        Assert.Contains("Discount", history.Detail);

        // Predatory APR receives a steeper buyout discount
        var (_, fairLoan) = CreateBehindLoan(seed: 75, apr: 0.24);
        var (_, predatoryLoan) = CreateBehindLoan(seed: 75, apr: 5.0);
        double fairRatio = StoreLoans.BuyoutValue(fairLoan) / (double)fairLoan.Owed;
        double predRatio = StoreLoans.BuyoutValue(predatoryLoan) / (double)predatoryLoan.Owed;
        Assert.True(predRatio < fairRatio);
    }

    [Fact]
    public void Writing_off_delinquent_loan_records_writeoff_and_clears_active_loan()
    {
        var (sim, loan) = CreateBehindLoan(seed: 76);
        long unpaid = loan.Owed;
        int writesBefore = sim.Ledger.Disposals.Count(d => d.Kind == DisposalKind.WriteOff);

        var res = new ForgiveLoanCommand(loan.Id).Execute(sim);
        Assert.True(res.Succeeded);
        Assert.Equal(LoanStatus.Lost, loan.Status);
        Assert.False(sim.State.LoanCars.ContainsKey(loan.CarId));
        var writeOffs = sim.Ledger.Disposals.Where(d => d.Kind == DisposalKind.WriteOff).ToList();
        Assert.Equal(writesBefore + 1, writeOffs.Count);
        Assert.Equal(unpaid, writeOffs[^1].Invested);
    }

    [Fact]
    public void Offer_warranty_in_deal_raises_buyer_limit_mood_and_offer_once()
    {
        var sim = TestContent.NewGame(seed: 5);
        DemoSetup.Build(sim);
        sim.ProcessCommands();

        Deal? found = null;
        for (int i = 0; i < SimTime.TicksPerDay * 3 && found is null; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
            found = sim.OpenDeals.FirstOrDefault(d => sim.FindCar(d.CarId) is { IsFactoryNew: false, BuyersGuide: BuyersGuide.AsIs });
        }

        Assert.NotNull(found);
        var deal = found!;
        InventoryTests.Run(sim, new TakeOverDealCommand(deal.Id));

        long offerBefore = deal.CustomerOffer;
        double moodBefore = deal.Mood;
        long limitBefore = deal.EffectiveWalkaway;

        var res = new OfferWarrantyInDealCommand(deal.Id).Execute(sim);
        Assert.True(res.Succeeded);
        Assert.True(deal.WarrantyOfferedInDeal);
        Assert.Equal(BuyersGuide.Warranty30, sim.FindCar(deal.CarId)!.BuyersGuide);
        Assert.True(deal.EffectiveWalkaway > limitBefore);
        Assert.True(deal.CustomerOffer >= offerBefore);
        Assert.True(deal.Mood >= moodBefore);

        // Cannot offer warranty twice on the same deal
        Assert.False(new OfferWarrantyInDealCommand(deal.Id).Execute(sim).Succeeded);
    }

    [Fact]
    public void Save_v39_round_trips_grace_used_and_sold_loan_status()
    {
        var (sim1, loan1) = CreateBehindLoan(seed: 78);
        Assert.True(new ExtendLoanCommand(loan1.Id).Execute(sim1).Succeeded);

        var (sim2, loan2) = CreateBehindLoan(seed: 79);
        Assert.True(new SellLoanCommand(loan2.Id).Execute(sim2).Succeeded);

        var save1 = sim1.CreateSave();
        Assert.Equal(SaveData.CurrentVersion, save1.Version);
        var reloaded1 = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(save1)));
        Assert.True(Assert.Single(reloaded1.Loans).GraceUsed);

        var reloaded2 = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(SaveSerializer.Serialize(sim2.CreateSave())));
        Assert.Equal(LoanStatus.Sold, Assert.Single(reloaded2.Loans).Status);
        var portfolio = DealershipAnalytics.BuildLoanPortfolio(reloaded2);
        Assert.Equal(1, portfolio.Sold);
    }
}
