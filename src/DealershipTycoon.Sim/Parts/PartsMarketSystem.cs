using DealershipTycoon.Sim.Events;

namespace DealershipTycoon.Sim.Parts;

/// <summary>
/// Updates regional replacement-part category price indexes, shipping lead times, and temporary supply shocks.
/// </summary>
internal static class PartsMarketSystem
{
    public static void Initialize(Simulation sim)
    {
        var state = sim.State.PartsMarket;
        state.MutableCategories.Clear();
        state.MutableStockUnits.Clear();
        foreach (var def in sim.Content.PartCategories)
        {
            state.MutableCategories.Add(def.Id, new PartCategoryState(def.Id)
            {
                PriceIndex = 1.0,
                LeadDays = def.BaseLeadDays,
                NoiseState = 0.0,
                ActiveShockHeadline = null,
                ShockEndsDay = 0,
            });
            state.MutableStockUnits.Add(def.Id, 0);
        }
    }

    public static void TickDaily(Simulation sim)
    {
        if (sim.State.Rules.FreezeMarket)
        {
            return;
        }

        var state = sim.State.PartsMarket;
        var market = sim.State.Market;
        var rng = state.PartsRandom;

        foreach (var def in sim.Content.PartCategories)
        {
            if (!state.MutableCategories.ContainsKey(def.Id))
            {
                state.MutableCategories[def.Id] = new PartCategoryState(def.Id) { LeadDays = def.BaseLeadDays };
            }
        }

        // Expire completed regional shocks.
        foreach (var cat in state.MutableCategories.Values.OrderBy(c => c.CategoryId, StringComparer.Ordinal))
        {
            if (cat.ActiveShockHeadline is not null && sim.Today >= cat.ShockEndsDay)
            {
                string headline = cat.ActiveShockHeadline;
                cat.ActiveShockHeadline = null;
                cat.ShockEndsDay = 0;
                sim.Publish(new PartsShockEnded(sim.Clock.Tick, cat.CategoryId, headline));
            }
        }

        // Occasional 6-10 day regional supply shock (at most 2 active at once, never on day 0).
        int activeShocks = state.MutableCategories.Values.Count(c => c.ActiveShockHeadline is not null);
        if (sim.Today > 0 && activeShocks < 2 && rng.Chance(0.035))
        {
            var eligible = sim.Content.PartCategories
                .Where(d => d.ShockTemplates.Count > 0 && state.MutableCategories[d.Id].ActiveShockHeadline is null)
                .OrderBy(d => d.Id, StringComparer.Ordinal)
                .ToList();
            if (eligible.Count > 0)
            {
                var picked = eligible[rng.NextInt(eligible.Count)];
                string headline = picked.ShockTemplates[rng.NextInt(picked.ShockTemplates.Count)];
                var cat = state.MutableCategories[picked.Id];
                cat.ActiveShockHeadline = headline;
                cat.ShockEndsDay = sim.Today + rng.Range(6, 11);
                sim.Publish(new PartsShockStarted(sim.Clock.Tick, picked.Id, headline, cat.ShockEndsDay));
            }
        }

        foreach (var def in sim.Content.PartCategories.OrderBy(d => d.Id, StringComparer.Ordinal))
        {
            var cat = state.MutableCategories[def.Id];
            double oilPush = def.OilSensitivity * (market.GasPriceIndex - 1.0) * 0.25;
            double tariffPush = def.TariffSensitivity * (market.ImportTariffIndex - 1.0) * 0.35;
            double shockPush = cat.ActiveShockHeadline is not null ? 0.28 : 0.0;

            cat.NoiseState = Math.Clamp(cat.NoiseState * 0.85 + (rng.NextDouble() * 2.0 - 1.0) * 0.015, -0.06, 0.06);
            cat.PriceIndex = Math.Clamp(Math.Round((1.0 + oilPush + tariffPush + shockPush) * (1.0 + cat.NoiseState), 3), 0.75, 1.65);
            cat.LeadDays = cat.ActiveShockHeadline is not null ? def.BaseLeadDays + 2 : def.BaseLeadDays;
        }
    }
}
