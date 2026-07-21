using Refit;

namespace EcoHarmonogramApiClient.Models.GetTowns;

public class GetTownsRequest
{
    [AliasAs("townName")]
    public string TownName { get; init; } = string.Empty;
}
