using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetSchedules;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramCalendar.Api.Infrastructure.Logging;
using EcoHarmonogramCalendar.Api.Tests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using EcoHarmonogramCalendar.Api.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace EcoHarmonogramCalendar.Api.Tests;

/// <summary>
/// The URL builder's backend (<c>/lookup/*</c>) and page through the whole pipeline, ecoharmonogram.pl mocked: the key
/// gate (header or query, the calendar stays query-only), the answers' shapes, the cache, and that a lookup and the
/// calendar resolve an address the same way.
/// </summary>
[NotInParallel(nameof(PipelineTests))] // shares the process-wide logging/activity setup with PipelineTests
public class LookupTests
{
    private const string Key = "11111111-2222-3333-4444-555555555555";
    private const string OtherKey = "99999999-2222-3333-4444-555555555555";
    private const string Town = "Testowo";
    private const string Street = "Testowa";

    // 2026-03-10 noon in Poland: the schedule below has a past (March 2) and future (March 16, April 1) dates.
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 11, 0, 0, TimeSpan.Zero);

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
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FixedTime(Now));
                services.AddSingleton<ILoggerProvider>(_logs);
                services.DecorateLoggerProvidersWithApiKeyRedaction();
            });
        });

    private static HttpRequestMessage Get(string url, string? headerKey = Key)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (headerKey is not null)
            request.Headers.Add(ApiKeyRedactor.HeaderName, headerKey);
        return request;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    private void ConfigureAddress(params Street[] streets)
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = 1, Name = Town, District = "Gmina Testowa", Province = "ŚLĄSKIE" }] });
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods = [new SchedulePeriod { Id = 2, StartDate = "2026-01-01", EndDate = "2026-12-31", ChangeDate = "2026-01-01 00:00:00" }],
            });
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse { Type = 2, Streets = streets.Length > 0 ? [.. streets] : [new Street { Id = 3, Name = Street }] });
        _api.GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Schedule(call.Arg<GetSchedulesRequest>().StreetId));
    }

    /// <summary>BIO on March 2 and 16, "Papier, tektura" on April 1 (a comma in the name); street 5 also on March 30.</summary>
    private static GetSchedulesResponse Schedule(int streetId) => new()
    {
        ScheduleDescription = [new ScheduleDescription { Id = 1, Name = "BIO" }, new ScheduleDescription { Id = 2, Name = "Papier, tektura" }],
        Schedules =
        [
            new Schedule { Id = 10, Year = 2026, Month = 3, DaysRaw = streetId == 5 ? "2;16;30" : "2;16", ScheduleDescriptionId = 1 },
            new Schedule { Id = 11, Year = 2026, Month = 4, DaysRaw = "1", ScheduleDescriptionId = 2 },
        ],
    };

    // ── The key gate ────────────────────────────────────────────────────────────────────────────────────────

    [Test]
    [Arguments(null, null, HttpStatusCode.Unauthorized)]
    [Arguments(Key, null, HttpStatusCode.NoContent)]
    [Arguments(null, Key, HttpStatusCode.NoContent)]
    [Arguments(OtherKey, null, HttpStatusCode.Unauthorized)]
    [Arguments("not-a-guid", null, HttpStatusCode.Unauthorized)]
    public async Task Check_accepts_the_key_in_the_header_or_the_query(string? header, string? query, HttpStatusCode expected)
    {
        using var factory = CreateFactory();
        var url = "/lookup/check" + (query is null ? "" : $"?apiKey={query}");

        var response = await factory.CreateClient().SendAsync(Get(url, header));

        await Assert.That(response.StatusCode).IsEqualTo(expected);
        await _api.DidNotReceiveWithAnyArgs().GetTownsAsync(default!, default);
    }

    [Test]
    public async Task Without_configured_keys_check_lets_everyone_in()
    {
        // appsettings.json has no keys (local dev): the page must work there, as the calendar does.
        using var open = new WebApplicationFactory<Program>().WithWebHostBuilder(web => web.UseEnvironment("Production"));

        var response = await open.CreateClient().SendAsync(Get("/lookup/check", headerKey: null));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NoContent);
    }

    [Test]
    [Arguments("/lookup/towns?q=Testowo")]
    [Arguments("/lookup/streets?townName=Testowo")]
    [Arguments("/lookup/address?townName=Testowo&streetName=Testowa&houseNumber=1")]
    [Arguments("/calendar?townName=Testowo&streetName=Testowa&houseNumber=1")]
    public async Task Without_configured_keys_every_endpoint_answers_without_a_key(string url)
    {
        // No keys = no key requirement (the page then hides the key field and leaves apiKey= out of the URL).
        ConfigureAddress();
        using var open = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Production");
            web.ConfigureServices(services =>
            {
                services.RemoveAll<IEcoHarmonogramApi>();
                services.AddSingleton(_api);
            });
        });

        var response = await open.CreateClient().SendAsync(Get(url, headerKey: null));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
    }

    [Test]
    public async Task With_the_url_builder_disabled_page_and_lookups_are_gone_and_the_calendar_stays()
    {
        ConfigureAddress();
        using var factory = CreateFactory().WithWebHostBuilder(web => web.UseSetting("UrlBuilder:Enabled", "false"));
        var client = factory.CreateClient();

        await Assert.That((await client.GetAsync("/")).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That((await client.SendAsync(Get("/lookup/check"))).StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That((await client.GetAsync($"/calendar?apiKey={Key}&townName={Town}&streetName={Street}&houseNumber=1")).StatusCode)
            .IsEqualTo(HttpStatusCode.OK);
    }

    /// <summary>Every lookup, so one moved out of the protected group is caught.</summary>
    public static IEnumerable<string> LookupUrls() =>
    [
        "/lookup/check",
        "/lookup/towns?q=Testowo",
        "/lookup/streets?townName=Testowo",
        "/lookup/address?townName=Testowo&streetName=Testowa&houseNumber=1",
    ];

    [Test]
    [MethodDataSource(nameof(LookupUrls))]
    public async Task Every_lookup_without_a_valid_key_is_401_and_calls_nothing_upstream(string url)
    {
        ConfigureAddress();
        using var factory = CreateFactory();
        var client = factory.CreateClient();
        var separator = url.Contains('?') ? '&' : '?';

        var noKey = await client.SendAsync(Get(url, headerKey: null));
        var wrongHeader = await client.SendAsync(Get(url, headerKey: OtherKey));
        var wrongQuery = await client.SendAsync(Get($"{url}{separator}apiKey={OtherKey}", headerKey: null));

        await Assert.That(new[] { noKey.StatusCode, wrongHeader.StatusCode, wrongQuery.StatusCode })
            .IsEquivalentTo(new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized });
        await _api.DidNotReceiveWithAnyArgs().GetTownsAsync(default!, default);
        await _api.DidNotReceiveWithAnyArgs().GetSchedulePeriodsAsync(default!, default);
        await _api.DidNotReceiveWithAnyArgs().GetStreetsAsync(default!, default);
        await _api.DidNotReceiveWithAnyArgs().GetSchedulesAsync(default!, default);
    }

    [Test]
    public async Task Every_lookup_endpoint_is_in_the_protected_group_and_covered_by_the_key_tests()
    {
        // The key filter is attached to the /lookup group: an endpoint mapped elsewhere (or a new lookup the 401 test
        // above doesn't list) must fail here. The group's marker (HeaderAllowed) is only on endpoints of that group.
        using var factory = CreateFactory();
        factory.CreateClient(); // starts the host
        var lookups = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => (e.RoutePattern.RawText ?? "").TrimStart('/').StartsWith("lookup", StringComparison.OrdinalIgnoreCase))
            .ToList();

        await Assert.That(lookups.Where(e => !e.Metadata.Contains(ApiKeyEndpointFilter.HeaderAllowed)).Select(e => e.RoutePattern.RawText))
            .IsEmpty();
        await Assert.That(lookups.Select(e => "/" + e.RoutePattern.RawText!.TrimStart('/')).Order())
            .IsEquivalentTo(LookupUrls().Select(u => u.Split('?')[0]).Order(), TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    [Test]
    [MethodDataSource(nameof(LookupUrls))]
    public async Task Every_lookup_answers_with_a_valid_key(string url)
    {
        // The counterpart: the same URLs do work with the key, so the 401s above are the key's doing.
        ConfigureAddress();
        using var factory = CreateFactory();

        var response = await factory.CreateClient().SendAsync(Get(url));

        await Assert.That((int)response.StatusCode).IsBetween(200, 299);
    }

    [Test]
    [Arguments("/")]
    [Arguments("/index.html")]
    public async Task The_page_may_be_cached_a_day_by_browsers_and_cdns(string url)
    {
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync(url);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Headers.CacheControl?.ToString()).IsEqualTo("public, max-age=86400");
    }

    [Test]
    public async Task Lookup_answers_are_never_stored_whether_ok_unauthorized_or_failed()
    {
        // The key comes in a header a CDN's cache key ignores: any stored answer could reach callers without a key.
        ConfigureAddress();
        using var factory = CreateFactory();
        var client = factory.CreateClient();

        var ok = await client.SendAsync(Get($"/lookup/streets?townName={Town}"));
        var unauthorized = await client.SendAsync(Get($"/lookup/streets?townName={Town}", headerKey: OtherKey));
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>()).ThrowsAsync(new Refit.ApiRequestException(
            new HttpRequestMessage(HttpMethod.Get, "https://www.ecoharmonogram.pl/api/api.php?action=getTowns"),
            HttpMethod.Get, new Refit.RefitSettings(), new HttpRequestException("down")));
        var failed = await client.SendAsync(Get("/lookup/towns?q=Nieznane"));

        await Assert.That(new[] { ok.StatusCode, unauthorized.StatusCode, failed.StatusCode })
            .IsEquivalentTo(new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized, HttpStatusCode.BadGateway },
                TUnit.Assertions.Enums.CollectionOrdering.Matching);
        foreach (var response in new[] { ok, unauthorized, failed })
            await Assert.That(response.Headers.CacheControl?.ToString()).IsEqualTo("no-store, private");
    }

    [Test]
    public async Task The_calendar_does_not_take_the_key_from_the_header()
    {
        // Calendar URLs carry ?apiKey= (calendar apps can't send headers); the header is for the page's lookups only.
        ConfigureAddress();
        using var factory = CreateFactory();

        var response = await factory.CreateClient().SendAsync(
            Get($"/calendar?townName={Town}&streetName={Street}&houseNumber=1"));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task A_header_key_never_reaches_a_log_entry_and_the_client_id_does()
    {
        ConfigureAddress();
        using var factory = CreateFactory();

        var response = await factory.CreateClient().SendAsync(Get($"/lookup/streets?townName={Town}"));
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);

        var logs = _logs.Logs.ToList();
        await Assert.That(logs.Where(l => l.AllText.Contains(Key))).IsEmpty();
        await Assert.That(logs.Any(l => l.Scopes.Contains($"Client:{ApiKeyRedactor.ClientId(Key, 8)}"))).IsTrue();
    }

    [Test]
    public async Task The_page_is_served_at_the_root_without_a_key()
    {
        using var factory = CreateFactory();

        var response = await factory.CreateClient().GetAsync("/");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("text/html");
        await Assert.That(await response.Content.ReadAsStringAsync()).Contains("lookup/check");
    }

    // ── Towns ───────────────────────────────────────────────────────────────────────────────────────────────

    [Test]
    [Arguments("")]
    [Arguments("ab")]
    [Arguments("  ab  ")]
    public async Task Towns_need_at_least_three_characters_and_call_nothing_upstream(string q)
    {
        using var factory = CreateFactory();

        var response = await factory.CreateClient().SendAsync(Get($"/lookup/towns?q={Uri.EscapeDataString(q)}"));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await _api.DidNotReceiveWithAnyArgs().GetTownsAsync(default!, default);
    }

    [Test]
    public async Task Towns_rank_the_exact_name_first_and_mark_shared_names_with_their_district_key()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse
            {
                Towns =
                [
                    new Town { Id = 1, Name = "Nowa Dąbrowa", District = "Kłecko", Province = "WIELKOPOLSKIE" },
                    new Town { Id = 2, Name = "Dąbrowa", District = "Śrem", Province = "WIELKOPOLSKIE" },
                    new Town { Id = 3, Name = "Dąbrówka", District = "Wiązowna", Province = "MAZOWIECKIE" },
                    new Town { Id = 4, Name = "Dąbrowa", District = "Mszczonów", Province = "MAZOWIECKIE" },
                ],
            });
        using var factory = CreateFactory();

        var json = await Json(await factory.CreateClient().SendAsync(Get("/lookup/towns?q=dabrowa")));

        var towns = json.GetProperty("towns").EnumerateArray().ToList();
        string Describe(JsonElement t) => $"{t.GetProperty("name")}|{t.GetProperty("districtKey")}|{t.GetProperty("shared")}";
        await Assert.That(towns.Select(Describe)).IsEquivalentTo(new[]
        {
            "Dąbrowa|mszczonow|True", "Dąbrowa|srem|True", "Dąbrówka|wiazowna|False", "Nowa Dąbrowa|klecko|False",
        }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(json.GetProperty("more").GetBoolean()).IsFalse();
    }

    [Test]
    public async Task Towns_are_cached_regardless_of_case_and_polish_characters()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = 2, Name = "Dąbrowa", District = "Śrem" }] });
        using var factory = CreateFactory();
        var client = factory.CreateClient();

        foreach (var q in new[] { "Dąbrowa", "dabrowa", "DĄBROWA" })
            await Assert.That((await client.SendAsync(Get($"/lookup/towns?q={Uri.EscapeDataString(q)}"))).StatusCode)
                .IsEqualTo(HttpStatusCode.OK);

        await _api.Received(1).GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>());
    }

    // ── Streets ─────────────────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Streets_are_the_towns_distinct_names_from_a_blank_query_in_polish_order()
    {
        ConfigureAddress();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Type = 1,
                Streets =
                [
                    new Street { IdRaw = "5,6", Name = "Żwirowa" }, new Street { IdRaw = "7", Name = "Rynek" },
                    new Street { IdRaw = "8", Name = "Lipowa" }, new Street { IdRaw = "9", Name = "Lipowa" },
                ],
            });
        using var factory = CreateFactory();

        var json = await Json(await factory.CreateClient().SendAsync(Get($"/lookup/streets?townName={Town}")));

        await Assert.That(json.GetProperty("streets").EnumerateArray().Select(s => s.GetString()))
            .IsEquivalentTo(new[] { "Lipowa", "Rynek", "Żwirowa" }, TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(json.GetProperty("town").GetProperty("district").GetString()).IsEqualTo("Gmina Testowa");
        await _api.Received(1).GetStreetsAsync(
            Arg.Is<GetStreetsRequest>(r => r.StreetName == "" && r.Number == "" && r.SchedulePeriodId == 2), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Streets_of_an_unknown_town_fail_with_the_calendars_message()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>()).Returns(new GetTownsResponse());
        using var factory = CreateFactory();

        var response = await factory.CreateClient().SendAsync(Get("/lookup/streets?townName=Nowhere"));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That((await Json(response)).GetProperty("detail").GetString()).IsEqualTo("No town found with name 'Nowhere'.");
    }

    [Test]
    public async Task A_town_without_a_current_schedule_fails_with_a_reason_code_for_the_page()
    {
        // Warszawa (gm. Wronki), 2026-12-01: listed by getTowns, no schedule period at all. The page shows its own
        // Polish text for the code; the message stays the calendar's.
        ConfigureAddress();
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse());
        using var factory = CreateFactory();

        var response = await factory.CreateClient().SendAsync(Get($"/lookup/streets?townName={Town}"));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var problem = await Json(response);
        await Assert.That(problem.GetProperty("reason").GetString()).IsEqualTo("no_active_period");
        await Assert.That(problem.GetProperty("detail").GetString()).IsEqualTo("No active schedule period found for the current date.");
    }

    // ── Address ─────────────────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Address_lists_waste_types_with_their_exclude_key_and_next_date()
    {
        ConfigureAddress();
        using var factory = CreateFactory();

        var json = await Json(await factory.CreateClient().SendAsync(
            Get($"/lookup/address?townName={Town}&streetName=testowa&houseNumber=1")));

        await Assert.That(json.GetProperty("status").GetString()).IsEqualTo("ok");
        await Assert.That(json.GetProperty("street").GetString()).IsEqualTo(Street);
        var types = json.GetProperty("wasteTypes").EnumerateArray()
            .Select(w => $"{w.GetProperty("name")}|{w.GetProperty("key")}|{w.GetProperty("nextDate")}|{w.GetProperty("excluded")}");
        await Assert.That(types).IsEquivalentTo(new[] { "BIO|bio|2026-03-16|False", "Papier, tektura|papier_tektura|2026-04-01|False" },
            TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(json.GetProperty("unknownExcludes").GetArrayLength()).IsEqualTo(0);
        // The calendar's own default (official spelling: "testowa" was typed), shown under the page's name field.
        await Assert.That(json.GetProperty("defaultName").GetString()).IsEqualTo($"Harmonogram odpadów – {Street} 1, {Town}");
    }

    [Test]
    public async Task Address_marks_a_pasted_exclude_the_way_the_calendar_reads_it()
    {
        ConfigureAddress();
        using var factory = CreateFactory();

        var json = await Json(await factory.CreateClient().SendAsync(Get(
            $"/lookup/address?townName={Town}&streetName={Street}&houseNumber=1&exclude={Uri.EscapeDataString("PAPIER_TEKTURA, szkło")}")));

        var excluded = json.GetProperty("wasteTypes").EnumerateArray()
            .Where(w => w.GetProperty("excluded").GetBoolean()).Select(w => w.GetProperty("key").GetString());
        await Assert.That(excluded).IsEquivalentTo(new[] { "papier_tektura" });
        await Assert.That(json.GetProperty("unknownExcludes").EnumerateArray().Select(e => e.GetString()))
            .IsEquivalentTo(new[] { "szkło" });
    }

    [Test]
    public async Task Address_with_property_types_to_choose_returns_the_choices_then_resolves_with_side()
    {
        ConfigureAddress(
            new Street { Id = 4, Name = Street, Sides = "nieruchomości zamieszkałe" },
            new Street { Id = 5, Name = Street, Sides = "firmy", Numbers = "1-9" });
        using var factory = CreateFactory();
        var client = factory.CreateClient();

        var choice = await Json(await client.SendAsync(Get($"/lookup/address?townName={Town}&streetName={Street}&houseNumber=1")));
        var chosen = await Json(await client.SendAsync(Get($"/lookup/address?townName={Town}&streetName={Street}&houseNumber=1&side=firmy")));

        await Assert.That(choice.GetProperty("status").GetString()).IsEqualTo("sideRequired");
        await Assert.That(choice.GetProperty("sides").EnumerateArray().Select(s => $"{s.GetProperty("key")}|{s.GetProperty("description")}"))
            .IsEquivalentTo(new[] { "nieruchomosci_zamieszkale|nieruchomości zamieszkałe", "firmy|firmy, numbers 1-9" },
                TUnit.Assertions.Enums.CollectionOrdering.Matching);
        await Assert.That(chosen.GetProperty("status").GetString()).IsEqualTo("ok");
        await Assert.That(chosen.GetProperty("side").GetString()).IsEqualTo("firmy");
        await Assert.That(chosen.GetProperty("wasteTypes")[0].GetProperty("nextDate").GetString()).IsEqualTo("2026-03-16");
    }

    [Test]
    public async Task Address_and_calendar_fail_alike_on_an_unknown_street()
    {
        // One resolver for both: the page can never accept an address the calendar rejects.
        ConfigureAddress();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse { Type = 1, Streets = [new Street { IdRaw = "1,2", Name = "Inna" }] });
        using var factory = CreateFactory();
        var client = factory.CreateClient();

        var lookup = await client.SendAsync(Get($"/lookup/address?townName={Town}&streetName=Nieznana&houseNumber=1"));
        var calendar = await client.GetAsync($"/calendar?apiKey={Key}&townName={Town}&streetName=Nieznana&houseNumber=1");

        await Assert.That(lookup.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That(calendar.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        await Assert.That((await Json(lookup)).GetProperty("detail").GetString())
            .IsEqualTo((await Json(calendar)).GetProperty("detail").GetString());
    }

    [Test]
    public async Task Address_without_street_or_number_is_a_validation_problem()
    {
        using var factory = CreateFactory();

        var response = await factory.CreateClient().SendAsync(Get($"/lookup/address?townName={Town}"));

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadRequest);
        var errors = (await Json(response)).GetProperty("errors");
        await Assert.That(errors.TryGetProperty("streetName", out _) && errors.TryGetProperty("houseNumber", out _)).IsTrue();
    }

    [Test]
    public async Task Address_answers_are_cached_per_address_and_side()
    {
        ConfigureAddress();
        using var factory = CreateFactory();
        var client = factory.CreateClient();

        foreach (var exclude in new[] { "", "bio", "" })
            await client.SendAsync(Get($"/lookup/address?townName={Town}&streetName={Street}&houseNumber=1&exclude={exclude}"));

        // exclude only marks the answer: one resolution for all three.
        await _api.Received(1).GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>());
    }

    private sealed class FixedTime(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
