using Refit;

namespace EcoHarmonogramApiClient.Models.GetSchedules;

public class GetSchedulesRequest
{
    [AliasAs("streetId")]
    public string StreetId { get; init; } = string.Empty;

    [AliasAs("schedulePeriodId")]
    public string SchedulePeriodId { get; init; } = string.Empty;
}
