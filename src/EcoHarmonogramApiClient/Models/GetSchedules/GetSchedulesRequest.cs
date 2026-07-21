using Refit;

namespace EcoHarmonogramApiClient.Models.GetSchedules;

public class GetSchedulesRequest
{
    [AliasAs("streetId")]
    public int StreetId { get; init; }

    [AliasAs("schedulePeriodId")]
    public int SchedulePeriodId { get; init; }
}
