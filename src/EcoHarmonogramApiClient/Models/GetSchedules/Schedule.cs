namespace EcoHarmonogramApiClient.Models.GetSchedules;

public class Schedule
{
    public string Id { get; init; } = string.Empty;
    public string Month { get; init; } = string.Empty;
    public string Days { get; init; } = string.Empty;
    public string Year { get; init; } = string.Empty;
    public string ScheduleDescriptionId { get; init; } = string.Empty;
}
