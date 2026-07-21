using Refit;

namespace EcoHarmonogramApiClient.Models.GetSchedulePeriods;

public class GetSchedulePeriodsRequest
{
    [AliasAs("townId")]
    public string TownId { get; init; } = string.Empty;
}
