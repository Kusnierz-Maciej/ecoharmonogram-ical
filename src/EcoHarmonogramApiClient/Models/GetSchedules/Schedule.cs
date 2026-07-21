using System.Text.Json.Serialization;

namespace EcoHarmonogramApiClient.Models.GetSchedules;

public class Schedule
{
    public int Id { get; init; }
    public int Month { get; init; }
    // Multiple days are semicolon-separated, e.g. "1;15;29"
    [JsonPropertyName("days")]
    public string DaysRaw { get; init; } = string.Empty;
    [JsonIgnore]
    public int[] Days => DaysRaw.Split(';', StringSplitOptions.RemoveEmptyEntries)
        .Select(int.Parse)
        .ToArray();
    public int Year { get; init; }
    public int ScheduleDescriptionId { get; init; }
}
