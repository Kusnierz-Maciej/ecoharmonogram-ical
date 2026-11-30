using System.Text.Json;

namespace EcoHarmonogramApiClient.Tests.Live;

/// <summary>
/// Canary for the mobile app's own API (docs/APP-API.md), which we don't use: it is where a future migration would go
/// and the one the vendor maintains. Fails when it stops working the way APP-API.md describes; <see cref="LiveApi.Warn"/>s
/// when it serves a different schedule than api.php (a sign api.php is falling behind).
/// </summary>
[Category(LiveApi.Category)]
[NotInParallel(LiveApi.Serial)]
public class AppApiCanaryTests
{
    private const string BaseUrl = "https://apie.ecoharmonogram.pl/ecoapp/v1/app/v1";

    // Any value works; the app sends a random hex id. Required: without it the API answers 400.
    private const string ClientId = "0123456789abcdef";

    [Before(HookType.Class)]
    public static Task Preflight() => LiveApi.EnsureReachableAsync();

    [Test]
    public async Task App_api_finds_the_same_town_as_api_php()
    {
        var address = TestAddresses.Pick();
        var expected = await LiveApiContractTests.ExactTownAsync(address.Town);

        var data = await PostAsync("/towns", [("townName", address.Town)]);

        var ids = data.EnumerateArray().Select(t => t.GetProperty("id").GetString()).ToList();
        await Assert.That(ids).Contains(expected.Id.ToString());
    }

    [Test]
    public async Task App_api_schedule_matches_api_php()
    {
        var address = TestAddresses.Pick();
        var (town, period) = await LiveApiContractTests.TownAndPeriodAsync(address);
        var street = await LiveApiContractTests.SingleStreetAsync(address, town, period);
        var legacy = await LiveApi.Api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id });

        var data = await PostAsync("/schedule",
        [
            ("townId", town.Id.ToString()), ("schedulePeriodId", period.Id.ToString()), ("streetName", address.Street),
            ("streetId", street.Id.ToString()), ("number", address.Number), ("choosedStreetIds", ""),
        ]);

        var appNames = data.GetProperty("scheduleDescription").EnumerateArray()
            .ToDictionary(d => d.GetProperty("id").GetString()!, d => d.GetProperty("name").GetString()!);
        var app = data.GetProperty("schedules").EnumerateArray()
            .Select(s => $"{s.GetProperty("year").GetString()}-{s.GetProperty("month").GetString()}:{s.GetProperty("days").GetString()}:" +
                         appNames[s.GetProperty("scheduleDescription_id").GetString()!])
            .ToHashSet();
        var legacyNames = legacy.ScheduleDescription.ToDictionary(d => d.Id, d => d.Name);
        var old = legacy.Schedules.Select(s => $"{s.Year}-{s.Month}:{s.DaysRaw}:{legacyNames[s.ScheduleDescriptionId]}").ToHashSet();

        await Assert.That(app).IsNotEmpty();
        if (!app.SetEquals(old))
            LiveApi.Warn($"The app's API and api.php disagree on the schedule for {address}: " +
                         $"{app.Except(old).Count()} rows only in the app, {old.Except(app).Count()} only in api.php. " +
                         "api.php may be falling behind (docs/APP-API.md).");
    }

    /// <summary>POST form with the app's headers and required default; returns <c>data</c> after checking the envelope.</summary>
    private static async Task<JsonElement> PostAsync(string path, (string, string)[] form)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + path)
        {
            Content = new FormUrlEncodedContent(form.Append(("clientId", ClientId)).Append(("lng", "pl"))
                .Select(p => KeyValuePair.Create(p.Item1, p.Item2))),
        };
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        request.Headers.Add("Accept", "application/json");

        using var response = await LiveApi.RawHttp.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        await Assert.That((int)response.StatusCode).IsEqualTo(200).Because(body.Length > 300 ? body[..300] : body);

        using var doc = JsonDocument.Parse(body);
        await Assert.That(doc.RootElement.GetProperty("success").GetBoolean()).IsTrue();
        return doc.RootElement.GetProperty("data").Clone();
    }
}
