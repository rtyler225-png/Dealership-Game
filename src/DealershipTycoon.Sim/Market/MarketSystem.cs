using DealershipTycoon.Sim.Content;
using DealershipTycoon.Sim.Core;
using DealershipTycoon.Sim.Events;

namespace DealershipTycoon.Sim.Market;

/// <summary>
/// Advances macro conditions along the 1985–1992 timeline, walks live wholesale segment indexes with
/// seasonal + random drift, lags retail indexes monthly, and snapshots printed book values on month starts.
/// </summary>
internal static class MarketSystem
{
    public static void Initialize(Simulation sim)
    {
        var market = sim.State.Market;
        var date = sim.Clock.CurrentDate;
        var (prime, gas, confidence, tariff) = SampleMacro(sim.Content, date.Year, date.Month);
        market.PrimeRate = prime;
        market.GasPriceIndex = gas;
        market.ConsumerConfidence = confidence;
        market.ImportTariffIndex = tariff;

        market.MutableSegments.Clear();
        foreach (var segDef in sim.Content.Segments)
        {
            var seg = new SegmentMarketState(segDef.Id)
            {
                WholesaleIndex = 1.0,
                RetailIndex = 1.0,
                PublishedBookIndex = 1.0,
                PreviousBookIndex = 1.0,
                NoiseState = 0.0,
                DriverSummary = "Steady spring opening",
            };
            seg.MutableMonthlyBookHistory.Add(1.0);
            market.MutableSegments.Add(segDef.Id, seg);
        }

        market.MutableNews.Clear();
        var opening = sim.Content.MacroTimeline.FirstOrDefault(k => k.Year == date.Year && k.Month == date.Month)
                      ?? sim.Content.MacroTimeline[0];
        if (!string.IsNullOrEmpty(opening.Headline))
        {
            market.MutableNews.Add(new MarketNewsItem(sim.Today, date.Year, date.Month, opening.Headline, opening.Summary, opening.Category));
        }
    }

    public static void TickDaily(Simulation sim)
    {
        if (sim.State.Rules.FreezeMarket)
        {
            return;
        }

        var market = sim.State.Market;
        var content = sim.Content;
        var date = sim.Clock.CurrentDate;
        bool isMonthStart = sim.Calendar.IsMonthStart(sim.Today) && sim.Today > 0;

        // Guarantee segments exist even if content added new segments.
        foreach (var segDef in content.Segments)
        {
            if (!market.MutableSegments.ContainsKey(segDef.Id))
            {
                var created = new SegmentMarketState(segDef.Id);
                created.MutableMonthlyBookHistory.Add(1.0);
                market.MutableSegments.Add(segDef.Id, created);
            }
        }

        var (prime, gas, confidence, tariff) = SampleMacro(content, date.Year, date.Month);
        market.PrimeRate = prime;
        market.GasPriceIndex = gas;
        market.ConsumerConfidence = confidence;
        market.ImportTariffIndex = tariff;

        double baselinePrime = Math.Max(0.01, content.Balance.Market.BaselinePrimeRate);
        double rateDelta = (prime - baselinePrime) / baselinePrime;
        int monthZero = Math.Clamp(date.Month - 1, 0, 11);
        var rng = market.MarketRandom;

        foreach (var segDef in content.Segments.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            var seg = market.MutableSegments[segDef.Id];
            double seasonalRaw = segDef.SeasonalWeights[monthZero];
            double seasonal = 1.0 + (seasonalRaw - 1.0) * 0.65;

            double gasPush = segDef.GasSensitivity * (gas - 1.0) * 0.28;
            double ratePush = segDef.RateSensitivity * rateDelta * 0.25;
            double tariffPush = segDef.TariffSensitivity * (tariff - 1.0) * 0.30;
            double confidencePush = (confidence - 1.0) * 0.35;

            double macroTarget = 1.0 + gasPush + ratePush + tariffPush + confidencePush;
            seg.NoiseState = Math.Clamp(seg.NoiseState * 0.88 + (rng.NextDouble() * 2.0 - 1.0) * 0.016, -0.07, 0.07);
            seg.WholesaleIndex = Math.Clamp(Math.Round(macroTarget * seasonal * (1.0 + seg.NoiseState), 4), 0.68, 1.38);
            seg.DriverSummary = DescribeDriver(segDef, gasPush, ratePush, tariffPush, seasonal, seg.WholesaleIndex);

            if (isMonthStart)
            {
                // Retail lags live wholesale so dealers can spot shifts at auction before the book catches up.
                seg.RetailIndex = Math.Clamp(Math.Round(seg.RetailIndex + (seg.WholesaleIndex - seg.RetailIndex) * 0.45, 4), 0.70, 1.35);
                seg.PreviousBookIndex = seg.PublishedBookIndex;
                seg.PublishedBookIndex = Math.Round(seg.RetailIndex, 3);
                seg.MutableMonthlyBookHistory.Add(seg.PublishedBookIndex);
                while (seg.MutableMonthlyBookHistory.Count > MarketState.MaxHistoryMonths)
                {
                    seg.MutableMonthlyBookHistory.RemoveAt(0);
                }
            }
        }

        if (isMonthStart)
        {
            var keyframe = content.MacroTimeline.FirstOrDefault(k => k.Year == date.Year && k.Month == date.Month);
            if (keyframe is not null && !string.IsNullOrEmpty(keyframe.Headline))
            {
                market.MutableNews.Insert(0, new MarketNewsItem(sim.Today, date.Year, date.Month, keyframe.Headline, keyframe.Summary, keyframe.Category));
                while (market.MutableNews.Count > MarketState.MaxNewsItems)
                {
                    market.MutableNews.RemoveAt(market.MutableNews.Count - 1);
                }

                sim.Publish(new MarketNewsPublished(sim.Clock.Tick, keyframe.Headline, keyframe.Summary, keyframe.Category));
            }

            sim.Publish(new MarketBookUpdated(sim.Clock.Tick, date.Year, date.Month));
        }
    }

    public static (double PrimeRate, double GasPriceIndex, double ConsumerConfidence, double ImportTariffIndex) SampleMacro(
        ContentDatabase content,
        int year,
        int month)
    {
        var keyframes = content.MacroTimeline;
        int targetMonths = year * 12 + month;
        if (targetMonths <= keyframes[0].Year * 12 + keyframes[0].Month)
        {
            var k = keyframes[0];
            return (k.PrimeRate, k.GasPriceIndex, k.ConsumerConfidence, k.ImportTariffIndex);
        }

        for (int i = 1; i < keyframes.Count; i++)
        {
            var prev = keyframes[i - 1];
            var next = keyframes[i];
            int prevM = prev.Year * 12 + prev.Month;
            int nextM = next.Year * 12 + next.Month;
            if (targetMonths <= nextM)
            {
                double t = nextM == prevM ? 1.0 : (targetMonths - prevM) / (double)(nextM - prevM);
                return (
                    Lerp(prev.PrimeRate, next.PrimeRate, t),
                    Lerp(prev.GasPriceIndex, next.GasPriceIndex, t),
                    Lerp(prev.ConsumerConfidence, next.ConsumerConfidence, t),
                    Lerp(prev.ImportTariffIndex, next.ImportTariffIndex, t));
            }
        }

        var last = keyframes[^1];
        return (last.PrimeRate, last.GasPriceIndex, last.ConsumerConfidence, last.ImportTariffIndex);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static string DescribeDriver(
        MarketSegmentDef def,
        double gasPush,
        double ratePush,
        double tariffPush,
        double seasonal,
        double index)
    {
        double seasonPush = seasonal - 1.0;
        var pushes = new (double Abs, double Val, string Pos, string Neg)[]
        {
            (Math.Abs(gasPush), gasPush, "Pump relief lifting demand", "High gas cooling buyers"),
            (Math.Abs(tariffPush), tariffPush, "Tight import supply lifting prices", "Eased import competition"),
            (Math.Abs(ratePush), ratePush, "Lower rates helping payments", "High prime pinching payments"),
            (Math.Abs(seasonPush), seasonPush, "Seasonal uptick", "Off-season softness"),
        };

        var top = pushes.OrderByDescending(p => p.Abs).First();
        if (top.Abs < 0.015)
        {
            return index switch
            {
                >= 1.03 => "Firm buyer appetite",
                <= 0.97 => "Soft showroom traffic",
                _ => "Balanced demand",
            };
        }

        return top.Val >= 0 ? top.Pos : top.Neg;
    }
}
