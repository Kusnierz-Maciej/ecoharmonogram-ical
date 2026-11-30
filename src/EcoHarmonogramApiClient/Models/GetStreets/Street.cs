using System.Globalization;
using System.Text.Json.Serialization;

namespace EcoHarmonogramApiClient.Models.GetStreets;

/// <summary>One street entry: a (street, house-number set, property type) combination (docs/API-NOTES.md#getstreets).</summary>
public class Street
{
    private readonly int[]? _ids;

    /// <summary>
    /// The street id. 0 when the API sent several (<see cref="Ids"/>): the town-wide list it returns for a blank or
    /// unknown street name (<see cref="GetStreetsResponse.Type"/> 1) has comma-separated ids, one entry per name.
    /// </summary>
    [JsonIgnore]
    public int Id { get; init; }

    /// <summary>Every id of this entry: one, or several in the town-wide list.</summary>
    [JsonIgnore]
    public int[] Ids => _ids ?? (Id > 0 ? [Id] : []);

    /// <summary>The <c>id</c> as sent: <c>"32623808"</c> or <c>"32503035,32503036,…"</c>.</summary>
    [JsonPropertyName("id")]
    public string IdRaw
    {
        get => _ids is null ? Id.ToString(CultureInfo.InvariantCulture) : string.Join(',', _ids);
        init
        {
            _ids = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(id => int.Parse(id, CultureInfo.InvariantCulture))
                .ToArray();
            Id = _ids.Length == 1 ? _ids[0] : 0;
        }
    }

    public string Name { get; init; } = string.Empty;
    public string Region { get; init; } = string.Empty;
    /// <summary>House numbers this entry covers; empty = the rest of the street.</summary>
    public string Numbers { get; init; } = string.Empty;
    public string NumberFrom { get; init; } = string.Empty;
    public string NumberTo { get; init; } = string.Empty;
    /// <summary>Property type, in the municipality's words ("Zabudowa jednorodzinna", "Bloki", "firmy"…).</summary>
    public string Sides { get; init; } = string.Empty;
    /// <summary>Group fields: never non-empty in our probes. Not used.</summary>
    public string G1 { get; init; } = string.Empty;
    public string G2 { get; init; } = string.Empty;
    public string G3 { get; init; } = string.Empty;
    public string G4 { get; init; } = string.Empty;
    public string G5 { get; init; } = string.Empty;
    public string TownName { get; init; } = string.Empty;
    public string TownDistrict { get; init; } = string.Empty;
    public string TownProvince { get; init; } = string.Empty;
}
