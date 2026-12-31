using System.Globalization;
using System.Net;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;

namespace EcoHarmonogramApiClient.Tests.Live;

/// <summary>
/// The api.php contract: every behaviour of ecoharmonogram.pl that our code relies on, one test each. Each test is a
/// row of "Contracts guarded by live tests" in docs/API-NOTES.md. A failure means the API changed: find out what
/// (sandbox: probe-actions, investigate-address), then change code, docs and the test on purpose. Don't edit a test
/// just to make it pass.
/// </summary>
[Category(LiveApi.Category)]
[NotInParallel(LiveApi.Serial)]
public class LiveApiContractTests
{
    // The formats the calendar Handler parses exactly (ApiDates in EcoHarmonogramIcal).
    private const string DateFormat = "yyyy-MM-dd";
    private const string DateTimeFormat = "yyyy-MM-dd HH:mm:ss";

    // AddressResolver.MaxDaysUntilPeriodStarts in EcoHarmonogramIcal (not referenced here): keep the same.
    private const int MaxDaysUntilPeriodStarts = 31;

    private static readonly IEcoHarmonogramApi Api = LiveApi.Api;

    [Before(HookType.Class)]
    public static Task Preflight() => LiveApi.EnsureReachableAsync();

    [Test]
    public async Task Api_is_reachable() => await LiveApi.EnsureReachableAsync();

    // ── Transport and errors ──────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Answers_are_200_text_html_with_a_utf8_bom()
    {
        // Why it matters: the client must cope with the BOM (System.Text.Json does) and EmptyResponseHandler treats
        // "BOM and nothing else" as empty. A proper JSON content type would be a change worth knowing about.
        using var response = await LiveApi.RawHttp.GetAsync(
            "https://www.ecoharmonogram.pl/api/api.php?action=getTowns&townName=" + Uri.EscapeDataString(TestAddresses.Pick().Town));
        var bytes = await response.Content.ReadAsByteArrayAsync();

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("text/html");
        await Assert.That(bytes.Take(3).ToArray()).IsEquivalentTo(new byte[] { 0xEF, 0xBB, 0xBF });
    }

    [Test]
    public async Task Errors_are_an_empty_200_body()
    {
        // The API's only error signal (unknown action, missing parameter, unknown period): 200 with just the BOM.
        using var response = await LiveApi.RawHttp.GetAsync(
            "https://www.ecoharmonogram.pl/api/api.php?action=getStreets&townId=4549&schedulePeriodId=999999999&streetName=x&number=1");
        var bytes = await response.Content.ReadAsByteArrayAsync();

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(EmptyResponseHandler.IsEmpty(bytes)).IsTrue();
    }

    [Test]
    public async Task Typed_client_names_an_empty_answer()
    {
        // Refit wraps the handler's exception in ApiRequestException; UnhandledExceptionHandler unwraps it.
        var exception = await Assert.ThrowsAsync<Refit.ApiRequestException>(() =>
            Api.GetStreetsAsync(new GetStreetsRequest { TownId = 4549, SchedulePeriodId = 999999999, StreetName = "x", Number = "1" }));

        var empty = await Assert.That(exception!.InnerException).IsTypeOf<EcoHarmonogramEmptyResponseException>();
        await Assert.That(empty!.Action).IsEqualTo("getStreets");
    }

    [Test]
    public async Task Unknown_numeric_town_id_returns_an_empty_period_list()
    {
        // Not an error: the Handler then answers "no active schedule period" instead of failing.
        var periods = await Api.GetSchedulePeriodsAsync(new GetSchedulePeriodsRequest { TownId = 999999999 });

        await Assert.That(periods.SchedulePeriods).IsEmpty();
    }

    // ── getTowns ──────────────────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task GetTowns_returns_the_town_by_its_exact_name()
    {
        var address = TestAddresses.Pick();

        var towns = (await Api.GetTownsAsync(new GetTownsRequest { TownName = address.Town })).Towns;
        var town = towns.Where(t => string.Equals(t.Name, address.Town, StringComparison.CurrentCultureIgnoreCase)).ToList();

        await Assert.That(town).HasSingleItem();
        await Assert.That(town[0].Id).IsGreaterThan(0);
        await Assert.That(town[0].District).IsNotEmpty();
        await Assert.That(town[0].Province).IsNotEmpty();
    }

    [Test]
    public async Task GetTowns_matches_regardless_of_case_and_diacritics()
    {
        // The Handler accepts a single diacritics-only match ("tarnowskie gory"): the API must return it.
        var address = TestAddresses.All[0]; // Tarnowskie Góry: has diacritics
        var expected = await ExactTownAsync(address.Town);

        var towns = (await Api.GetTownsAsync(new GetTownsRequest { TownName = "tarnowskie gory" })).Towns;

        await Assert.That(towns.Select(t => t.Id)).Contains(expected.Id);
    }

    [Test]
    public async Task GetTowns_unknown_name_returns_an_empty_list_not_an_error()
    {
        var towns = await Api.GetTownsAsync(new GetTownsRequest { TownName = "Xyzzyqwerty" });

        await Assert.That(towns.Towns).IsEmpty();
    }

    // ── getSchedulePeriods ────────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Schedule_periods_use_iso_dates_and_one_covers_today_or_starts_soon()
    {
        var address = TestAddresses.Pick();
        var town = await ExactTownAsync(address.Town);

        var periods = (await Api.GetSchedulePeriodsAsync(new GetSchedulePeriodsRequest { TownId = town.Id })).SchedulePeriods;

        await Assert.That(periods).IsNotEmpty();
        foreach (var p in periods)
        {
            await Assert.That(DateOnly.TryParseExact(p.StartDate, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)).IsTrue();
            await Assert.That(DateOnly.TryParseExact(p.EndDate, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)).IsTrue();
            await Assert.That(DateTime.TryParseExact(p.ChangeDate, DateTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)).IsTrue();
        }

        // Usually one covers today; around New Year the next one can replace it days early (31 December 2026).
        await Assert.That(UsablePeriod(periods)).IsNotNull();
    }

    // ── getStreets ────────────────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Street_name_and_house_number_resolve_to_exactly_one_street()
    {
        var address = TestAddresses.Pick();
        var (town, period) = await TownAndPeriodAsync(address);

        var streets = (await Api.GetStreetsAsync(new GetStreetsRequest
            { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = address.Street, Number = address.Number })).Streets;

        await Assert.That(streets).HasSingleItem();
        await Assert.That(streets[0].Id).IsGreaterThan(0);
        await Assert.That(streets[0].Name).IsEqualTo(address.Street).IgnoringCase();
    }

    [Test]
    public async Task Names_typed_without_diacritics_come_back_spelled_officially()
    {
        // The calendar's default name and location use the names the API gives back, not the typed ones: typed as
        // "odrowaz" / "zary", they must come back as "Odrowąż" / "Żary".
        var address = TestAddresses.All.Single(a => a.Town == "Odrowąż"); // Odrowąż, Żary: diacritics in both
        var (town, period) = await TownAndPeriodAsync(address);

        var towns = (await Api.GetTownsAsync(new GetTownsRequest { TownName = "odrowaz" })).Towns;
        var streets = (await Api.GetStreetsAsync(new GetStreetsRequest
            { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = "zary", Number = address.Number })).Streets;

        await Assert.That(towns.Single(t => t.Id == town.Id).Name).IsEqualTo(address.Town);
        await Assert.That(streets).HasSingleItem();
        await Assert.That(streets[0].Name).IsEqualTo(address.Street);
    }

    [Test]
    public async Task Unknown_street_name_returns_type_1_with_the_town_wide_list()
    {
        // The Handler reads type 1 as "no such street"; the list's comma-separated ids must still deserialize.
        var address = TestAddresses.All[0]; // Tarnowskie Góry: a town with named streets
        var (town, period) = await TownAndPeriodAsync(address);

        var response = await Api.GetStreetsAsync(new GetStreetsRequest
            { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = "Xyzzyqwerty", Number = "1" });

        await Assert.That(response.Type).IsEqualTo(1);
        await Assert.That(response.Streets).IsNotEmpty();
        await Assert.That(response.Streets.Any(s => s.Ids.Length > 1)).IsTrue();
    }

    [Test]
    public async Task Blank_street_name_lists_the_towns_street_names()
    {
        // The URL builder's street picker (/lookup/streets) is the distinct names of this answer: type 1 with one
        // entry per street in a town, type 2 with the real entries in a village without named streets (Koplin,
        // 2026-12-01). Either way the saved address's street must be among the names, and no name is blank.
        foreach (var address in new[] { TestAddresses.All[0], TestAddresses.Pick(), new TestAddress("Koplin", "Koplin", "1") })
        {
            var (town, period) = await TownAndPeriodAsync(address);

            var streets = (await Api.GetStreetsAsync(new GetStreetsRequest
                { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = "", Number = "" })).Streets;

            await Assert.That(streets.All(s => !string.IsNullOrWhiteSpace(s.Name))).IsTrue().Because(address.ToString());
            await Assert.That(streets.Select(s => s.Name)).Contains(address.Street).Because(address.ToString());
        }
    }

    [Test]
    public async Task Property_types_come_back_as_separate_entries_with_their_sides()
    {
        // side= and the schedule comparison rely on it. Koplin (Choszczno), 2026-11-30: "nieruchomości
        // zamieszkałe" and "firmy", with slightly different schedules.
        var (town, period) = await TownAndPeriodAsync(new TestAddress("Koplin", "Koplin", "1"));

        var streets = (await Api.GetStreetsAsync(new GetStreetsRequest
            { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = "Koplin", Number = "1" })).Streets;

        await Assert.That(streets.Count).IsGreaterThan(1);
        await Assert.That(streets.Select(s => s.Sides).Distinct().Count()).IsEqualTo(streets.Count);
        await Assert.That(streets.All(s => s.Id > 0)).IsTrue();
    }

    [Test]
    public async Task Towns_sharing_a_name_come_back_with_their_districts()
    {
        // district= relies on it: Dąbrowa existed 18 times on 2026-11-30.
        var towns = (await Api.GetTownsAsync(new GetTownsRequest { TownName = "Dąbrowa" })).Towns
            .Where(t => t.Name == "Dąbrowa").ToList();

        await Assert.That(towns.Count).IsGreaterThan(1);
        await Assert.That(towns.All(t => !string.IsNullOrWhiteSpace(t.District))).IsTrue();
        await Assert.That(towns.Select(t => t.District).Distinct().Count()).IsGreaterThan(1);
    }

    // ── getSchedules ──────────────────────────────────────────────────────────────────────────────────────────

    [Test]
    public async Task Schedule_rows_reference_described_types_and_valid_days_within_the_period()
    {
        var address = TestAddresses.Pick();
        var (town, period) = await TownAndPeriodAsync(address);
        var street = await SingleStreetAsync(address, town, period);

        var schedule = await Api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id });

        await Assert.That(schedule.Schedules).IsNotEmpty();
        await Assert.That(schedule.ScheduleDescription).IsNotEmpty();
        await Assert.That(schedule.ScheduleDescription.All(d => !string.IsNullOrWhiteSpace(d.Name))).IsTrue();

        var described = schedule.ScheduleDescription.Select(d => d.Id).ToHashSet();
        var undescribed = schedule.Schedules.Where(s => !described.Contains(s.ScheduleDescriptionId)).ToList();
        await Assert.That(undescribed).IsEmpty();

        var (start, end) = (Date(period.StartDate), Date(period.EndDate));
        foreach (var row in schedule.Schedules)
        {
            await Assert.That(row.DaysRaw).Matches(@"^\d{1,2}(;\d{1,2})*$");
            foreach (var day in row.Days)
            {
                await Assert.That(day).IsBetween(1, DateTime.DaysInMonth(row.Year, row.Month));
                var date = new DateOnly(row.Year, row.Month, day);
                await Assert.That(date >= start && date <= end).IsTrue();
            }
        }
    }

    [Test]
    public async Task Schedule_period_given_back_matches_the_one_asked_for()
    {
        var address = TestAddresses.Pick();
        var (town, period) = await TownAndPeriodAsync(address);
        var street = await SingleStreetAsync(address, town, period);

        var schedule = await Api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id });

        await Assert.That(schedule.SchedulePeriod.StartDate).IsEqualTo(period.StartDate);
        await Assert.That(schedule.SchedulePeriod.EndDate).IsEqualTo(period.EndDate);
    }

    // ── The whole flow, as the calendar endpoint does it ──────────────────────────────────────────────────────

    [Test]
    public async Task Calendar_flow_yields_dated_entries_for_a_saved_address()
    {
        var address = TestAddresses.Pick();
        var (town, period) = await TownAndPeriodAsync(address);
        var street = await SingleStreetAsync(address, town, period);
        var schedule = await Api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id });

        var names = schedule.ScheduleDescription.ToDictionary(d => d.Id, d => d.Name);
        var entries = schedule.Schedules
            .SelectMany(s => s.Days.Select(day => (Date: new DateOnly(s.Year, s.Month, day), Title: names[s.ScheduleDescriptionId])))
            .ToList();

        await Assert.That(entries).IsNotEmpty();

        // Something still ahead, except in the period's last three months: the year's last collection can be weeks before
        // the period ends (Odrowąż: 10 December 2026), and the next period's dates come only with the next period. Then
        // the schedule must still reach into those three months (for a calendar year: 30 September or later).
        var today = LiveApi.PolishToday();
        var nearEnd = Date(period.EndDate).AddMonths(-3);
        await Assert.That(entries.Max(e => e.Date)).IsGreaterThanOrEqualTo(today < nearEnd ? today : nearEnd);
    }

    // ── helpers ───────────────────────────────────────────────────────────────────────────────────────────────

    private static DateOnly Date(string value) => DateOnly.ParseExact(value, DateFormat, CultureInfo.InvariantCulture);

    internal static async Task<Town> ExactTownAsync(string name)
    {
        var towns = (await LiveApi.Api.GetTownsAsync(new GetTownsRequest { TownName = name })).Towns;
        return towns.Single(t => string.Equals(t.Name, name, StringComparison.CurrentCultureIgnoreCase));
    }

    internal static async Task<(Town Town, SchedulePeriod Period)> TownAndPeriodAsync(TestAddress address)
    {
        var town = await ExactTownAsync(address.Town);
        var periods = (await LiveApi.Api.GetSchedulePeriodsAsync(new GetSchedulePeriodsRequest { TownId = town.Id })).SchedulePeriods;
        var period = UsablePeriod(periods) ?? throw new InvalidOperationException(
            $"no schedule period covers today or starts within {MaxDaysUntilPeriodStarts} days " +
            $"(got: {string.Join(", ", periods.Select(p => $"{p.StartDate}..{p.EndDate}"))})");
        return (town, period);
    }

    /// <summary>The period the calendar would use (AddressResolver.FindPeriodAsync): covering today, else starting soon.</summary>
    private static SchedulePeriod? UsablePeriod(IReadOnlyCollection<SchedulePeriod> periods)
    {
        var today = LiveApi.PolishToday();
        var newestFirst = periods
            .OrderByDescending(p => DateTime.ParseExact(p.ChangeDate, DateTimeFormat, CultureInfo.InvariantCulture))
            .ToList();
        return newestFirst.FirstOrDefault(p => Date(p.StartDate) <= today && Date(p.EndDate) >= today)
            ?? newestFirst
                .Where(p => Date(p.StartDate) > today && Date(p.StartDate) <= today.AddDays(MaxDaysUntilPeriodStarts))
                .OrderBy(p => Date(p.StartDate)) // stable: the newest first among equal starts
                .FirstOrDefault();
    }

    internal static async Task<Street> SingleStreetAsync(TestAddress address, Town town, SchedulePeriod period) =>
        (await LiveApi.Api.GetStreetsAsync(new GetStreetsRequest
            { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = address.Street, Number = address.Number })).Streets.Single();
}
