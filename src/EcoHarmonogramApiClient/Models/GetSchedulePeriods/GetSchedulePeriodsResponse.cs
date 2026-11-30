namespace EcoHarmonogramApiClient.Models.GetSchedulePeriods;

/// <summary><c>getSchedulePeriods</c>; an unknown numeric town id gives an empty list (docs/API-NOTES.md#getscheduleperiods).</summary>
public class GetSchedulePeriodsResponse
{
    public List<SchedulePeriod> SchedulePeriods { get; init; } = [];
}
