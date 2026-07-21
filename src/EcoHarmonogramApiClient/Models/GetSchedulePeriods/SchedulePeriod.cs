namespace EcoHarmonogramApiClient.Models.GetSchedulePeriods;

public class SchedulePeriod
{
    public int Id { get; init; }
    public string StartDate { get; init; } = string.Empty;
    public string EndDate { get; init; } = string.Empty;
    public string ChangeDate { get; init; } = string.Empty;
}
