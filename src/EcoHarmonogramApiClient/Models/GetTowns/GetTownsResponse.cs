namespace EcoHarmonogramApiClient.Models.GetTowns;

/// <summary><c>getTowns</c>: a fuzzy name search (substring, case- and diacritics-insensitive); empty list when nothing matches (docs/API-NOTES.md#gettowns).</summary>
public class GetTownsResponse
{
    public List<Town> Towns { get; init; } = [];
}
