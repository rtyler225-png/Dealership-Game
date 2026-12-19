using DealershipTycoon.Sim.Core;

namespace DealershipTycoon.Sim.Events;

/// <summary>Published at the start of each short month when the printed market guide books update.</summary>
public sealed record MarketBookUpdated(long Tick, int Year, int Month) : SimEvent(Tick);

/// <summary>Published when a historical macro event or news flash hits the ticker.</summary>
public sealed record MarketNewsPublished(long Tick, string Headline, string Summary, string Category) : SimEvent(Tick);

public sealed record PartsShockStarted(long Tick, string CategoryId, string Headline, int EndsDay) : SimEvent(Tick);
public sealed record PartsStockOrderPlaced(long Tick, long Units, int Categories, long Cost, bool Automatic = false) : SimEvent(Tick);

public sealed record PartsShockEnded(long Tick, string CategoryId, string Headline) : SimEvent(Tick);

public sealed record CarWaitingForParts(long Tick, int CarId, string PartName, int ReadyDay) : SimEvent(Tick);

public sealed record CarPartsArrived(long Tick, int CarId) : SimEvent(Tick);

public sealed record CarSubletStarted(long Tick, int CarId, string ShopType, int ReturnDay, long Cost) : SimEvent(Tick);

public sealed record CarSubletReturned(long Tick, int CarId, string ShopType, int PartsFixed, long OldPrice = 0, long NewPrice = 0) : SimEvent(Tick);
