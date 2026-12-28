namespace DealershipTycoon.Sim.Events;

public sealed record CustomerArrived(long Tick, int PersonId) : SimEvent(Tick);

/// <summary>
/// A customer left. <paramref name="Bought"/> tells whether they drove off in a car, <paramref name="Reason"/> why not
/// when they didn't, and <paramref name="Unhappy"/> that they left annoyed.
/// </summary>
public sealed record CustomerLeft(long Tick, int PersonId, bool Bought, string Reason, bool Unhappy = false) : SimEvent(Tick);

/// <summary>A car was sold. <paramref name="Profit"/> is price minus everything invested in the car.</summary>
public sealed record CarSold(long Tick, int CarId, string Description, long Price, long Profit, int SalespersonStaffId, int LoanId = 0) : SimEvent(Tick);

public sealed record LoanPaymentMissed(long Tick, int LoanId, string BuyerName, string Description) : SimEvent(Tick);

public sealed record LoanPaidOff(long Tick, int LoanId, string BuyerName, string Description) : SimEvent(Tick);

/// <summary>A tow company has been sent for a car; it reaches the lot on <paramref name="ArrivesDay"/>.</summary>
public sealed record CarTowDispatched(long Tick, int LoanId, string BuyerName, string Description, int ArrivesDay, long Fee) : SimEvent(Tick);

public sealed record CarRepossessed(long Tick, int LoanId, int CarId, string BuyerName, string Description) : SimEvent(Tick);

/// <summary>A repossession came up empty: <paramref name="Unpaid"/> is written off.</summary>
public sealed record LoanCarLost(long Tick, int LoanId, string BuyerName, string Description, long Unpaid) : SimEvent(Tick);

public sealed record PrivateSellerArrived(long Tick, int OfferId, int PersonId, int CarId, string SellerName, long AskingPrice) : SimEvent(Tick);

public sealed record PrivateOfferAppraised(long Tick, int OfferId, int CarId, string AppraiserSummary, int DefectsFound, int SymptomsFound) : SimEvent(Tick);

public sealed record PrivateSellerBought(long Tick, int OfferId, int CarId, string Description, string SellerName, long Price, Deals.TradeInPlan Plan) : SimEvent(Tick);

public sealed record PrivateSellerLeft(long Tick, int OfferId, int PersonId, bool Sold, string Reason) : SimEvent(Tick);
