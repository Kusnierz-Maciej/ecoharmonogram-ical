using Refit;

namespace EcoHarmonogramApiClient.Models.GetStreets;

public class GetStreetsRequest
{
    [AliasAs("townId")]
    public string TownId { get; init; } = string.Empty;

    [AliasAs("schedulePeriodId")]
    public string SchedulePeriodId { get; init; } = string.Empty;

    [AliasAs("streetName")]
    public string StreetName { get; init; } = string.Empty;

    [AliasAs("number")]
    public string Number { get; init; } = string.Empty;
}
