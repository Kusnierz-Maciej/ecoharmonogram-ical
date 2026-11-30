namespace EcoHarmonogramApiClient.Models.GetStreets;

/// <summary><c>getStreets</c> (docs/API-NOTES.md#getstreets). An unknown period gives an empty body, which the client raises as <see cref="EcoHarmonogramEmptyResponseException"/>.</summary>
public class GetStreetsResponse
{
    public List<Street> Streets { get; init; } = [];
    /// <summary>1: the street name was blank or matched nothing, so this is the town-wide list (one entry per name, comma-separated ids); 2: the name (and number) matched; 3: the number matched no entry's list, or the town has no named streets: entries without a number list.</summary>
    public int Type { get; init; }
    public StreetsSearch Search { get; init; } = new();
    public StreetGroups Groups { get; init; } = new();
}
