namespace EcoHarmonogramApiClient.Models.GetSchedules;

public class Schedule
{
    public int Id { get; init; }
    public string Month { get; init; } = string.Empty;
    public string Days { get; init; } = string.Empty;
    public string Year { get; init; } = string.Empty;
    public int ScheduleDescriptionId { get; init; }
}
