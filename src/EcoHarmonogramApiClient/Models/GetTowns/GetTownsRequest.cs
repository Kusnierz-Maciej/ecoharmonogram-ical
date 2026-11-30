using Refit;

namespace EcoHarmonogramApiClient.Models.GetTowns;

/// <summary><c>getTowns</c> parameters (docs/API-NOTES.md#gettowns).</summary>
public class GetTownsRequest
{
    [AliasAs("townName")]
    public string TownName { get; init; } = string.Empty;
}
