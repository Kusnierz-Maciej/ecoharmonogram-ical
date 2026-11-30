namespace EcoHarmonogramApiClient.Models.GetStreets;

/// <summary>The search echoed back. Not used.</summary>
public class StreetsSearch
{
    public int SchedulePeriodId { get; init; }
    public int TownId { get; init; }
    public string Number { get; init; } = string.Empty;
    public string StreetName { get; init; } = string.Empty;
    public string? ChoosedStreetIds { get; init; }
}
