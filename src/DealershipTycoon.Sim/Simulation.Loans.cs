using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Economy;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.People;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim;

// Sales the store lends the money for. The rules and the daily collecting are in Systems/StoreLoans.cs.
public sealed partial class Simulation
{
    public IReadOnlyList<StoreLoan> Loans => State.Loans;

    /// <summary>What open loans will bring in over the next <paramref name="days"/> days if every buyer pays.</summary>
    public long LoanPaymentsDueWithin(int days)
    {
        long total = 0;
        foreach (var loan in State.Loans.Where(l => l.Status == LoanStatus.Open && l.PaymentsMissed == 0))
        {
            long left = loan.Financed - loan.Collected;
            int made = loan.PaymentsMade;
            for (int day = loan.NextDueDay; day <= Today + days && made < loan.PaymentsDue; day += StoreLoans.DaysBetweenPayments, made++)
            {
                long payment = made >= loan.PaymentsDue - 1 ? left : loan.Financed / loan.PaymentsDue;
                total += payment;
                left -= payment;
            }
        }

        return total;
    }

    /// <summary>A person's name, from the same lists applicants and borrowers share.</summary>
    internal string RandomName()
    {
        var rng = State.Random;
        bool expanded = State.Catalog.Naming == CareerNaming.Expanded;
        var firstNames = expanded ? Content.Names.Expanded.Starts : Content.Names.FirstNames;
        var lastNames = expanded ? Content.Names.Expanded.Ends : Content.Names.LastNames;
        string first = firstNames[rng.NextInt(firstNames.Count)];
        return $"{first} {lastNames[rng.NextInt(lastNames.Count)]}";
    }

    /// <summary>
    /// Sells a car on the store's own loan: the down payment comes in now, the bank is paid for the car, and the buyer
    /// drives it away owing the rest.
    /// </summary>
    internal StoreLoan CompleteLoanSale(Person buyer, Car car, int salespersonStaffId)
    {
        var mind = buyer.Customer!;
        var terms = mind.AgreedLoan ?? StoreLoans.Quote(this, car.StickerPrice);
        ReleaseCarFromWork(car);
        string description = Describe(car);
        int buyerPersonId = Systems.PeopleDirectory.RecordCustomerSale(this, buyer, car, terms.Total, isStoreLoan: true);
        DealershipTycoon.Sim.City.CitySystem.RecordDealershipSale(this, mind.CityCitizenId, buyerPersonId, car.ModelId, car.Year, car.ActualMileage, car.Condition, terms.Total, isStoreLoan: true, loanApr: terms.Apr);
        string buyerName = State.PeopleRegistry[buyerPersonId].Name;
        var loan = new StoreLoan
        {
            Id = State.NewId(),
            BuyerName = buyerName,
            BuyerPersonId = buyerPersonId,
            CarId = car.Id,
            CarDescription = description,
            Credit = mind.Credit ?? CreditGrade.Fair,
            BuyerCreditScore = mind.Credit is { } g && mind.CreditScore >= 660 ? StoreLoans.DefaultScoreFor(g) : mind.CreditScore,
            SoldDay = Today,
            DownPayment = terms.DownPayment,
            SalePrice = terms.Price,
            Apr = terms.Apr,
            Financed = terms.Financed,
            PaymentsDue = terms.Payments,
            Invested = car.TotalInvested,
            NextDueDay = Today + StoreLoans.DaysBetweenPayments,
        };
        State.MutableLoans.Add(loan);

        var departFrom = car.Position;
        Comebacks.RecordSale(this, car, description, terms.Price);
        // The books count the whole contract as the sale; money that never arrives is written off later.
        RemoveCar(car, terms.DownPayment, LedgerCategory.CarSales, $"Down payment: {description}", disposalPrice: terms.Total);
        Ledger.MutableDisposals[^1] = Ledger.MutableDisposals[^1] with
        {
            OnStoreLoan = true,
            LoanId = loan.Id,
            BuyerPersonId = buyerPersonId,
            BuyerName = buyerName,
        };
        car.StallId = 0;
        car.Status = CarStatus.AwaitingStall;
        State.MutableLoanCars.Add(car.Id, car);
        Publish(new CarSold(Clock.Tick, car.Id, description, terms.Total, terms.Total - car.TotalInvested, salespersonStaffId, loan.Id));
        ChangeReputation(State.Reputation >= 0.85 ? 0.003 : 0.01);
        mind.Bought = true;

        car.Position = departFrom;
        DriveAway(car);
        RemovePerson(buyer);
        Publish(new CustomerLeft(Clock.Tick, buyer.Id, true, "Bought a car on a store loan"));
        return loan;
    }

    /// <summary>The car is gone: everything still owed on it comes off the books.</summary>
    internal void WriteOff(StoreLoan loan, long unpaid, string modelId) =>
        Ledger.MutableDisposals.Add(new CarDisposal(Today, DisposalKind.WriteOff, loan.CarDescription, 0, unpaid,
            Today - loan.SoldDay, modelId, LoanId: loan.Id));

    /// <summary>A repossessed car goes back into stock at what it's worth now.</summary>
    internal void TakeBack(Car car, StoreLoan loan, long unpaid)
    {
        // It has had an owner, and nothing left over from the first time round still applies.
        car.IsFactoryNew = false;
        car.ArbitrationUntilDay = 0;
        car.AuctionReserve = 0;
        car.MutableAnnouncedAtSale.Clear();
        car.DiscloseProblems = true;
        car.DaysSinceStarted = 0;
        car.LotPuddleType = null;
        car.WaitingForPartsUntilDay = 0;
        car.SubletShopType = null;
        car.SubletReturnDay = 0;

        long value = Guide.AuctionWholesale(car);
        car.PurchaseCost = value;
        car.AuctionBuyerFee = 0;
        car.IsTradeIn = false;
        car.BookValueAtPurchase = Guide.Retail(car);
        car.FloorplanOwed = 0;
        car.InterestPaid = 0;
        car.ReconSpent = 0;
        car.CurtailmentPaid = false;
        car.ReconInspected = false;
        car.ReconStep = null;
        car.ReconTicksLeft = 0;
        car.ShopChecked = ShopCheck.None;
        car.ActiveReconPlan = null;
        car.DeepTeardownRequested = false;
        car.HeldOffSale = false;
        car.HeldForStandard = false;
        car.SkipMarkdowns = false;
        car.SkipAutoWholesale = false;
        car.AcquiredDay = Today;
        car.BuyersGuide = State.Rules.DefaultBuyersGuide;
        SetSticker(car, MarketGuide.StickerFor(Guide.Retail(car), EffectiveDefaultMarkup));
        car.Status = CarStatus.AwaitingStall;
        State.MutableCars.Add(car.Id, car);
        Ledger.MutableDisposals.Add(new CarDisposal(Today, DisposalKind.WriteOff, loan.CarDescription, value, unpaid,
            Today - loan.SoldDay, car.ModelId, LoanId: loan.Id));
        Publish(new CarAcquired(Clock.Tick, car.Id, "repossession"));
        HoldIfBelowStandard(car);
        if (FreeStallFor(car) is { } stall)
        {
            ParkCar(car, stall);
        }
        else
        {
            Publish(new CarNeedsStall(Clock.Tick, car.Id));
        }
    }
}
