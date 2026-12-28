using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Systems;

namespace DealershipTycoon.Sim;

// Multi-house auction metadata, unlock queries, lot counts, inspection pricing, and locked-house progress text.
public sealed partial class Simulation
{
    public bool IsAuctionHouseUnlocked(AuctionHouseKind house) =>
        house == AuctionHouseKind.Local || IsUnlocked(AuctionHouses.Profile(house).UnlockId);

    /// <summary>How many lots this house posts on each auction list.</summary>
    public int AuctionLotsFor(AuctionHouseKind house) => house switch
    {
        AuctionHouseKind.ScrapYard => Math.Clamp((int)Math.Ceiling(ParkingSpaces * 0.35), 6, 36),
        AuctionHouseKind.Repo => Math.Clamp((int)Math.Ceiling(ParkingSpaces * 0.35), 6, 36),
        AuctionHouseKind.Salvage => Math.Clamp((int)Math.Ceiling(ParkingSpaces * 0.30), 6, 30),
        _ => AuctionLotsPerWeek,
    };

    /// <summary>Pre-sale inspection cost (cash) for a given house, or 0 if inspections are not offered there.</summary>
    public long InspectionCostFor(AuctionHouseKind house)
    {
        var profile = AuctionHouses.Profile(house);
        return profile.AllowsInspection
            ? MarketGuide.RoundTo(Content.Balance.Auction.InspectionCost * profile.InspectionCostMultiplier, 5)
            : 0;
    }

    public AuctionHouseStatus GetAuctionHouseStatus(AuctionHouseKind house)
    {
        bool unlocked = IsAuctionHouseUnlocked(house);
        if (unlocked)
        {
            return new AuctionHouseStatus(house, true, "Open for bidding.", []);
        }

        bool hasShop = Unlocks.HasRepairShop(this);
        bool hasMechanic = Unlocks.HasMechanic(this);
        int sales = CarsRetailed;
        double rep = State.Reputation;

        return house switch
        {
            AuctionHouseKind.ScrapYard => new AuctionHouseStatus(
                house,
                false,
                "Build a Repair Shop and hire a mechanic — or handle your first customer comeback.",
                [
                    $"{(hasShop ? "✓" : "○")} Repair Shop built ({(hasShop ? 1 : 0)}/1)",
                    $"{(hasMechanic ? "✓" : "○")} Mechanic hired ({(hasMechanic ? 1 : 0)}/1)",
                    $"{(IsUnlocked(Unlocks.Comebacks) ? "✓" : "○")} Or handle 1 customer comeback",
                ]),
            AuctionHouseKind.Repo => new AuctionHouseStatus(
                house,
                false,
                $"Sell {Unlocks.RepoMinSales} retail cars and reach {Unlocks.RepoMinReputation:P0} reputation.",
                [
                    $"{(sales >= Unlocks.RepoMinSales ? "✓" : "○")} Retail cars sold ({sales}/{Unlocks.RepoMinSales})",
                    $"{(rep >= Unlocks.RepoMinReputation ? "✓" : "○")} Reputation ({rep:P0} / {Unlocks.RepoMinReputation:P0})",
                ]),
            AuctionHouseKind.Salvage => new AuctionHouseStatus(
                house,
                false,
                $"Build a Repair Shop, hire a mechanic, and sell {Unlocks.SalvageMinSales} retail cars.",
                [
                    $"{(hasShop ? "✓" : "○")} Repair Shop built ({(hasShop ? 1 : 0)}/1)",
                    $"{(hasMechanic ? "✓" : "○")} Mechanic hired ({(hasMechanic ? 1 : 0)}/1)",
                    $"{(sales >= Unlocks.SalvageMinSales ? "✓" : "○")} Retail cars sold ({sales}/{Unlocks.SalvageMinSales})",
                ]),
            _ => new AuctionHouseStatus(house, true, "Open for bidding.", []),
        };
    }
}
