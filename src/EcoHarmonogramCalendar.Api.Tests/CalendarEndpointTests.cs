using System.Net;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramCalendar.Api.Tests.Fakes;
using NSubstitute;

namespace EcoHarmonogramCalendar.Api.Tests;

/// <summary>
/// Exercises the calendar endpoint's iCal generation and result mapping through the
/// full HTTP pipeline with a faked upstream API. All tests run with open access
/// (no configured keys) so they focus purely on calendar behavior.
/// </summary>
public class CalendarEndpointTests
{
    private static string Url(string? exclude = null) =>
        $"/calendar?townName={SampleData.TownName}&streetName={SampleData.StreetName}&houseNumber={SampleData.HouseNumber}"
        + (exclude is null ? "" : $"&exclude={Uri.EscapeDataString(exclude)}");

    private static CalendarApiFactory HappyPathFactory()
    {
        var factory = new CalendarApiFactory();
        SampleData.ConfigureHappyPath(factory.Api);
        return factory;
    }

    [Test]
    public async Task Returns_ical_content_type()
    {
        await using var factory = HappyPathFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync(Url());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentType!.ToString()).IsEqualTo("text/calendar; charset=utf-8");
    }

    [Test]
    public async Task Produces_valid_vcalendar_structure()
    {
        await using var factory = HappyPathFactory();
        var client = factory.CreateClient();

        var body = await client.GetStringAsync(Url());

        await Assert.That(body).StartsWith("BEGIN:VCALENDAR");
        await Assert.That(body.TrimEnd()).EndsWith("END:VCALENDAR");
        await Assert.That(body).Contains("VERSION:2.0");
        await Assert.That(body).Contains("BEGIN:VTIMEZONE");
        await Assert.That(body).Contains("TZID:Europe/Warsaw");
    }

    [Test]
    public async Task Includes_calendar_name_and_location()
    {
        await using var factory = HappyPathFactory();
        var client = factory.CreateClient();

        var body = await client.GetStringAsync(Url());

        await Assert.That(body).Contains("X-WR-CALNAME:");
        await Assert.That(body).Contains($"{SampleData.TownName}");
        // Location on events includes ", Poland"
        await Assert.That(body).Contains("Poland");
    }

    [Test]
    public async Task Expands_semicolon_days_into_separate_all_day_events()
    {
        await using var factory = HappyPathFactory();
        var client = factory.CreateClient();

        var body = await client.GetStringAsync(Url());
        var year = DateTime.Now.Year;

        // BIO had DaysRaw "8;22" -> two events; segregated "16" -> one; payment "10" -> one = 4 total.
        var eventCount = body.Split("BEGIN:VEVENT").Length - 1;
        await Assert.That(eventCount).IsEqualTo(4);

        // All-day events are date-only.
        await Assert.That(body).Contains($"DTSTART;VALUE=DATE:{year}0108");
        await Assert.That(body).Contains($"DTSTART;VALUE=DATE:{year}0122");
        // Exclusive end is the following day.
        await Assert.That(body).Contains($"DTEND;VALUE=DATE:{year}0109");
    }

    [Test]
    public async Task Exclude_filters_out_named_waste_types_case_insensitively()
    {
        await using var factory = HappyPathFactory();
        var client = factory.CreateClient();

        // Exclude BIO (2 events) and payment term -> only ODPADY SEGREGOWANE (1) remains.
        var body = await client.GetStringAsync(Url("bio,termin płatności"));

        var eventCount = body.Split("BEGIN:VEVENT").Length - 1;
        await Assert.That(eventCount).IsEqualTo(1);
        await Assert.That(body).DoesNotContain("SUMMARY:BIO");
        await Assert.That(body).Contains("SUMMARY:ODPADY SEGREGOWANE");
    }

    [Test]
    public async Task Missing_required_parameters_returns_validation_problem()
    {
        await using var factory = HappyPathFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/calendar?townName=&streetName=&houseNumber=");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        await Assert.That(body).Contains("TownName");
    }

    [Test]
    public async Task Unknown_town_returns_bad_request_problem()
    {
        await using var factory = new CalendarApiFactory();
        SampleData.ConfigureHappyPath(factory.Api);
        factory.Api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse()); // no towns
        var client = factory.CreateClient();

        var response = await client.GetAsync(Url());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        await Assert.That(body).Contains("No town found");
    }

    [Test]
    public async Task Multiple_matching_streets_returns_bad_request()
    {
        await using var factory = new CalendarApiFactory();
        SampleData.ConfigureHappyPath(factory.Api);
        factory.Api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Streets =
                [
                    new Street { Id = 1, Name = SampleData.StreetName },
                    new Street { Id = 2, Name = SampleData.StreetName }
                ]
            });
        var client = factory.CreateClient();

        var response = await client.GetAsync(Url());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        await Assert.That(body).Contains("Multiple streets");
    }

    [Test]
    public async Task Second_identical_request_is_served_from_cache()
    {
        await using var factory = HappyPathFactory();
        var client = factory.CreateClient();

        await client.GetAsync(Url());
        await client.GetAsync(Url());

        // First call hits upstream; second is served from cache, so the upstream
        // town lookup happens exactly once across the two identical requests.
        await factory.Api.Received(1).GetTownsAsync(
            Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>());
    }
}
