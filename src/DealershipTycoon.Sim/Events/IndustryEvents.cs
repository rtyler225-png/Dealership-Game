namespace DealershipTycoon.Sim.Events;

public sealed record IndustryNoticePublished(long Tick, string Headline) : SimEvent(Tick);
