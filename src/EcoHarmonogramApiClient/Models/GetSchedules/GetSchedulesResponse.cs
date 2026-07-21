namespace EcoHarmonogramApiClient.Models.GetSchedules;

public class GetSchedulesResponse
{
    public List<Schedule> Schedules { get; init; } = [];
    public List<ScheduleDescription> ScheduleDescription { get; init; } = [];
    public ScheduleStreet Street { get; init; } = new();
    public ScheduleTown Town { get; init; } = new();
    public SchedulePeriodSummary SchedulePeriod { get; init; } = new();
    public string Name { get; init; } = string.Empty;
    public string Id { get; init; } = string.Empty;
    public string GroupName { get; init; } = string.Empty;
    public SchedulesSearch Search { get; init; } = new();
    public string Footer { get; init; } = string.Empty;
}
