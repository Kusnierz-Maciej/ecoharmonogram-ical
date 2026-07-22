using System.Net;
using EcoHarmonogramCalendar.Api.Tests.Fakes;

namespace EcoHarmonogramCalendar.Api.Tests;

/// <summary>
/// Verifies the <c>ApiKeyEndpointFilter</c> guarding the calendar endpoint.
/// </summary>
public class ApiKeyProtectionTests
{
    private const string ValidKey = "11111111-1111-1111-1111-111111111111";

    private static string CalendarUrl(string? apiKey) =>
        $"/calendar?apiKey={apiKey}&townName={SampleData.TownName}&streetName={SampleData.StreetName}&houseNumber={SampleData.HouseNumber}";

    [Test]
    public async Task Missing_apiKey_returns_401_when_keys_configured()
    {
        await using var factory = new CalendarApiFactory().WithApiKeys(ValidKey);
        SampleData.ConfigureHappyPath(factory.Api);
        var client = factory.CreateClient();

        var response = await client.GetAsync(
            $"/calendar?townName={SampleData.TownName}&streetName={SampleData.StreetName}&houseNumber={SampleData.HouseNumber}");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Wrong_apiKey_returns_401()
    {
        await using var factory = new CalendarApiFactory().WithApiKeys(ValidKey);
        SampleData.ConfigureHappyPath(factory.Api);
        var client = factory.CreateClient();

        var response = await client.GetAsync(CalendarUrl("22222222-2222-2222-2222-222222222222"));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Malformed_apiKey_returns_401()
    {
        await using var factory = new CalendarApiFactory().WithApiKeys(ValidKey);
        SampleData.ConfigureHappyPath(factory.Api);
        var client = factory.CreateClient();

        var response = await client.GetAsync(CalendarUrl("not-a-guid"));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Valid_apiKey_is_accepted()
    {
        await using var factory = new CalendarApiFactory().WithApiKeys(ValidKey);
        SampleData.ConfigureHappyPath(factory.Api);
        var client = factory.CreateClient();

        var response = await client.GetAsync(CalendarUrl(ValidKey));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task No_keys_configured_allows_open_access()
    {
        await using var factory = new CalendarApiFactory(); // no keys
        SampleData.ConfigureHappyPath(factory.Api);
        var client = factory.CreateClient();

        var response = await client.GetAsync(
            $"/calendar?townName={SampleData.TownName}&streetName={SampleData.StreetName}&houseNumber={SampleData.HouseNumber}");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }
}
