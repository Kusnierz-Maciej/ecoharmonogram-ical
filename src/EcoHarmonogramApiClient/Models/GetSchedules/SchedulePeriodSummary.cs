namespace EcoHarmonogramApiClient.Models.GetSchedules;

/// <summary>The period the schedule belongs to (dates as in <see cref="GetSchedulePeriods.SchedulePeriod"/>).</summary>
public class SchedulePeriodSummary
{
    public string StartDate { get; init; } = string.Empty;
    public string EndDate { get; init; } = string.Empty;
    public string ChangeDate { get; init; } = string.Empty;
}
