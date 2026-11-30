namespace EcoHarmonogramApiClient.Models.GetSchedules;

/// <summary>The town the schedule belongs to. Not used.</summary>
public class ScheduleTown
{
    public string Name { get; init; } = string.Empty;
    public string District { get; init; } = string.Empty;
    public string Province { get; init; } = string.Empty;
}
