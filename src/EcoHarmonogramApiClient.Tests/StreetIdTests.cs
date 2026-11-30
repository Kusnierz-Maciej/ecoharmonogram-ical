using System.Text.Json;
using EcoHarmonogramApiClient.Models.GetStreets;
using Refit;

namespace EcoHarmonogramApiClient.Tests;

/// <summary>
/// Offline: getStreets' <c>id</c> is one id, or a comma-separated list in the town-wide list it returns for a blank
/// or unknown street name (docs/API-NOTES.md, getStreets). Read with Refit's own JSON settings, as the client does.
/// </summary>
public class StreetIdTests
{
    private static readonly JsonSerializerOptions RefitJson = SystemTextJsonContentSerializer.GetDefaultJsonSerializerOptions();

    [Test]
    public async Task Single_id_fills_Id_and_Ids()
    {
        var street = JsonSerializer.Deserialize<Street>("""{"id":"32623808","name":"Rynek"}""", RefitJson)!;

        await Assert.That(street.Id).IsEqualTo(32623808);
        await Assert.That(street.Ids).IsEquivalentTo(new[] { 32623808 });
        await Assert.That(street.Name).IsEqualTo("Rynek");
    }

    [Test]
    public async Task Comma_separated_ids_are_read_and_Id_is_zero()
    {
        // Regression: Street.Id was an int, so a mistyped street name in a big town made the whole answer
        // unreadable (502) instead of "No street found".
        var response = JsonSerializer.Deserialize<GetStreetsResponse>(
            """{"streets":[{"id":"32503035,32503036,32503037","name":"1-go Maja"}],"type":1}""", RefitJson)!;

        await Assert.That(response.Type).IsEqualTo(1);
        await Assert.That(response.Streets[0].Id).IsEqualTo(0);
        await Assert.That(response.Streets[0].Ids).IsEquivalentTo(new[] { 32503035, 32503036, 32503037 });
    }

    [Test]
    public async Task Id_set_in_code_is_its_only_id() =>
        await Assert.That(new Street { Id = 7 }.Ids).IsEquivalentTo(new[] { 7 });
}
