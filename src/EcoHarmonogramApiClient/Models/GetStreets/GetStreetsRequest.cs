using Refit;

namespace EcoHarmonogramApiClient.Models.GetStreets;

/// <summary><c>getStreets</c> parameters (docs/API-NOTES.md#getstreets). A blank or unknown street name returns the town-wide list (<see cref="GetStreetsResponse.Type"/> 1).</summary>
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
