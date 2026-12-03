using DealershipTycoon.Sim.Catalog;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;
using DealershipTycoon.Sim.Inventory;
using DealershipTycoon.Sim.Market;
using DealershipTycoon.Sim.Save;

namespace DealershipTycoon.Sim.Tests;

public class MarketTests
{
    [Fact]
    public void SimCalendar_handles_short_months_weekdays_and_semi_monthly_auctions()
    {
        var cal = new SimCalendar(new DateOnly(1985, 3, 4), daysPerMonth: 8);

        Assert.Equal(new GameDate(1985, 3, 1), cal.DateOf(0));
        Assert.Equal(DayOfWeek.Monday, cal.DayOfWeekOf(0));
        Assert.True(cal.IsMonthStart(0));
        Assert.True(cal.IsAuctionDay(0));

        // Day 4 -> Mar Day 5/8 (second auction of short month).
        Assert.Equal(new GameDate(1985, 3, 5), cal.DateOf(4));
        Assert.True(cal.IsAuctionDay(4));

        // Day 8 -> Apr 1985 Day 1/8 (7-day weekday keeps marching independently).
        Assert.Equal(new GameDate(1985, 4, 1), cal.DateOf(8));
        Assert.Equal(DayOfWeek.Tuesday, cal.DayOfWeekOf(8));
        Assert.True(cal.IsMonthStart(8));
        Assert.Equal(1, cal.MonthIndexOf(8));

        // 10 months later from Mar 1985 (month 0) -> Jan 1986 (month 10, day 80).
        Assert.Equal(new GameDate(1986, 1, 1), cal.DateOf(80));
    }

    [Fact]
    public void Segment_classification_depends_on_original_spec_and_stays_fixed_as_car_ages()
    {
        var sim = TestContent.NewGame(seed: 17);
        var spec = sim.State.Catalog.ModelYearSpecs.First(s => !string.IsNullOrEmpty(s.MarketSegmentId));
        Assert.Equal(18, sim.Content.Segments.Count);
        Assert.Equal(18, sim.Market.Segments.Count);

        var freshCar = new Car(1, spec.ModelId, spec.Year, 12_000, 88, "red", []) { ModelYearSpecId = spec.Id };
        var beatCar = new Car(2, spec.ModelId, spec.Year, 165_000, 32, "red", []) { ModelYearSpecId = spec.Id };

        Assert.Equal(spec.MarketSegmentId, sim.Guide.SegmentIdFor(freshCar));
        Assert.Equal(spec.MarketSegmentId, sim.Guide.SegmentIdFor(beatCar));
    }

    [Fact]
    public void MarketSystem_moves_wholesale_daily_lags_retail_monthly_and_snapshots_books()
    {
        var sim = TestContent.NewGame(seed: 42);
        var events = new List<SimEvent>();

        // Run past Mar->Apr->...->Oct 1985 so Oct 1985 timeline event fires as well.
        for (int d = 0; d < sim.Calendar.DaysPerMonth * 7 + 2; d++)
        {
            for (int t = 0; t < SimTime.TicksPerDay; t++)
            {
                sim.Tick();
                sim.DrainEvents(events);
            }
        }

        Assert.Contains(events, e => e is MarketBookUpdated);
        Assert.Contains(events, e => e is MarketNewsPublished);
        Assert.True(sim.Market.News.Count >= 2);
        Assert.True(sim.Market.ImportTariffIndex > 1.05);

        // At least one segment's wholesale index diverged from its printed book between monthly prints.
        Assert.Contains(sim.Market.Segments.Values, s => Math.Abs(s.WholesaleIndex - s.PublishedBookIndex) > 0.001);
    }

    [Fact]
    public void Fractional_age_depreciation_has_no_jan_one_cliff_and_orphan_decay_scales_with_years()
    {
        var sim = TestContent.NewGame(seed: 12);
        var spec = sim.State.Catalog.ModelYearSpecs.First(s => s.Year == 1982);
        var car = new Car(5, spec.ModelId, spec.Year, 40_000, 80, "white", []) { ModelYearSpecId = spec.Id };

        // Advance day before Jan 1, 1986 (Dec 1985, Day 8/8 = dayIndex 79).
        for (int i = 0; i < SimTime.TicksPerDay * 79; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        long decEndBook = sim.Guide.Retail(car);
        for (int i = 0; i < SimTime.TicksPerDay; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        long janStartBook = sim.Guide.Retail(car);
        double jumpPct = Math.Abs(decEndBook - janStartBook) / (double)Math.Max(1, decEndBook);
        Assert.True(jumpPct < 0.06, $"Expected smooth transition across Dec->Jan without a cliff (got {jumpPct:P2}).");

        // Orphan decay scales with years defunct.
        var freshOrphan = new Manufacturer("o1", "Old", "usa", "domestic", 1970, 1984, 0.5, 0.5, 0.4, 0.4, ["sedan"]);
        var staleOrphan = new Manufacturer("o2", "Ancient", "usa", "domestic", 1965, 1975, 0.5, 0.5, 0.4, 0.4, ["sedan"]);
        Assert.True(sim.Guide.OrphanDiscountFor(staleOrphan) > sim.Guide.OrphanDiscountFor(freshOrphan));
    }

    [Fact]
    public void AuctionWholesale_and_Wholesale_both_follow_live_wholesale_index_closing_arbitrage()
    {
        var sim = TestContent.NewGame(seed: 88);
        var spec = sim.State.Catalog.ModelYearSpecs.First(s => s.Year == 1983);
        var cleanCar = new Car(77, spec.ModelId, spec.Year, 28_000, 85, "blue", []) { ModelYearSpecId = spec.Id };
        string segId = sim.Guide.SegmentIdFor(cleanCar);

        // Simulate hot live wholesale (+18%) while printed book is still 1.00.
        sim.Market.MutableSegments[segId].WholesaleIndex = 1.18;
        sim.Market.MutableSegments[segId].PublishedBookIndex = 1.00;

        long tradeInStyleOffer = MarketGuide.RoundTo(sim.Guide.AuctionWholesale(cleanCar) * 0.90, 25);
        long immediateWholesale = sim.Guide.Wholesale(cleanCar);
        Assert.True(immediateWholesale >= tradeInStyleOffer);
        // Printed book was NOT left lower while Wholesale jumped alone — both AuctionWholesale and Wholesale track live wholesale.
        long baseWholesaleAtNeutral = MarketGuide.RoundTo(sim.Guide.AuctionWholesale(cleanCar) / 1.18, 25);
        Assert.True(sim.Guide.Wholesale(cleanCar) > baseWholesaleAtNeutral);
    }

    [Fact]
    public void Save_v6_rejects_v5_saves_and_persists_market_state_faithfully()
    {
        var sim = TestContent.NewGame(seed: 101);
        for (int i = 0; i < SimTime.TicksPerDay * 10; i++)
        {
            sim.Tick();
            sim.DrainEvents([]);
        }

        string json = SaveSerializer.Serialize(sim.CreateSave());
        var restored = Simulation.FromSave(TestContent.Database, SaveSerializer.Deserialize(json));
        Assert.Equal(sim.Market.PrimeRate, restored.Market.PrimeRate);
        Assert.Equal(sim.Market.News.Count, restored.Market.News.Count);
        Assert.Equal(sim.Market.Segments.Count, restored.Market.Segments.Count);

        string oldV5Json = json.Replace($"\"version\":{SaveData.CurrentVersion}", "\"version\":5", StringComparison.Ordinal);
        Assert.Throws<SaveLoadException>(() => SaveSerializer.Deserialize(oldV5Json));
    }
}
