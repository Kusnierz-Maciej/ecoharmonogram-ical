namespace EcoHarmonogramApiClient.Models.GetStreets;

/// <summary>Street groups for the old app's sub-schedule choice. Never non-empty in our probes; not used (docs/API-NOTES.md#getstreets).</summary>
public class StreetGroups
{
    public List<StreetGroup> Items { get; init; } = [];
    public string GroupId { get; init; } = string.Empty;
}
