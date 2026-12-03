using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim.Events;

/// <summary>Published at the start of each short month when the printed market guide books update.</summary>
public sealed record MarketBookUpdated(long Tick, int Year, int Month) : SimEvent(Tick);

/// <summary>Published when a historical macro event or news flash hits the ticker.</summary>
public sealed record MarketNewsPublished(long Tick, string Headline, string Summary, string Category) : SimEvent(Tick);
