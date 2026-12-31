using System.Globalization;
using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetSchedules;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramIcal.Modules.Calendar;
using EcoHarmonogramIcal.Modules.Calendar.Queries.GetEcoHarmonogramQuery;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace EcoHarmonogramIcal.Tests;

/// <summary>
/// Unit tests for the calendar query <see cref="Handler"/> in isolation:
/// the upstream <see cref="IEcoHarmonogramApi"/> is mocked, the real validator is used,
/// and no HTTP pipeline or DI container is involved.
/// </summary>
public class HandlerTests
{
    private const string TownName = "Testowo";
    private const string StreetName = "Testowa";
    private const string HouseNumber = "1";
    private const int TownId = 100;
    private const int PeriodId = 200;
    private const int StreetId = 300;

    private static readonly int Year = DateTime.Now.Year;

    private readonly IEcoHarmonogramApi _api = Substitute.For<IEcoHarmonogramApi>();

    private Handler CreateHandler() =>
        new(NullLogger<Handler>.Instance, new RequestValidator(Options.Create(new CalendarSettings())), _api);

    private static Request ValidRequest(string? exclude = null) => new()
    {
        TownName = TownName,
        StreetName = StreetName,
        HouseNumber = HouseNumber,
        Exclude = exclude
    };

    private void ConfigureHappyPath()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = TownId, Name = TownName }] });

        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods =
                [
                    new SchedulePeriod
                    {
                        Id = PeriodId,
                        StartDate = $"{Year}-01-01",
                        EndDate = $"{Year}-12-31",
                        ChangeDate = $"{Year}-01-01 00:00:00"
                    }
                ]
            });

        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse { Streets = [new Street { Id = StreetId, Name = StreetName }] });

        _api.GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulesResponse
            {
                ScheduleDescription =
                [
                    new ScheduleDescription { Id = 1, Name = "BIO" },
                    new ScheduleDescription { Id = 2, Name = "ODPADY SEGREGOWANE" }
                ],
                Schedules =
                [
                    new Schedule { Id = 10, Year = Year, Month = 1, DaysRaw = "8;22", ScheduleDescriptionId = 1 },
                    new Schedule { Id = 11, Year = Year, Month = 1, DaysRaw = "16", ScheduleDescriptionId = 2 }
                ]
            });
    }

    [Test]
    public async Task Missing_required_fields_returns_ValidationFailed()
    {
        var result = await CreateHandler().Handle(new Request());

        var failed = await Assert.That(result).IsTypeOf<QueryResult.ValidationFailed>();
        await Assert.That(failed!.Errors).ContainsKey(nameof(Request.TownName));
        await Assert.That(failed.Errors).ContainsKey(nameof(Request.StreetName));
        await Assert.That(failed.Errors).ContainsKey(nameof(Request.HouseNumber));
    }

    [Test]
    [Arguments("line\nbreak")]
    [Arguments("tab\there")]
    public async Task Name_with_control_characters_fails_validation_before_any_upstream_call(string name)
    {
        var result = await CreateHandler().Handle(ValidRequest() with { Name = name });

        var failed = await Assert.That(result).IsTypeOf<QueryResult.ValidationFailed>();
        await Assert.That(failed!.Errors).ContainsKey(nameof(Request.Name));
        await Assert.That(_api.ReceivedCalls()).IsEmpty();
    }

    [Test]
    [Arguments(null, 101, false)] // default limit: 100
    [Arguments(null, 100, true)]
    [Arguments(10, 11, false)]
    [Arguments(10, 10, true)]
    public async Task Name_length_is_limited_by_Calendar_MaxNameLength(int? configured, int length, bool accepted)
    {
        ConfigureHappyPath();
        var settings = configured is { } max ? new CalendarSettings { MaxNameLength = max } : new CalendarSettings();
        var handler = new Handler(NullLogger<Handler>.Instance, new RequestValidator(Options.Create(settings)), _api);

        var result = await handler.Handle(ValidRequest() with { Name = new string('a', length) });

        if (accepted)
            await Assert.That(result).IsTypeOf<QueryResult.Success>();
        else
            await Assert.That((await Assert.That(result).IsTypeOf<QueryResult.ValidationFailed>())!.Errors)
                .ContainsKey(nameof(Request.Name));
    }

    [Test]
    public async Task No_matching_town_returns_NotFound()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse());

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No town found");
    }

    [Test]
    public async Task Multiple_matching_towns_returns_NotFound()
    {
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse
            {
                Towns = [new Town { Id = 1, Name = TownName }, new Town { Id = 2, Name = TownName }]
            });

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("Multiple towns");
    }

    [Test]
    public async Task No_active_schedule_period_returns_NotFound()
    {
        ConfigureHappyPath();
        // Period entirely in the past -> not active today.
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods =
                [
                    new SchedulePeriod
                    {
                        Id = PeriodId,
                        StartDate = "2000-01-01",
                        EndDate = "2000-12-31",
                        ChangeDate = "2000-01-01 00:00:00"
                    }
                ]
            });

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No active schedule period");
    }

    [Test]
    public async Task No_matching_street_returns_NotFound()
    {
        ConfigureHappyPath();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse());

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No street found");
    }

    [Test]
    public async Task Multiple_matching_streets_returns_NotFound()
    {
        ConfigureHappyPath();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Streets = [new Street { Id = 1, Name = StreetName }, new Street { Id = 2, Name = StreetName }]
            });
        // Different schedules per street: identical ones resolve without a choice (see the side tests).
        ScheduleForStreet(1, "8");
        ScheduleForStreet(2, "9");

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("Multiple streets");
    }

    [Test]
    public async Task Happy_path_returns_Success_with_expanded_ordered_entries()
    {
        ConfigureHappyPath();

        var result = await CreateHandler().Handle(ValidRequest());

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        // "8;22" -> 2 BIO, "16" -> 1 segregated = 3 entries.
        await Assert.That(success!.Entries.Count).IsEqualTo(3);
        // Ordered by date.
        await Assert.That(success.Entries.Select(e => e.Date).ToList())
            .IsEquivalentTo(new[]
            {
                new DateOnly(Year, 1, 8),
                new DateOnly(Year, 1, 16),
                new DateOnly(Year, 1, 22)
            });
        await Assert.That(success.Entries.First(e => e.Date.Day == 16).Title).IsEqualTo("ODPADY SEGREGOWANE");
    }

    [Test]
    public async Task Exclude_filters_named_types_case_insensitively()
    {
        ConfigureHappyPath();

        var result = await CreateHandler().Handle(ValidRequest(exclude: "bio"));

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        // BIO excluded (case-insensitively) -> only the single segregated entry remains.
        await Assert.That(success!.Entries.Count).IsEqualTo(1);
        await Assert.That(success.Entries.All(e => e.Title == "ODPADY SEGREGOWANE")).IsTrue();
    }

    [Test]
    public async Task Newest_active_period_is_chosen_when_multiple_overlap()
    {
        ConfigureHappyPath();
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods =
                [
                    new SchedulePeriod { Id = 1, StartDate = $"{Year}-01-01", EndDate = $"{Year}-12-31", ChangeDate = $"{Year}-01-01 00:00:00" },
                    new SchedulePeriod { Id = 2, StartDate = $"{Year}-01-01", EndDate = $"{Year}-12-31", ChangeDate = $"{Year}-06-01 00:00:00" }
                ]
            });

        await CreateHandler().Handle(ValidRequest());

        // Period id 2 has the newest ChangeDate, so streets must be queried with it.
        await _api.Received().GetStreetsAsync(
            Arg.Is<GetStreetsRequest>(r => r != null && r.SchedulePeriodId == 2),
            Arg.Any<CancellationToken>());
    }

    // ── Regressions from the 2026-11-30 probes (docs/API-NOTES.md) ────────────────────────────────────────────

    private sealed class FixedTime(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    [Test]
    public async Task Today_is_the_Polish_date_not_the_servers()
    {
        // 23:30 UTC on 31 Dec is already 1 Jan in Poland: the new year's period is the active one.
        ConfigureHappyPath();
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse
            {
                SchedulePeriods =
                [
                    new SchedulePeriod { Id = 1, StartDate = "2026-01-01", EndDate = "2026-12-31", ChangeDate = "2026-01-01 00:00:00" },
                    new SchedulePeriod { Id = 2, StartDate = "2027-01-01", EndDate = "2027-12-31", ChangeDate = "2026-11-01 00:00:00" }
                ]
            });
        var handler = new Handler(NullLogger<Handler>.Instance, new RequestValidator(Options.Create(new CalendarSettings())), _api,
            new FixedTime(new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero)));

        await handler.Handle(ValidRequest());

        await _api.Received().GetStreetsAsync(
            Arg.Is<GetStreetsRequest>(r => r != null && r.SchedulePeriodId == 2), Arg.Any<CancellationToken>());
    }

    /// <summary>Handles a valid request on the given Polish date (noon UTC), with these periods in the API.</summary>
    private async Task<QueryResult> HandleOnAsync(DateOnly today, params SchedulePeriod[] periods)
    {
        ConfigureHappyPath();
        _api.GetSchedulePeriodsAsync(Arg.Any<GetSchedulePeriodsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulePeriodsResponse { SchedulePeriods = [.. periods] });
        var handler = new Handler(NullLogger<Handler>.Instance, new RequestValidator(Options.Create(new CalendarSettings())), _api,
            new FixedTime(new DateTimeOffset(today, new TimeOnly(12, 0), TimeSpan.Zero)));
        return await handler.Handle(ValidRequest());
    }

    private static SchedulePeriod Period(int id, string start, string end, string changed = "2026-12-01 00:00:00") =>
        new() { Id = id, StartDate = start, EndDate = end, ChangeDate = changed };

    [Test]
    [Arguments("2026-12-31")] // as seen: 10 of 11 saved addresses had only their 2027 period on 31 December 2026
    [Arguments("2026-12-01")] // the furthest ahead allowed: 31 days
    public async Task A_period_starting_soon_is_used_when_none_covers_today(string today)
    {
        var result = await HandleOnAsync(DateOnly.ParseExact(today, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Period(2, "2027-01-01", "2027-12-31"));

        await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await _api.Received().GetStreetsAsync(
            Arg.Is<GetStreetsRequest>(r => r != null && r.SchedulePeriodId == 2), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task A_period_starting_later_than_the_limit_is_not_used()
    {
        // 30 November: 1 January is 32 days ahead.
        var result = await HandleOnAsync(new DateOnly(2026, 11, 30), Period(2, "2027-01-01", "2027-12-31"));

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No active schedule period");
    }

    [Test]
    public async Task The_period_covering_today_wins_over_a_newer_upcoming_one()
    {
        await HandleOnAsync(new DateOnly(2026, 12, 31),
            Period(1, "2026-01-01", "2026-12-31", changed: "2026-01-01 00:00:00"),
            Period(2, "2027-01-01", "2027-12-31", changed: "2026-12-30 00:00:00"));

        await _api.Received().GetStreetsAsync(
            Arg.Is<GetStreetsRequest>(r => r != null && r.SchedulePeriodId == 1), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task The_nearest_upcoming_period_is_used_then_the_newest()
    {
        await HandleOnAsync(new DateOnly(2026, 12, 31),
            Period(1, "2027-01-15", "2027-12-31", changed: "2026-12-30 00:00:00"),
            Period(2, "2027-01-01", "2027-12-31", changed: "2026-12-10 00:00:00"),
            Period(3, "2027-01-01", "2027-12-31", changed: "2026-12-20 00:00:00"));

        await _api.Received().GetStreetsAsync(
            Arg.Is<GetStreetsRequest>(r => r != null && r.SchedulePeriodId == 3), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Api_dates_parse_whatever_the_current_culture()
    {
        // DateOnly.Parse("2026-01-01") reads the year in the culture's calendar (ar-SA: Um Al-Qura) and fails;
        // the API's formats are fixed, so parsing must not depend on the server's culture.
        ConfigureHappyPath();
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("ar-SA");
        try
        {
            var result = await CreateHandler().Handle(ValidRequest());
            await Assert.That(result).IsTypeOf<QueryResult.Success>();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Test]
    public async Task Town_typed_without_diacritics_resolves_a_single_match()
    {
        // getTowns matches without diacritics ("Tarnowskie Gory" returns "Tarnowskie Góry"); so does the Handler.
        ConfigureHappyPath();
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = TownId, Name = "Tarnowskie Góry" }, new Town { Id = 9, Name = "Tarnowskie Góry Stare" }] });

        var result = await CreateHandler().Handle(ValidRequest() with { TownName = "tarnowskie gory" });

        await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await _api.Received().GetSchedulePeriodsAsync(
            Arg.Is<GetSchedulePeriodsRequest>(r => r != null && r.TownId == TownId), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Success_carries_the_official_town_and_street_spelling_not_the_typed_one()
    {
        ConfigureHappyPath();
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = TownId, Name = "Tarnowskie Góry" }] });
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse { Streets = [new Street { Id = StreetId, Name = "Żwirowa" }] });

        var result = await CreateHandler().Handle(ValidRequest() with { TownName = "tarnowskie gory", StreetName = "zwirowa" });

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await Assert.That(success!.TownName).IsEqualTo("Tarnowskie Góry");
        await Assert.That(success.StreetName).IsEqualTo("Żwirowa");
    }

    [Test]
    public async Task Street_without_a_name_keeps_the_typed_street_name()
    {
        // A village without named streets: getStreets ignores the street name, its entry may carry none.
        ConfigureHappyPath();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse { Streets = [new Street { Id = StreetId, Name = "" }] });

        var result = await CreateHandler().Handle(ValidRequest() with { StreetName = "Wiejska" });

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await Assert.That(success!.StreetName).IsEqualTo("Wiejska");
    }

    [Test]
    public async Task Exact_town_name_wins_over_a_diacritics_only_match()
    {
        ConfigureHappyPath();
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse { Towns = [new Town { Id = 7, Name = "Łask" }, new Town { Id = TownId, Name = "Lask" }] });

        await CreateHandler().Handle(ValidRequest() with { TownName = "Lask" });

        await _api.Received().GetSchedulePeriodsAsync(
            Arg.Is<GetSchedulePeriodsRequest>(r => r != null && r.TownId == TownId), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Ambiguous_town_message_names_the_districts()
    {
        // 578 town names occur more than once (Dąbrowa x18); say where, so the answer is actionable.
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse
            {
                Towns =
                [
                    new Town { Id = 1, Name = TownName, District = "Śrem", Province = "Wielkopolskie" },
                    new Town { Id = 2, Name = TownName, District = "Sieradz", Province = "Łódzkie" }
                ]
            });

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("Śrem, Wielkopolskie");
        await Assert.That(notFound.Message).Contains("Sieradz, Łódzkie");
        await Assert.That(notFound.Message).Contains("district= with one of: srem (Śrem, Wielkopolskie), sieradz (Sieradz, Łódzkie)");
    }

    [Test]
    public async Task Ambiguous_street_message_names_the_property_types()
    {
        // Villages often return the same street twice, split by "sides" (residents / businesses).
        ConfigureHappyPath();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Streets =
                [
                    new Street { Id = 1, Name = StreetName, Sides = "nieruchomości zamieszkałe" },
                    new Street { Id = 2, Name = StreetName, Sides = "firmy" }
                ]
            });
        ScheduleForStreet(1, "8");
        ScheduleForStreet(2, "9");

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("Multiple streets");
        await Assert.That(notFound.Message).Contains("nieruchomości zamieszkałe; firmy");
        await Assert.That(notFound.Message).Contains("side= with one of: nieruchomosci_zamieszkale, firmy");
    }

    [Test]
    public async Task Day_the_month_does_not_have_is_skipped_not_fatal()
    {
        ConfigureHappyPath();
        _api.GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulesResponse
            {
                ScheduleDescription = [new ScheduleDescription { Id = 1, Name = "BIO" }],
                Schedules = [new Schedule { Id = 10, Year = 2026, Month = 2, DaysRaw = "10;30", ScheduleDescriptionId = 1 }]
            });

        var result = await CreateHandler().Handle(ValidRequest());

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await Assert.That(success!.Entries.Select(e => e.Date)).IsEquivalentTo(new[] { new DateOnly(2026, 2, 10) });
    }

    // ── district, side, exclude keys (2026-11-30) ─────────────────────────────────────────────────────────────

    /// <summary>getSchedules for one street id answers one BIO row in January on the given days.</summary>
    private void ScheduleForStreet(int streetId, string days) =>
        _api.GetSchedulesAsync(Arg.Is<GetSchedulesRequest>(r => r != null && r.StreetId == streetId), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulesResponse
            {
                ScheduleDescription = [new ScheduleDescription { Id = 1, Name = "BIO" }],
                Schedules = [new Schedule { Id = streetId, Year = Year, Month = 1, DaysRaw = days, ScheduleDescriptionId = 1 }]
            });

    private void TwoTownsNamedTestowo(string secondDistrict = "Sieradz") =>
        _api.GetTownsAsync(Arg.Any<GetTownsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetTownsResponse
            {
                Towns =
                [
                    new Town { Id = 1, Name = TownName, District = "Śrem", Province = "Wielkopolskie" },
                    new Town { Id = TownId, Name = TownName, District = secondDistrict, Province = "Łódzkie" }
                ]
            });

    [Test]
    [Arguments("Sieradz")]
    [Arguments("sieradz")]
    [Arguments(" SIERADZ ")]
    public async Task District_picks_one_of_towns_sharing_a_name(string district)
    {
        ConfigureHappyPath();
        TwoTownsNamedTestowo();

        var result = await CreateHandler().Handle(ValidRequest() with { District = district });

        await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await _api.Received().GetSchedulePeriodsAsync(
            Arg.Is<GetSchedulePeriodsRequest>(r => r != null && r.TownId == TownId), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task District_ignores_polish_characters()
    {
        ConfigureHappyPath();
        TwoTownsNamedTestowo(secondDistrict: "Łódź");

        var result = await CreateHandler().Handle(ValidRequest() with { District = "lodz" });

        await Assert.That(result).IsTypeOf<QueryResult.Success>();
    }

    [Test]
    public async Task District_matching_no_town_returns_NotFound_listing_where_it_exists()
    {
        ConfigureHappyPath();
        TwoTownsNamedTestowo();

        var result = await CreateHandler().Handle(ValidRequest() with { District = "Kraków" });

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No town 'Testowo' in district 'Kraków'");
        await Assert.That(notFound.Message).Contains("srem (Śrem, Wielkopolskie)");
    }

    [Test]
    public async Task District_must_match_even_a_single_town()
    {
        // A district that doesn't fit means the user meant another town: don't silently answer for this one.
        ConfigureHappyPath();

        var result = await CreateHandler().Handle(ValidRequest() with { District = "Kraków" });

        await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
    }

    [Test]
    public async Task Towns_sharing_name_and_district_stay_an_error()
    {
        ConfigureHappyPath();
        TwoTownsNamedTestowo(secondDistrict: "Śrem");

        var result = await CreateHandler().Handle(ValidRequest() with { District = "Śrem" });

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("Multiple towns");
        await Assert.That(notFound.Message).Contains("share the district");
    }

    private void TwoPropertyTypes() =>
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Streets =
                [
                    new Street { Id = 1, Name = StreetName, Sides = "nieruchomości zamieszkałe" },
                    new Street { Id = 2, Name = StreetName, Sides = "firmy" }
                ]
            });

    [Test]
    public async Task Single_street_needs_no_side_and_ignores_one()
    {
        // The user's address has no choice in the app: a side passed anyway must not break the calendar.
        ConfigureHappyPath();

        var result = await CreateHandler().Handle(ValidRequest() with { Side = "firmy" });

        await Assert.That(result).IsTypeOf<QueryResult.Success>();
    }

    [Test]
    public async Task Property_types_with_the_same_schedule_need_no_side()
    {
        ConfigureHappyPath();
        TwoPropertyTypes();
        ScheduleForStreet(1, "8;22");
        ScheduleForStreet(2, "22;8");

        var result = await CreateHandler().Handle(ValidRequest());

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await Assert.That(success!.Entries.Count).IsEqualTo(2);
        // Both were compared; the first one's schedule is reused, not fetched again.
        await _api.Received(1).GetSchedulesAsync(Arg.Is<GetSchedulesRequest>(r => r != null && r.StreetId == 1), Arg.Any<CancellationToken>());
        await _api.Received(1).GetSchedulesAsync(Arg.Is<GetSchedulesRequest>(r => r != null && r.StreetId == 2), Arg.Any<CancellationToken>());
    }

    [Test]
    [Arguments("firmy", 2)]
    [Arguments("FIRMY", 2)]
    [Arguments("nieruchomosci zamieszkale", 1)]
    [Arguments("nieruchomości_zamieszkałe", 1)]
    public async Task Side_picks_the_property_type(string side, int expectedStreetId)
    {
        ConfigureHappyPath();
        TwoPropertyTypes();
        ScheduleForStreet(1, "8");
        ScheduleForStreet(2, "9");

        var result = await CreateHandler().Handle(ValidRequest() with { Side = side });

        await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await _api.Received(1).GetSchedulesAsync(
            Arg.Is<GetSchedulesRequest>(r => r != null && r.StreetId == expectedStreetId), Arg.Any<CancellationToken>());
        await _api.DidNotReceive().GetSchedulesAsync(
            Arg.Is<GetSchedulesRequest>(r => r != null && r.StreetId != expectedStreetId), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Side_matching_none_returns_NotFound_listing_the_choices()
    {
        ConfigureHappyPath();
        TwoPropertyTypes();

        var result = await CreateHandler().Handle(ValidRequest() with { Side = "bloki" });

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("side 'bloki' matches none");
        await Assert.That(notFound.Message).Contains("nieruchomosci_zamieszkale, firmy");
    }

    [Test]
    public async Task Too_many_street_entries_are_not_compared()
    {
        ConfigureHappyPath();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Streets = Enumerable.Range(1, Handler.MaxStreetsToCompare + 1)
                    .Select(i => new Street { Id = i, Name = StreetName, Sides = $"typ {i}" }).ToList()
            });

        var result = await CreateHandler().Handle(ValidRequest());

        await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await _api.DidNotReceiveWithAnyArgs().GetSchedulesAsync(default!, default);
    }

    [Test]
    [Arguments("odpady_segregowane")]
    [Arguments("Odpady Segregowane")]
    [Arguments("ODPADY-SEGREGOWANE")]
    public async Task Exclude_matches_the_whole_name_ignoring_case_and_punctuation(string exclude)
    {
        ConfigureHappyPath();

        var result = await CreateHandler().Handle(ValidRequest(exclude: exclude));

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await Assert.That(success!.Entries.All(e => e.Title == "BIO")).IsTrue();
        await Assert.That(success.Entries.Count).IsEqualTo(2);
    }

    [Test]
    public async Task Exclude_reaches_a_name_containing_a_comma()
    {
        // A real waste type (Odrowąż, 2026-11-30) is named "Wielkogabaryty, ZSEiE oraz odzież i tekstylia"; the
        // comma splits exclude= tokens, so it is written with "_" in place of the comma.
        ConfigureHappyPath();
        _api.GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulesResponse
            {
                ScheduleDescription =
                [
                    new ScheduleDescription { Id = 1, Name = "BIO" },
                    new ScheduleDescription { Id = 2, Name = "Wielkogabaryty, ZSEiE oraz odzież i tekstylia" }
                ],
                Schedules =
                [
                    new Schedule { Id = 10, Year = Year, Month = 1, DaysRaw = "8", ScheduleDescriptionId = 1 },
                    new Schedule { Id = 11, Year = Year, Month = 1, DaysRaw = "16", ScheduleDescriptionId = 2 }
                ]
            });

        var result = await CreateHandler().Handle(ValidRequest(exclude: "wielkogabaryty_zseie_oraz_odziez_i_tekstylia"));

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await Assert.That(success!.Entries.Select(e => e.Title)).IsEquivalentTo(new[] { "BIO" });
    }

    [Test]
    public async Task Unknown_street_name_is_not_found_not_the_whole_town()
    {
        // getStreets answers an unmatched name with type 1 and every street of the town (Dąbrowa near Śrem has no
        // street "Dąbrowa": 11 entries came back). That is "no such street", not 11 candidates.
        ConfigureHappyPath();
        _api.GetStreetsAsync(Arg.Any<GetStreetsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetStreetsResponse
            {
                Type = Handler.StreetNameNotFound,
                Streets = [new Street { Id = 1, Name = "Dębowa" }, new Street { Id = 2, Name = "Leśna" }]
            });

        var result = await CreateHandler().Handle(ValidRequest());

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("No street found");
        await _api.DidNotReceiveWithAnyArgs().GetSchedulesAsync(default!, default);
    }

    [Test]
    [Arguments("TERMIN PŁATNOŚCI", "termin_platnosci")]
    [Arguments("ząb ćma gęś łoś koń wóz źle żaba", "zab_cma_ges_los_kon_woz_zle_zaba")]
    [Arguments("ZĄB ĆMA GĘŚ ŁOŚ KOŃ WÓZ ŹLE ŻABA", "zab_cma_ges_los_kon_woz_zle_zaba")]
    [Arguments("Wielkogabaryty, ZSEiE oraz odzież i tekstylia", "wielkogabaryty_zseie_oraz_odziez_i_tekstylia")]
    [Arguments("termin  platnosci", "termin_platnosci")]
    [Arguments("TERMIN_PLATNOSCI", "termin_platnosci")]
    [Arguments(" Odpady - zmieszane ", "odpady_zmieszane")]
    public async Task NameKey_is_lower_case_ascii_with_underscores(string name, string key) =>
        // Regression (1.4.0 in production, globalization-invariant): every Polish letter folds, ł included.
        await Assert.That(NameKey.Of(name)).IsEqualTo(key);

    [Test]
    public async Task Exclude_termin_platnosci_drops_the_payment_deadline()
    {
        // The case that exposed the 1.4.0 regression: the name without Polish letters didn't match in production.
        ConfigureHappyPath();
        _api.GetSchedulesAsync(Arg.Any<GetSchedulesRequest>(), Arg.Any<CancellationToken>())
            .Returns(new GetSchedulesResponse
            {
                ScheduleDescription = [new ScheduleDescription { Id = 1, Name = "BIO" }, new ScheduleDescription { Id = 2, Name = "TERMIN PŁATNOŚCI" }],
                Schedules =
                [
                    new Schedule { Id = 10, Year = Year, Month = 1, DaysRaw = "8", ScheduleDescriptionId = 1 },
                    new Schedule { Id = 11, Year = Year, Month = 1, DaysRaw = "10", ScheduleDescriptionId = 2 }
                ]
            });

        var result = await CreateHandler().Handle(ValidRequest(exclude: "termin platnosci"));

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await Assert.That(success!.Entries.Select(e => e.Title)).IsEquivalentTo(new[] { "BIO" });
    }

    [Test]
    [Arguments("segregowane")]
    [Arguments("odpady")]
    public async Task Exclude_never_matches_part_of_a_name(string exclude)
    {
        // Whole names only (user decision 2026-11-30): a part could silently drop a collection day.
        ConfigureHappyPath();

        var result = await CreateHandler().Handle(ValidRequest(exclude: exclude));

        var success = await Assert.That(result).IsTypeOf<QueryResult.Success>();
        await Assert.That(success!.Entries.Count).IsEqualTo(3);
    }

    [Test]
    public async Task Side_never_matches_part_of_a_name()
    {
        ConfigureHappyPath();
        TwoPropertyTypes();

        var result = await CreateHandler().Handle(ValidRequest() with { Side = "zamieszkale" });

        var notFound = await Assert.That(result).IsTypeOf<QueryResult.NotFound>();
        await Assert.That(notFound!.Message).Contains("Use one of: nieruchomosci_zamieszkale, firmy");
    }
}
