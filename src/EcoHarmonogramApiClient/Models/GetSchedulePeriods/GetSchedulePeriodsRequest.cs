using Refit;

namespace EcoHarmonogramApiClient.Models.GetSchedulePeriods;

/// <summary><c>getSchedulePeriods</c> parameters (docs/API-NOTES.md#getscheduleperiods).</summary>
public class GetSchedulePeriodsRequest
{
    [AliasAs("townId")]
    public int TownId { get; init; }
}
