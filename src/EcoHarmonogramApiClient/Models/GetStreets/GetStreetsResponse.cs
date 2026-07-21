namespace EcoHarmonogramApiClient.Models.GetStreets;

public class GetStreetsResponse
{
    public List<Street> Streets { get; init; } = [];
    public int Type { get; init; }
    public StreetsSearch Search { get; init; } = new();
    public StreetGroups Groups { get; init; } = new();
}
