namespace EcoHarmonogramApiClient.Models.GetStreets;

public class StreetGroups
{
    public List<StreetGroup> Items { get; init; } = [];
    public string GroupId { get; init; } = string.Empty;
}
