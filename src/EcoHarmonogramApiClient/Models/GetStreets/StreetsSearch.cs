namespace EcoHarmonogramApiClient.Models.GetStreets;

public class StreetsSearch
{
    public string SchedulePeriodId { get; init; } = string.Empty;
    public string TownId { get; init; } = string.Empty;
    public string Number { get; init; } = string.Empty;
    public string StreetName { get; init; } = string.Empty;
    public string? ChoosedStreetIds { get; init; }
}
