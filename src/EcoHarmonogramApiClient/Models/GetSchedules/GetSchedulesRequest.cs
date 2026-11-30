using Refit;

namespace EcoHarmonogramApiClient.Models.GetSchedules;

/// <summary><c>getSchedules</c> parameters (docs/API-NOTES.md#getschedules).</summary>
public class GetSchedulesRequest
{
    [AliasAs("streetId")]
    public int StreetId { get; init; }

    [AliasAs("schedulePeriodId")]
    public int SchedulePeriodId { get; init; }
}
