namespace EcoHarmonogramApiClient.Models.GetSchedules;

/// <summary>The street the schedule belongs to. Not used.</summary>
public class ScheduleStreet
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Region { get; init; } = string.Empty;
    public string Numbers { get; init; } = string.Empty;
    public string NumberFrom { get; init; } = string.Empty;
    public string NumberTo { get; init; } = string.Empty;
    public string Sides { get; init; } = string.Empty;
    public string Stamp { get; init; } = string.Empty;
}
