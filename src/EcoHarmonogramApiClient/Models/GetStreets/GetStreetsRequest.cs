using Refit;

namespace EcoHarmonogramApiClient.Models.GetStreets;

public class GetStreetsRequest
{
    [AliasAs("townId")]
    public int TownId { get; init; }

    [AliasAs("schedulePeriodId")]
    public int SchedulePeriodId { get; init; }

    [AliasAs("streetName")]
    public string StreetName { get; init; } = string.Empty;

    [AliasAs("number")]
    public string Number { get; init; } = string.Empty;
}
