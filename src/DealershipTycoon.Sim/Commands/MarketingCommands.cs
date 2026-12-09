using DealershipTycoon.Sim.City;

namespace DealershipTycoon.Sim.Commands;

/// <summary>Launches a local advertising or district flyer campaign to increase traffic and city mood.</summary>
public sealed record StartCampaignCommand(MarketingCampaignKind Kind, string TargetDistrictId = "") : ISimCommand
{
    public CommandResult Execute(Simulation sim) => CitySystem.StartCampaign(sim, Kind, TargetDistrictId);
}

/// <summary>Cancels an active marketing campaign so it no longer bills daily spend.</summary>
public sealed record CancelCampaignCommand(int CampaignId) : ISimCommand
{
    public CommandResult Execute(Simulation sim) => CitySystem.CancelCampaign(sim, CampaignId);
}
