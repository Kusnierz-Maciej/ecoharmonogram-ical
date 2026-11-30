namespace EcoHarmonogramApiClient.Models.GetTowns;

/// <summary>A town from <c>getTowns</c> (docs/API-NOTES.md#gettowns). Ids are JSON strings on the wire.</summary>
public class Town
{
    public int Id { get; init; }
    /// <summary>Municipality (gmina) id; several towns share one. Not used (logged).</summary>
    public int CommunityId { get; init; }
    public string Name { get; init; } = string.Empty;
    /// <summary>The gmina's name (not the powiat). Shown when a town name is ambiguous.</summary>
    public string District { get; init; } = string.Empty;
    /// <summary>Province, as the municipality spelled it (not normalised).</summary>
    public string Province { get; init; } = string.Empty;
    /// <summary>Municipality logo URL. Not used.</summary>
    public string Icon { get; init; } = string.Empty;
    /// <summary>"1" when a house number is required (presumably). Not used.</summary>
    public string IsStrNmrReq { get; init; } = string.Empty;
    /// <summary>Always 1 (a JSON number): not a period id. Not used.</summary>
    public int SchedulePeriodId { get; init; }
}
