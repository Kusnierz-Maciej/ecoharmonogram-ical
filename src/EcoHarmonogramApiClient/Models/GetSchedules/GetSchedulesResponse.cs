namespace EcoHarmonogramApiClient.Models.GetSchedules;

/// <summary><c>getSchedules</c> (docs/API-NOTES.md#getschedules). For an unknown street id the lists are empty and <c>street</c>, <c>town</c>, <c>schedulePeriod</c> are absent (left at their defaults).</summary>
public class GetSchedulesResponse
{
    public List<Schedule> Schedules { get; init; } = [];
    public List<ScheduleDescription> ScheduleDescription { get; init; } = [];
    public ScheduleStreet Street { get; init; } = new();
    public ScheduleTown Town { get; init; } = new();
    public SchedulePeriodSummary SchedulePeriod { get; init; } = new();
    /// <summary>Schedule group code (e.g. "PL;ZM_2;S_3;B_5;W_6"). Not used.</summary>
    public string Name { get; init; } = string.Empty;
    /// <summary>Schedule group id (not the street id). Not used.</summary>
    public int Id { get; init; }
    public string GroupName { get; init; } = string.Empty;
    public SchedulesSearch Search { get; init; } = new();
    /// <summary>HTML notes from the municipality (translated with <c>lng</c>). Not used.</summary>
    public string Footer { get; init; } = string.Empty;
}
