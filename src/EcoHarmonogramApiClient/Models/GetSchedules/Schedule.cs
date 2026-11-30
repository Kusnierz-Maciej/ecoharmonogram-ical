using System.Text.Json.Serialization;

namespace EcoHarmonogramApiClient.Models.GetSchedules;

/// <summary>One row: the days of one month on which one waste type is collected.</summary>
public class Schedule
{
    public int Id { get; init; }
    /// <summary>1–12.</summary>
    public int Month { get; init; }
    // Multiple days are semicolon-separated, e.g. "1;15;29"
    [JsonPropertyName("days")]
    public string DaysRaw { get; init; } = string.Empty;
    [JsonIgnore]
    public int[] Days => DaysRaw.Split(';', StringSplitOptions.RemoveEmptyEntries)
        .Select(day => int.Parse(day, System.Globalization.CultureInfo.InvariantCulture))
        .ToArray();
    public int Year { get; init; }
    /// <summary>Links to <see cref="ScheduleDescription.Id"/>.</summary>
    public int ScheduleDescriptionId { get; init; }
}
