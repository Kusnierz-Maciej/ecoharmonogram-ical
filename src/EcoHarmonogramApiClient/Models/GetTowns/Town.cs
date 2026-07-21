namespace EcoHarmonogramApiClient.Models.GetTowns;

public class Town
{
    public int Id { get; init; }
    public int CommunityId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public string Province { get; init; } = string.Empty;
    public string Icon { get; init; } = string.Empty;
    public string IsStrNmrReq { get; init; } = string.Empty;
    public int SchedulePeriodId { get; init; }
}
