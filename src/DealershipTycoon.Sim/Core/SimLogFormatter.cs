using DealershipTycoon.Sim.City;
using DealershipTycoon.Sim.Commands;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim.Core;

/// <summary>
/// Readable formatting for diagnostic log lines: expands bulk collections, groups skip reasons, and
/// produces single-line policy snapshots without ever touching RNG.
/// </summary>
public static class SimLogFormatter
{
    private const int SampleLimit = 6;

    public static string FormatCommand(ISimCommand command) => command switch
    {
        PlaceFactoryOrderCommand c =>
            $"PlaceFactoryOrderCommand {{ Trims = {c.Units.Count}, TotalUnits = {c.Units.Values.Sum()}, MaxInvoice = {c.MaxInvoice}, Units = [{FormatPairs(c.Units)}] }}",
        InspectLotsCommand c =>
            $"InspectLotsCommand {{ Count = {c.LotIds.Count}, LotIds = [{SampleIds(c.LotIds)}] }}",
        PlaceBidsCommand c =>
            $"PlaceBidsCommand {{ Count = {c.LotIds.Count}, PctOfDealerPrice = {c.PctOfDealerPrice:0.###}, Budget = {c.Budget}, MaxCars = {c.MaxCars}, MinimumGross = {c.MinimumGross}, CashReserve = {c.CashReserve}, LoanReserve = {c.LoanReserve}, LotIds = [{SampleIds(c.LotIds)}] }}",
        PutCarsOnSaleCommand c =>
            $"PutCarsOnSaleCommand {{ Count = {c.CarIds.Count}, CarIds = [{SampleIds(c.CarIds)}] }}",
        TakeCarsOffSaleCommand c =>
            $"TakeCarsOffSaleCommand {{ Count = {c.CarIds.Count}, CarIds = [{SampleIds(c.CarIds)}] }}",
        MoveCarsCommand c =>
            $"MoveCarsCommand {{ Count = {c.CarIds.Count}, FirstStallId = {c.FirstStallId}, CarIds = [{SampleIds(c.CarIds)}] }}",
        SendCarsToReconCommand c =>
            $"SendCarsToReconCommand {{ Count = {c.CarIds.Count}, DeepTeardown = {c.DeepTeardown}, CarIds = [{SampleIds(c.CarIds)}] }}",
        BalanceRepairJobsCommand c =>
            $"BalanceRepairJobsCommand {{ Count = {c.Assignments.Count}, CarToStaff = [{string.Join(", ", c.Assignments.Take(SampleLimit).Select(a => $"{a.CarId}->{a.StaffId}"))}] }}",
        PullCarsFromRepairLineCommand c =>
            $"PullCarsFromRepairLineCommand {{ Count = {c.CarIds.Count}, CarIds = [{SampleIds(c.CarIds)}] }}",
        SkipRepairsOnCarsCommand c =>
            $"SkipRepairsOnCarsCommand {{ Count = {c.CarIds.Count}, CarIds = [{SampleIds(c.CarIds)}] }}",
        JumpStartCarsCommand c =>
            $"JumpStartCarsCommand {{ Count = {c.CarIds.Count}, CarIds = [{SampleIds(c.CarIds)}] }}",
        PriceCarsAtGuideCommand c =>
            $"PriceCarsAtGuideCommand {{ Count = {c.CarIds.Count}, Markup = {c.Markup:+0.###;-0.###;0}, CarIds = [{SampleIds(c.CarIds)}] }}",
        ApproveReconPlansCommand c =>
            $"ApproveReconPlansCommand {{ Count = {c.CarIds.Count}, CarIds = [{SampleIds(c.CarIds)}] }}",
        SetBuyersGuidesCommand c =>
            $"SetBuyersGuidesCommand {{ Count = {c.CarIds.Count}, Guide = {c.Guide}, CarIds = [{SampleIds(c.CarIds)}] }}",
        ConsignCarsCommand c =>
            $"ConsignCarsCommand {{ Count = {c.CarIds.Count}, NoMinimum = {c.NoMinimum}, CarIds = [{SampleIds(c.CarIds)}] }}",
        WholesaleCarsCommand c =>
            $"WholesaleCarsCommand {{ Count = {c.CarIds.Count}, CarIds = [{SampleIds(c.CarIds)}] }}",
        WithdrawConsignmentsCommand c =>
            $"WithdrawConsignmentsCommand {{ Count = {c.CarIds.Count}, CarIds = [{SampleIds(c.CarIds)}] }}",
        SetStallRoleCommand c =>
            $"SetStallRoleCommand {{ Count = {c.StallIds.Count}, Role = {c.Role}, StallIds = [{SampleIds(c.StallIds)}] }}",
        _ => command.ToString() ?? command.GetType().Name,
    };

    public static string FormatEvent(SimEvent simEvent) => simEvent switch
    {
        BulkActionFinished f when f.Skipped.Count == 0 =>
            $"BulkActionFinished {{ Tick = {f.Tick}, Action = {f.Action}, Done = {f.Done}, Skipped = 0 }}",
        BulkActionFinished f =>
            $"BulkActionFinished {{ Tick = {f.Tick}, Action = {f.Action}, Done = {f.Done}, Skipped = {f.Skipped.Count}, Reasons = [{FormatSkipReasons(f.Skipped)}] }}",
        _ => simEvent.ToString() ?? simEvent.GetType().Name,
    };

    public static bool IsPolicyCommand(ISimCommand command) => command is
        SetArrivalStandardCommand
        or SetTradeInTermsCommand
        or SetPrivateBuyingCommand
        or SetTradeInPolicyCommand
        or SetSalesPolicyCommand
        or SetWholesalePolicyCommand
        or SetMarkdownPolicyCommand
        or SetAuctionBuyingRuleCommand
        or SetDefaultMarkupCommand
        or SetStaffDiscountCommand
        or SetLendingPolicyCommand
        or SetStoreLoanAprCommand
        or SetReconPolicyCommand
        or SetRepairReviewCommand
        or StartCampaignCommand
        or CancelCampaignCommand
        or SignFranchiseCommand
        or SetSandboxCommand;

    public static string FormatPolicies(Simulation sim)
    {
        var r = sim.State.Rules;
        double aprPct = StoreLoans.CurrentApr(sim) * 100.0;
        string franchise = string.IsNullOrEmpty(r.FranchiseMakerId) ? "None" : $"{r.FranchiseMakerId}(d{r.FranchiseEndsDay})";
        int ads = sim.State.City.Campaigns.Count(c => c.Active);
        return $"MinCond={r.MinSaleCondition} HoldProb={r.HoldKnownProblems} Guide={r.DefaultBuyersGuide} DefaultMarkup={sim.EffectiveDefaultMarkup * 100:+0.#;-0.#;0}% Goodwill=${r.AsIsGoodwillLimit:N0} "
            + $"StaffDiscount={sim.StaffDiscountRate * 100:0.##}% PrivateBuying={r.AutoBuyPrivateCars} TradeIns={r.AcceptTradeIns} TradeOffer={r.TradeInOfferPercent}% TradeMinCond={r.TradeInMinCondition} "
            + $"TradeMaxMiles={r.TradeInMaxMiles} RefuseUpsideDown={r.RefuseUpsideDownTradeIns} "
            + $"Lending={r.LendingEnabled} Weakest={r.WeakestCredit} MinDown={r.MinDownPercent}% StoreApr={aprPct:0.0}% "
            + $"Franchise={franchise} Ads={ads} Sandbox={r.Sandbox}";
    }

    private static string SampleIds(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return string.Empty;
        if (ids.Count <= SampleLimit) return string.Join(',', ids);
        return string.Join(',', ids.Take(SampleLimit)) + $",+{ids.Count - SampleLimit} more";
    }

    private static string FormatPairs(IReadOnlyDictionary<string, int> units)
    {
        if (units.Count == 0) return string.Empty;
        var items = units.OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(SampleLimit).Select(kv => $"{kv.Key}:{kv.Value}").ToList();
        if (units.Count > SampleLimit) items.Add($"+{units.Count - SampleLimit} more");
        return string.Join(", ", items);
    }

    private static string FormatSkipReasons(IReadOnlyList<BulkSkip> skipped)
    {
        return string.Join("; ", skipped
            .GroupBy(s => s.Reason)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(5)
            .Select(g => $"{g.Key} x{g.Count()}"));
    }
}
