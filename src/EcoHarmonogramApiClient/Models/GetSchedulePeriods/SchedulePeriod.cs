namespace EcoHarmonogramApiClient.Models.GetSchedulePeriods;

/// <summary>A schedule period, in practice one calendar year; ids change every year (docs/API-NOTES.md#getscheduleperiods).</summary>
public class SchedulePeriod
{
    public int Id { get; init; }
    /// <summary>First day, <c>yyyy-MM-dd</c>.</summary>
    public string StartDate { get; init; } = string.Empty;
    /// <summary>Last day, <c>yyyy-MM-dd</c>.</summary>
    public string EndDate { get; init; } = string.Empty;
    /// <summary>Last edit, <c>yyyy-MM-dd HH:mm:ss</c>: the newest wins among periods covering today.</summary>
    public string ChangeDate { get; init; } = string.Empty;
}
