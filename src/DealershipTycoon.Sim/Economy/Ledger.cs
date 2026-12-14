namespace DealershipTycoon.Sim.Economy;

/// <summary>What a cash movement was for. Drives the monthly profit and loss screen.</summary>
public enum LedgerCategory
{
    Construction,
    DemolitionRefund,
    CarSales,
    CarPurchases,
    AuctionFees,
    Wholesale,
    Recon,
    Wages,
    Utilities,
    FloorplanInterest,
    FloorplanCurtailment,
    FloorplanPayoff,
    Theft,
    Other,
    Comebacks,

    /// <summary>Payments buyers make on the store's own loans.</summary>
    LoanPayments,
    Repossession,
    BankLoanProceeds,
    BankLoanPayments,
    Advertising,
    FactoryDelivery,
}

public sealed record LedgerEntry(long Tick, int DayIndex, LedgerCategory Category, long Amount, string Memo);

public enum DisposalKind
{
    Retail,
    Wholesale,
    Stolen,

    /// <summary>Sold at the wholesale auction.</summary>
    Auction,

    /// <summary>Sent back to the auction through arbitration.</summary>
    Returned,

    /// <summary>Money owed on a store loan that isn't coming, after any car recovered or note buyout.</summary>
    WriteOff,
}

/// <summary>A car disposal or a store-loan adjustment, including proceeds and book value.</summary>
public sealed record CarDisposal(int DayIndex, DisposalKind Kind, string Description, long Price, long Invested, int DaysInStock, string ModelId = "",
    bool OnStoreLoan = false, int LoanId = 0, int BuyerPersonId = 0, string BuyerName = "")
{
    public long Profit => Price - Invested;

    // Note sales use the existing store-loan flag to distinguish their write-off from repossession and forgiveness.
    public bool IsNoteSale => Kind == DisposalKind.WriteOff && OnStoreLoan;
}

/// <summary>
/// The store's cash and the floorplan credit line. Every change of cash goes through <see cref="Post"/>
/// so the P&amp;L always adds up. Amounts are whole dollars; negative is money out.
/// </summary>
public sealed class Ledger
{
    private readonly List<LedgerEntry> _entries = [];
    private readonly List<CarDisposal> _disposals = [];

    public const int MinCreditScore = 300;
    public const int MaxCreditScore = 850;

    public Ledger(long cash, long floorplanLimit)
    {
        Cash = cash;
        FloorplanLimit = floorplanLimit;
        BaseFloorplanLimit = floorplanLimit;
    }

    public long Cash { get; private set; }

    /// <summary>The most the bank will lend against inventory.</summary>
    public long FloorplanLimit { get; internal set; }

    /// <summary>Baseline floorplan limit before business credit adjustments.</summary>
    public long BaseFloorplanLimit { get; internal set; }

    /// <summary>Business credit score (300–850): drives floorplan limit, APR, and bank loan eligibility.</summary>
    public int CreditScore { get; internal set; } = 660;

    internal void AdjustCredit(int delta) =>
        CreditScore = Math.Clamp(CreditScore + delta, MinCreditScore, MaxCreditScore);

    /// <summary>Principal currently owed on floored cars. Kept in sync by the inventory code.</summary>
    public long FloorplanBalance { get; internal set; }

    public long FloorplanAvailable => Math.Max(0, FloorplanLimit - FloorplanBalance);

    /// <summary>Consecutive midnights with negative cash. Career games end at the limit in balance.json.</summary>
    public int DaysNegativeCash { get; internal set; }

    public IReadOnlyList<LedgerEntry> Entries => _entries;

    /// <summary>Every car sold, wholesaled or stolen, for the finances screen.</summary>
    public IReadOnlyList<CarDisposal> Disposals => _disposals;

    internal List<CarDisposal> MutableDisposals => _disposals;

    internal void Post(long tick, int dayIndex, LedgerCategory category, long amount, string memo)
    {
        if (amount == 0)
        {
            return;
        }

        Cash += amount;
        _entries.Add(new LedgerEntry(tick, dayIndex, category, amount, memo));
    }

    internal void Restore(long cash, IEnumerable<LedgerEntry> entries)
    {
        Cash = cash;
        _entries.Clear();
        _entries.AddRange(entries);
    }
}
