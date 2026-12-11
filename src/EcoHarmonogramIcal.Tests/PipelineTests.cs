using System.Diagnostics;
using System.Net;
using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetSchedules;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramIcal.Infrastructure;
using EcoHarmonogramIcal.Infrastructure.Logging;
using EcoHarmonogramIcal.Infrastructure.Telemetry;
using EcoHarmonogramIcal.Tests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Refit;

namespace EcoHarmonogramIcal.Tests;

/// <summary>
/// The whole HTTP pipeline in memory (real middleware, logging and endpoints) with ecoharmonogram.pl mocked:
/// the raw apiKey never reaches any log entry, health endpoints are public, upstream failures become 502, and the
/// request span carries the business tags.
/// </summary>
[NotInParallel(nameof(PipelineTests))] // one ActivityListener per process
public class PipelineTests
{
    private const string Key = "11111111-2222-3333-4444-555555555555";
    private const string Town = "Testowo";
    private const string Street = "Testowa";
    private static readonly int Year = DateTime.Now.Year;

    private readonly IEcoHarmonogramApi _api = Substitute.For<IEcoHarmonogramApi>();
    private readonly CapturingLoggerProvider _logs = new();

    private WebApplicationFactory<Program> CreateFactory() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Production");
            web.UseSetting("Security:ApiKeys:0", Key);
            web.ConfigureServices(services =>
            {
                services.RemoveAll<IEcoHarmonogramApi>();
                services.AddSingleton(_api);
                services.AddSingleton<ILoggerProvider>(_logs);
                // The factory adds its services after Program's, so wrap the capturing provider too (idempotent).
                services.DecorateLoggerProvidersWithApiKeyRedaction();
            });
        });

    private static string CalendarUrl(string town = Town, string? apiKey = Key, string? name = null) =>
        $"/calendar?{(apiKey is null ? "" : $"apiKey={apiKey}&")}townName={Uri.EscapeDataString(town)}&streetName={Street}&houseNumber=1" +
        (name is null ? "" : $"&name={Uri.EscapeDataString(name)}");

    /// <summary>The calendar's NAME and X-WR-CALNAME values, unfolded and unescaped (RFC 5545 text).</summary>
    private static async Task<(string Name, string WrCalName)> CalendarNames(HttpResponseMessage response)
    {
        var ical = (await response.Content.ReadAsStringAsync()).Replace("\r\n ", "").Replace("\r\n\t", "");
        var lines = ical.Split("\r\n");
        string Value(string property) => lines.Single(l => l.StartsWith(property + ":"))[(property.Length + 1)..]
            .Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\");
        return (Value("NAME"), Value("X-WR-CALNAME"));
    }

    private void ConfigureHappyPath()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = 1, Name = Town }] });
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods = [new SchedulePeriod { Id = 2, StartDate = $"{Year}-01-01", EndDate = $"{Year}-12-31", ChangeDate = $"{Year}-01-01 00:00:00" }],
            });
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse { Streets = [new Street { Id = 3, Name = Street }] });
        _api.GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulesResponse
            {
                ScheduleDescription = [new ScheduleDescription { Id = 1, Name = "BIO" }],
                Schedules = [new Schedule { Id = 10, Year = Year, Month = 1, DaysRaw = "8;22", ScheduleDescriptionId = 1 }],
            });
    }

    [Test]
    public async Task Raw_apiKey_never_reaches_a_log_entry_and_the_client_id_does()
    {
        ConfigureHappyPath();
        using var factory = CreateFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync(CalendarUrl());
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);

        var clientId = ApiKeyRedactor.ClientId(Key, 8);
        var logs = _logs.Logs.ToList();

        await Assert.That(logs.Where(l => l.AllText.Contains(Key))).IsEmpty();
        await Assert.That(logs.Any(l => l.Category == RedactingLogging.HostingCategory
                                        && l.Message.Contains($"apiKey={clientId}"))).IsTrue();
        await Assert.That(logs.Any(l => l.Message.StartsWith($"Calendar {Town} / {Street} 1: 2 entries, cache miss")
                                        && l.Scopes.Contains($"Client:{clientId}"))).IsTrue();
    }

    [Test]
    public async Task Without_name_the_calendar_is_named_after_the_address()
    {
        ConfigureHappyPath();
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(CalendarUrl());

        await Assert.That(await CalendarNames(response))
            .IsEqualTo(($"Harmonogram odpadów – {Street} 1, {Town}", $"Harmonogram odpadów – {Street} 1, {Town}"));
    }

    [Test]
    public async Task Default_name_and_location_use_the_official_spelling_not_the_typed_one()
    {
        ConfigureHappyPath();
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = 1, Name = "Tarnowskie Góry" }] });
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse { Streets = [new Street { Id = 3, Name = "Żwirowa" }] });
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(
            $"/calendar?apiKey={Key}&townName=Tarnowskie+Gory&streetName=zwirowa&houseNumber=4");

        await Assert.That((await CalendarNames(response)).Name).IsEqualTo("Harmonogram odpadów – Żwirowa 4, Tarnowskie Góry");
        var ical = (await response.Content.ReadAsStringAsync()).Replace("\r\n ", "");
        await Assert.That(ical).Contains("LOCATION:Żwirowa 4\\, Tarnowskie Góry\\, Poland");
    }

    [Test]
    public async Task Name_replaces_the_calendar_name_as_written()
    {
        ConfigureHappyPath();
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(CalendarUrl(name: "  Śmieci, bez BIO; dom  "));

        await Assert.That(await CalendarNames(response)).IsEqualTo(("Śmieci, bez BIO; dom", "Śmieci, bez BIO; dom"));
    }

    [Test]
    public async Task Each_name_gets_its_own_cache_entry_and_keeps_its_case()
    {
        ConfigureHappyPath();
        using var factory = CreateFactory();
        var client = factory.CreateClient();

        var names = new[] { "Bio", "bio", "Bio" };
        var received = new List<string>();
        foreach (var name in names)
            received.Add((await CalendarNames(await client.GetAsync(CalendarUrl(name: name)))).Name);
        var unnamed = (await CalendarNames(await client.GetAsync(CalendarUrl()))).Name;

        await Assert.That(received).IsEquivalentTo(names, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(unnamed).StartsWith("Harmonogram odpadów");
        // "Bio", "bio" and no name are three cache entries; the second "Bio" is a hit.
        await _api.Received(3).GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Name_limit_comes_from_configuration()
    {
        ConfigureHappyPath();
        using var factory = CreateFactory().WithWebHostBuilder(web => web.UseSetting("Calendar:MaxNameLength", "5"));
        var client = factory.CreateClient();

        await Assert.That((await client.GetAsync(CalendarUrl(name: "12345"))).StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That((await client.GetAsync(CalendarUrl(name: "123456"))).StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
    }

    [Test]
    public async Task Name_with_a_line_break_is_400() =>
        await Assert.That((await CreateFactory().CreateClient().GetAsync(CalendarUrl(name: "a\nb"))).StatusCode)
            .IsEqualTo(HttpStatusCode.BadRequest);

    [Test]
    public async Task Missing_apiKey_is_401() =>
        await Assert.That((await CreateFactory().CreateClient().GetAsync(CalendarUrl(apiKey: null))).StatusCode)
            .IsEqualTo(HttpStatusCode.Unauthorized);

    [Test]
    public async Task Alive_needs_no_key_and_calls_no_upstream()
    {
        using var factory = CreateFactory();
        var response = await factory.CreateClient().GetAsync(HealthEndpoints.AlivePath);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await _api.DidNotReceiveWithAnyArgs().GetTownsAsync(default!, default);
        await Assert.That(_logs.Logs.Where(l => l.Category == RedactingLogging.HostingCategory)).IsEmpty();
    }

    [Test]
    public async Task Health_reports_an_upstream_outage()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new HttpRequestException("down"));
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(HealthEndpoints.HealthPath);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.ServiceUnavailable);
    }

    [Test]
    public async Task Upstream_error_status_is_a_502_problem()
    {
        var upstream = await ApiException.Create(
            new HttpRequestMessage(HttpMethod.Get, "https://www.ecoharmonogram.pl/api/api.php?action=getTowns"),
            HttpMethod.Get, new HttpResponseMessage(HttpStatusCode.ServiceUnavailable), new RefitSettings());
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(upstream);
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(CalendarUrl());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
        await Assert.That(await response.Content.ReadAsStringAsync()).Contains("ecoharmonogram.pl answered 503");
    }

    [Test]
    public async Task Upstream_empty_response_is_a_502_problem_naming_the_action()
    {
        // api.php's only error signal is an empty 200 body (docs/API-NOTES.md, "Errors"); the client names it.
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(AsRefitThrowsIt(new EcoHarmonogramEmptyResponseException("getTowns")));
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(CalendarUrl());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
        await Assert.That(await response.Content.ReadAsStringAsync()).Contains("empty response to getTowns");
    }

    [Test]
    public async Task Upstream_network_failure_wrapped_by_refit_is_a_502_problem()
    {
        // Regression: Refit 13 wraps HttpRequestException in ApiRequestException (not an ApiException), which used to
        // fall through to a 500 with an error log.
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(AsRefitThrowsIt(new HttpRequestException("Name or service not known")));
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(CalendarUrl());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
        await Assert.That(await response.Content.ReadAsStringAsync()).Contains("could not be reached");
    }

    [Test]
    public async Task Upstream_timeout_after_retries_is_a_502_problem()
    {
        // The client's per-attempt timeout (Polly) throws TimeoutRejectedException, not TaskCanceledException, once
        // the retries are used up: still an upstream failure, not a 500.
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(AsRefitThrowsIt(new Polly.Timeout.TimeoutRejectedException("The operation didn't complete within the allowed timeout of '00:00:03'.")));
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(CalendarUrl());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
        await Assert.That(await response.Content.ReadAsStringAsync()).Contains("could not be reached");
    }

    /// <summary>What the real Refit client throws when the HTTP pipeline fails: the cause wrapped in ApiRequestException.</summary>
    private static ApiRequestException AsRefitThrowsIt(Exception cause) =>
        new(new HttpRequestMessage(HttpMethod.Get, "https://www.ecoharmonogram.pl/api/api.php?action=getTowns"),
            HttpMethod.Get, new RefitSettings(), cause);

    [Test]
    public async Task Upstream_unreadable_200_is_a_502_problem_not_answered_200()
    {
        // Refit reports a body it can't deserialize as an ApiException carrying the 200: that is a changed payload,
        // and "ecoharmonogram.pl answered 200 OK" would read like nonsense.
        // Built the way Refit builds it (the overload with a message, which accepts a 2xx response).
        var upstream = await ApiException.Create(
            "An error occured deserializing the response.",
            new HttpRequestMessage(HttpMethod.Get, "https://www.ecoharmonogram.pl/api/api.php?action=getTowns"),
            HttpMethod.Get, new HttpResponseMessage(HttpStatusCode.OK), new RefitSettings(),
            new System.Text.Json.JsonException("The input does not contain any JSON tokens."));
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(upstream);
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(CalendarUrl());

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
        var body = await response.Content.ReadAsStringAsync();
        await Assert.That(body).Contains("could not be read");
        await Assert.That(body).DoesNotContain("answered 200");
    }

    [Test]
    public async Task Request_span_carries_business_tags_and_outcomes()
    {
        ConfigureHappyPath();
        _api.GetTownsAsync(Arg.Is<GetTownsRequest>(r => r != null && r.TownName == "Nowhere"), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [] });

        var spans = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name is "Microsoft.AspNetCore" or EcoTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => { lock (spans) spans.Add(a); },
        };
        ActivitySource.AddActivityListener(listener);

        using var factory = CreateFactory();
        var client = factory.CreateClient();
        await client.GetAsync(CalendarUrl());
        await client.GetAsync(CalendarUrl(town: "Nowhere"));

        // TestServer can hand the response back before the request span stops: wait (briefly) for both.
        List<Activity> requests = [];
        for (var i = 0; i < 100 && requests.Count < 2; i++)
        {
            lock (spans) requests = spans.Where(s => s.Source.Name == "Microsoft.AspNetCore").ToList();
            if (requests.Count < 2) await Task.Delay(20);
        }
        var ok = requests.Single(s => (string?)s.GetTagItem(EcoTelemetry.Tags.Town) == Town);
        var notFound = requests.Single(s => (string?)s.GetTagItem(EcoTelemetry.Tags.Town) == "Nowhere");

        await Assert.That(ok.GetTagItem(EcoTelemetry.Tags.Outcome)).IsEqualTo(EcoTelemetry.Outcomes.Ok);
        await Assert.That(ok.GetTagItem(EcoTelemetry.Tags.Client)).IsEqualTo(ApiKeyRedactor.ClientId(Key, 8));
        await Assert.That(ok.GetTagItem(EcoTelemetry.Tags.ResultsCount)).IsEqualTo(2);
        await Assert.That(ok.GetTagItem(EcoTelemetry.Tags.Cache)).IsEqualTo("miss");
        await Assert.That(notFound.GetTagItem(EcoTelemetry.Tags.Outcome)).IsEqualTo(EcoTelemetry.Outcomes.TownNotFound);
        await Assert.That(notFound.Status).IsEqualTo(ActivityStatusCode.Error);

        string[] phases;
        lock (spans) phases = spans.Where(s => s.TraceId == ok.TraceId && s.Source.Name == EcoTelemetry.SourceName)
            .Select(s => s.OperationName).Order().ToArray();
        await Assert.That(phases).IsEquivalentTo(new[]
        {
            EcoTelemetry.Phases.BuildCalendar, EcoTelemetry.Phases.Period, EcoTelemetry.Phases.Schedules,
            EcoTelemetry.Phases.Street, EcoTelemetry.Phases.Town,
        });
    }
}
