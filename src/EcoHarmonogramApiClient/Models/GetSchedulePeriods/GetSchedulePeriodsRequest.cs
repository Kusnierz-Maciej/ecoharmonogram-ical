using Refit;

namespace EcoHarmonogramApiClient.Models.GetSchedulePeriods;

public class GetSchedulePeriodsRequest
{
    [AliasAs("townId")]
    public int TownId { get; init; }
}
