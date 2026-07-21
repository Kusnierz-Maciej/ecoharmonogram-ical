namespace EcoHarmonogramApiClient.Models.GetTowns;

public class Town
{
    public string Id { get; init; } = string.Empty;
    public string CommunityId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public string Province { get; init; } = string.Empty;
    public string Icon { get; init; } = string.Empty;
    public string IsStrNmrReq { get; init; } = string.Empty;
    public int SchedulePeriodId { get; init; }
}
