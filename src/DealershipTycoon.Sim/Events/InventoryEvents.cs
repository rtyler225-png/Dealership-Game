namespace DealershipTycoon.Sim.Events;

public sealed record CarAcquired(long Tick, int CarId, string How) : SimEvent(Tick);

/// <summary>A car the store owns has nowhere to park. It waits off-site, still costing interest.</summary>
public sealed record CarNeedsStall(long Tick, int CarId) : SimEvent(Tick);

public sealed record CarParked(long Tick, int CarId, int StallId) : SimEvent(Tick);

/// <summary>
/// A car stays where it is because no suitable space is free. <paramref name="ForSale"/>: it was put on sale but is
/// not in a For sale space, so nobody can buy it yet. Otherwise it was taken off sale and stays in its sale space.
/// </summary>
public sealed record NoSpaceToMoveTo(long Tick, int CarId, bool ForSale) : SimEvent(Tick);

/// <summary>A car that just arrived is below the store's standard, so it is held off sale.</summary>
public sealed record ArrivalHeldOffSale(long Tick, int CarId) : SimEvent(Tick);

/// <summary>A car was sold to a wholesaler. <paramref name="Profit"/> is price minus everything invested.</summary>
public sealed record CarWholesaled(long Tick, int CarId, string Description, long Price, long Profit) : SimEvent(Tick);

/// <summary>A car reached the aged threshold in balance.json.</summary>
public sealed record CarAged(long Tick, int CarId, int Days) : SimEvent(Tick);

public sealed record StockMarkedDown(long Tick, int Count, long Reduction) : SimEvent(Tick);

/// <summary>A car was stolen off the lot overnight. <paramref name="Invested"/> is what the store had put into it.</summary>
public sealed record CarStolen(long Tick, int CarId, string Description, long Invested) : SimEvent(Tick);

public sealed record AuctionListPosted(long Tick, int LotCount) : SimEvent(Tick);

public sealed record AuctionWon(long Tick, int LotId, int CarId, long Price) : SimEvent(Tick);

public sealed record AuctionLost(long Tick, int LotId, long Price) : SimEvent(Tick);

/// <summary>A pre-sale inspection finished; <paramref name="Found"/> problems the auction hadn't announced turned up.</summary>
public sealed record LotInspected(long Tick, int LotId, int Found, int SymptomsFound = 0) : SimEvent(Tick);

/// <summary>The midnight bill: floorplan interest and upkeep.</summary>
public sealed record DailyCharges(long Tick, long Interest, long Upkeep, long Curtailments) : SimEvent(Tick);

/// <summary>Cash is below zero at midnight. <paramref name="Days"/> in a row so far.</summary>
public sealed record CashNegative(long Tick, int Days, int DaysAllowed) : SimEvent(Tick);

public sealed record WentBankrupt(long Tick) : SimEvent(Tick);

/// <summary>The owned tow truck could not go out for a repossession, so a tow company was hired instead.</summary>
public sealed record TowTruckUnavailable(long Tick, int LoanId, int TruckCarId, string Reason) : SimEvent(Tick);

/// <summary>The first day of a new short month started. <paramref name="PreviousMonthIndex"/> is the month index that just ended.</summary>
public sealed record MonthStarted(long Tick, int PreviousYear, int PreviousMonth, int NewYear, int NewMonth) : SimEvent(Tick);

/// <summary>A flat-battery car was jump-started back to running state.</summary>
public sealed record CarJumpStarted(long Tick, int CarId) : SimEvent(Tick);

/// <summary>The store sent a car to the next auction sale with a reserve (0 = none).</summary>
public sealed record CarConsigned(long Tick, int CarId, long Reserve, int SaleDay) : SimEvent(Tick);

/// <summary>The store's car sold at auction. <see cref="Profit"/> is after the seller's fee and everything invested.</summary>
public sealed record CarSoldAtAuction(long Tick, int CarId, string Description, long Hammer, long SellerFee, long Profit, string Buyer) : SimEvent(Tick);

/// <summary>Bidding didn't reach the store's reserve: the car comes back and the no-sale fee is charged.</summary>
public sealed record CarNoSaleAtAuction(long Tick, int CarId, string Description, long TopBid, long Reserve, long Fee) : SimEvent(Tick);

/// <summary>An auction purchase went back through arbitration. <see cref="Lost"/> is what the store is out (fees, interest, recon).</summary>
public sealed record CarReturnedByArbitration(long Tick, int CarId, string Description, string DefectName, long Refund, long Lost) : SimEvent(Tick);

/// <summary>
/// A sold car's buyer came back with a problem nobody knew about. <paramref name="StorePaid"/>: the store paid for the
/// repair (always under warranty; As Is only within the goodwill limit). Otherwise the store refused.
/// </summary>
public sealed record CarCameBack(long Tick, int CarId, string Description, string Problem, long Cost, Inventory.BuyersGuide Guide, bool StorePaid,
    bool Concealed = false) : SimEvent(Tick);

/// <summary>On a test drive, a customer found a problem the store knew about and kept quiet.</summary>
public sealed record ConcealedProblemSpotted(long Tick, int CarId, string Problem) : SimEvent(Tick);

/// <summary>A buyer complained to the state about a hidden problem: a fine, and a strike toward a licence suspension.</summary>
public sealed record ComplaintFiled(long Tick, string Description, string Problem, long Fine, int ComplaintsThisYear) : SimEvent(Tick);

/// <summary>The state suspended the dealer licence: no customers until <paramref name="UntilDay"/>.</summary>
public sealed record LicenceSuspended(long Tick, int UntilDay) : SimEvent(Tick);

/// <summary>A bulk action on <paramref name="Count"/> cars (or auction lots) begins; its per-car events follow, then <see cref="BulkActionFinished"/>.</summary>
public sealed record BulkActionStarted(long Tick, string Action, int Count) : SimEvent(Tick);

/// <summary>A bulk action is done: <paramref name="Done"/> cars took it; the rest are in <paramref name="Skipped"/> with the reason.</summary>
public sealed record BulkActionFinished(long Tick, string Action, int Done, IReadOnlyList<BulkSkip> Skipped) : SimEvent(Tick);

/// <summary>A car (or, for bids, an auction lot) a bulk action left alone, and why (written for the player).</summary>
public sealed record BulkSkip(int Id, string Reason);
