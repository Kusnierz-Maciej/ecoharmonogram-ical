using System.Globalization;
using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetSchedules;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramIcal.Infrastructure.Telemetry;
using EcoHarmonogramIcal.Modules.Calendar.Queries.GetEcoHarmonogramQuery;

namespace EcoHarmonogramIcal.Modules.Calendar.Resolution;

/// <summary>What identifies an address: the calendar's parameters minus the presentation ones (exclude, name).</summary>
internal sealed record AddressQuery(string TownName, string? District, string StreetName, string HouseNumber, string? Side);

/// <summary>A town, or why none: a failure the calendar returns as is.</summary>
internal sealed record TownResult(Town? Town, QueryResult? Failure);

internal sealed record PeriodResult(SchedulePeriod? Period, QueryResult? Failure);

/// <param name="Schedule">The street's schedule when it was already fetched to compare property types.</param>
/// <param name="SideChoices">When the failure is a property type to choose (several entries, or a <c>side</c> that
/// matched none or several of them): the entries to choose from. Empty otherwise.</param>
internal sealed record StreetResult(Street? Street, GetSchedulesResponse? Schedule, QueryResult? Failure, IReadOnlyList<Street> SideChoices);

/// <summary>A resolved address, or the failure (with <see cref="SideChoices"/> when a property type must be chosen).</summary>
/// <param name="StreetName">The street as ecoharmonogram.pl spells it; the query's text when the API gives none.</param>
/// <param name="Entries">Every dated entry of the schedule, ordered, nothing excluded.</param>
internal sealed record AddressResult(
    Town? Town,
    Street? Street,
    string? StreetName,
    List<ScheduleEntry>? Entries,
    QueryResult? Failure,
    IReadOnlyList<Street> SideChoices);

/// <summary>
/// The rules that turn an address into ecoharmonogram.pl's town, period, street and schedule. Shared by the calendar
/// (<see cref="Handler"/>) and the URL builder's lookups, so the page and the calendar can't disagree about an address.
/// </summary>
internal sealed class AddressResolver
{
    /// <summary>
    /// Most street entries compared to decide whether a property type has to be chosen (one getSchedules call each).
    /// More candidates than this need an explicit <c>side</c>.
    /// </summary>
    internal const int MaxStreetsToCompare = 4;

    /// <summary><c>getStreets</c> <c>type</c> when the street name matched nothing (the town-wide list follows).</summary>
    internal const int StreetNameNotFound = 1;

    /// <summary>
    /// How many days ahead a period may start and still be used when none covers today: ecoharmonogram.pl replaces a
    /// town's old period with the next one before the old one ends (docs/API-NOTES.md, "Odd cases").
    /// </summary>
    internal const int MaxDaysUntilPeriodStarts = 31;

    private static readonly StringComparer CultureIgnoreCase = StringComparer.CurrentCultureIgnoreCase;

    private readonly ILogger _logger;
    private readonly IEcoHarmonogramApi _api;
    private readonly TimeProvider _time;

    /// <param name="logger">The caller's logger, so the calendar's log lines keep the Handler's category.</param>
    public AddressResolver(ILogger logger, IEcoHarmonogramApi api, TimeProvider time)
    {
        _logger = logger;
        _api = api;
        _time = time;
    }

    /// <summary>Town, active period, street (property type included) and its schedule, in that order.</summary>
    public async Task<AddressResult> ResolveAsync(AddressQuery query, CancellationToken ct)
    {
        var townOrFailure = await FindTownAsync(query.TownName, query.District, ct);
        if (townOrFailure.Failure is { } townFailure)
            return new(null, null, null, null, townFailure, []);
        var town = townOrFailure.Town!;

        var periodOrFailure = await FindPeriodAsync(town, ct);
        if (periodOrFailure.Failure is { } periodFailure)
            return new(town, null, null, null, periodFailure, []);
        var period = periodOrFailure.Period!;

        var streetOrFailure = await FindStreetAsync(town, period.Id, query, ct);
        if (streetOrFailure.Failure is { } streetFailure)
            return new(town, null, null, null, streetFailure, streetOrFailure.SideChoices);
        var street = streetOrFailure.Street!;

        var schedule = streetOrFailure.Schedule;
        if (schedule is null)
            using (EcoTelemetry.Phase(EcoTelemetry.Phases.Schedules))
                schedule = await _api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id }, ct);

        // The official spelling for the calendar's name and location; a village's entry may carry no street name.
        var streetName = string.IsNullOrWhiteSpace(street.Name) ? query.StreetName : street.Name;
        return new(town, street, streetName, ToEntries(schedule), null, []);
    }

    /// <summary>
    /// getTowns is a fuzzy search (substring, case- and diacritics-insensitive; docs/API-NOTES.md "getTowns"): keep
    /// the exact name, else a single match differing only in Polish diacritics ("Tarnowskie Gory"). 578 names exist
    /// more than once, so <c>district</c> (the gmina, matched by <see cref="NameKey"/>) narrows them; if it names a
    /// district none of them is in, or several towns remain, the request fails.
    /// </summary>
    public async Task<TownResult> FindTownAsync(string townName, string? district, CancellationToken ct)
    {
        GetTownsResponse townsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Town))
            townsResponse = await _api.GetTownsAsync(new() { TownName = townName }, ct);

        var result = ResolveTown(townName, district, townsResponse.Towns);
        if (result.Town is { } town)
        {
            _logger.LogInformation("Resolved town '{TownName}' in {District} (id={TownId})", town.Name, town.District, town.Id);
            EcoTelemetry.Tag(EcoTelemetry.Tags.TownId, town.Id);
        }
        return result;
    }

    private TownResult ResolveTown(string townName, string? district, List<Town> towns)
    {
        var matching = towns.Where(t => CultureIgnoreCase.Equals(t.Name, townName)).ToList();
        if (matching.Count == 0)
            matching = towns
                .Where(t => string.Equals(NameKey.FoldDiacritics(t.Name), NameKey.FoldDiacritics(townName), StringComparison.OrdinalIgnoreCase))
                .ToList();

        if (matching.Count == 0)
        {
            _logger.LogWarning("No town found with name '{TownName}'", townName);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.TownNotFound, "No matching town.");
            return new(null, new QueryResult.NotFound($"No town found with name '{townName}'.", EcoTelemetry.Outcomes.TownNotFound));
        }

        var districtKey = NameKey.Of(district);
        if (districtKey.Length > 0)
        {
            var inDistrict = matching.Where(t => NameKey.Of(t.District) == districtKey).ToList();
            if (inDistrict.Count == 0)
            {
                _logger.LogWarning("No town '{TownName}' in district '{District}'", townName, district);
                EcoTelemetry.Fail(EcoTelemetry.Outcomes.TownNotFound, "No matching town in the district.");
                return new(null, new QueryResult.NotFound(
                    $"No town '{townName}' in district '{district}'. It exists in: {DistrictChoices(matching)}.", EcoTelemetry.Outcomes.TownNotFound));
            }
            matching = inDistrict;
        }

        if (matching.Count > 1)
        {
            _logger.LogWarning("Multiple towns found with name '{TownName}' (district '{District}')", townName, district);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.TownAmbiguous, "More than one matching town.");
            var hint = districtKey.Length == 0
                ? $" Add district= with one of: {DistrictChoices(matching)}."
                : " They share the district, so they can't be told apart.";
            return new(null, new QueryResult.NotFound(
                $"Multiple towns found with name '{townName}' (in: " +
                string.Join("; ", matching.Select(t => $"{t.District}, {t.Province}")) + ")." + hint, EcoTelemetry.Outcomes.TownAmbiguous));
        }

        return new(matching[0], null);
    }

    private static string DistrictChoices(IEnumerable<Town> towns) =>
        string.Join(", ", towns.Select(t => $"{NameKey.Of(t.District)} ({t.District}, {t.Province})").Distinct());

    /// <summary>
    /// The period covering today in Poland; the most recently changed one when several do. When none does, the nearest
    /// one starting within <see cref="MaxDaysUntilPeriodStarts"/> days.
    /// </summary>
    public async Task<PeriodResult> FindPeriodAsync(Town town, CancellationToken ct)
    {
        GetSchedulePeriodsResponse periodsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Period))
            periodsResponse = await _api.GetSchedulePeriodsAsync(new() { TownId = town.Id }, ct);
        // Periods are Polish calendar dates: "today" is today in Poland, not on the server's clock.
        var today = PolishClock.Today(_time);

        var period = periodsResponse.SchedulePeriods
            .Where(p => ApiDates.ParseDate(p.StartDate) <= today && ApiDates.ParseDate(p.EndDate) >= today)
            .OrderByDescending(p => ApiDates.ParseDateTime(p.ChangeDate))
            .FirstOrDefault();

        // The next dates are more use than an error: the replaced period's own can't be fetched any more.
        period ??= periodsResponse.SchedulePeriods
            .Where(p => ApiDates.ParseDate(p.StartDate) > today && ApiDates.ParseDate(p.StartDate) <= today.AddDays(MaxDaysUntilPeriodStarts))
            .OrderBy(p => ApiDates.ParseDate(p.StartDate))
            .ThenByDescending(p => ApiDates.ParseDateTime(p.ChangeDate))
            .FirstOrDefault();

        if (period is null)
        {
            _logger.LogWarning("No active schedule period found for town '{TownName}' on {Today}", town.Name, today);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.NoActivePeriod, "No schedule period covers today or starts soon.");
            return new(null, new QueryResult.NotFound("No active schedule period found for the current date.", EcoTelemetry.Outcomes.NoActivePeriod));
        }

        _logger.LogInformation("Using schedule period {PeriodId} ({Start}–{End})", period.Id, period.StartDate, period.EndDate);
        EcoTelemetry.Tag(EcoTelemetry.Tags.PeriodId, period.Id);
        return new(period, null);
    }

    /// <summary>
    /// The town's street names for a picker: getStreets with a blank name and number. That is the town-wide list
    /// (<c>type</c> 1, one entry per name), or in a village without named streets its real entries (<c>type</c> 2);
    /// either way the distinct names (docs/API-NOTES.md "getStreets"). Sorted the Polish way.
    /// </summary>
    public async Task<List<string>> ListStreetNamesAsync(Town town, int periodId, CancellationToken ct)
    {
        GetStreetsResponse response;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Street))
            response = await _api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = periodId, StreetName = "", Number = "" }, ct);

        var polish = StringComparer.Create(CultureInfo.GetCultureInfo("pl-PL"), ignoreCase: true);
        return response.Streets
            .Select(s => s.Name.Trim())
            .Where(n => n.Length > 0)
            .Distinct(polish)
            .Order(polish)
            .ToList();
    }

    /// <summary>
    /// getStreets returns one entry per street, house-number set and property type ("sides": e.g. "Zabudowa
    /// jednorodzinna" / "Bloki", "nieruchomości zamieszkałe" / "firmy"). One entry: use it (any <c>side</c> is
    /// ignored: there is nothing to choose). Several: a given <c>side</c> picks the one whose whole name has the same
    /// <see cref="NameKey"/>; without one, the entries' schedules are compared and, when they
    /// are all the same, the first is used, so <c>side</c> is only required when the choice really matters.
    /// </summary>
    public async Task<StreetResult> FindStreetAsync(Town town, int periodId, AddressQuery query, CancellationToken ct)
    {
        GetStreetsResponse streetsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Street))
            streetsResponse = await _api.GetStreetsAsync(new()
            {
                TownId = town.Id,
                SchedulePeriodId = periodId,
                StreetName = query.StreetName,
                Number = query.HouseNumber
            }, ct);

        // type 1 = the name matched no street: the API then lists the whole town instead (docs/API-NOTES.md).
        var streets = streetsResponse.Type == StreetNameNotFound ? [] : streetsResponse.Streets;
        var result = await ResolveStreetAsync(query, streets, periodId, ct);
        if (result.Street is { } street)
        {
            _logger.LogInformation("Resolved street '{StreetName}' '{Sides}' (id={StreetId})", street.Name, street.Sides, street.Id);
            EcoTelemetry.Tag(EcoTelemetry.Tags.StreetId, street.Id);
        }
        return result;
    }

    private async Task<StreetResult> ResolveStreetAsync(AddressQuery query, List<Street> streets, int periodId, CancellationToken ct)
    {
        var address = $"{query.StreetName} {query.HouseNumber}";
        if (streets.Count == 0)
        {
            _logger.LogWarning("No street found matching '{Address}'", address);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.StreetNotFound, "No matching street.");
            return new(null, null, new QueryResult.NotFound($"No street found matching '{address}'.", EcoTelemetry.Outcomes.StreetNotFound), []);
        }
        if (streets.Count == 1)
            return new(streets[0], null, null, []);

        // A choice only helps when the entries can be told apart by their property type.
        IReadOnlyList<Street> choices = streets.Select(s => NameKey.Of(s.Sides)).Distinct().Count() == streets.Count ? streets : [];

        var sideKey = NameKey.Of(query.Side);
        if (sideKey.Length > 0)
        {
            var chosen = streets.Where(s => NameKey.Of(s.Sides) == sideKey).ToList();
            if (chosen.Count == 1)
                return new(chosen[0], null, null, []);

            _logger.LogWarning("Side '{Side}' matches {Count} of the streets for '{Address}'", query.Side, chosen.Count, address);
            EcoTelemetry.Fail(chosen.Count == 0 ? EcoTelemetry.Outcomes.StreetNotFound : EcoTelemetry.Outcomes.StreetAmbiguous,
                "The side matches no single street.");
            return new(null, null, new QueryResult.NotFound(
                $"side '{query.Side}' matches {(chosen.Count == 0 ? "none" : "more than one")} of the streets found for '{address}' (" +
                string.Join("; ", streets.Select(Describe)) + "). Use one of: " + SideChoices(streets) + ".",
                chosen.Count == 0 ? EcoTelemetry.Outcomes.StreetNotFound : EcoTelemetry.Outcomes.StreetAmbiguous), choices);
        }

        if (streets.Count <= MaxStreetsToCompare)
        {
            var schedules = new List<GetSchedulesResponse>();
            using (EcoTelemetry.Phase(EcoTelemetry.Phases.Schedules))
                foreach (var street in streets)
                    schedules.Add(await _api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = periodId }, ct));

            var first = ToEntries(schedules[0]).ToHashSet();
            if (schedules.Skip(1).All(s => first.SetEquals(ToEntries(s))))
            {
                _logger.LogInformation("{Count} streets match '{Address}' with the same schedule: no side needed", streets.Count, address);
                return new(streets[0], schedules[0], null, []);
            }
        }

        _logger.LogWarning("Multiple streets with different schedules match '{Address}'", address);
        EcoTelemetry.Fail(EcoTelemetry.Outcomes.StreetAmbiguous, "More than one matching street.");
        var sideHint = choices.Count > 0
            ? $" Add side= with one of: {SideChoices(streets)}."
            : " They can't be told apart by side.";
        return new(null, null, new QueryResult.NotFound(
            $"Multiple streets found matching '{address}' (" + string.Join("; ", streets.Select(Describe)) + ")." + sideHint, EcoTelemetry.Outcomes.StreetAmbiguous), choices);
    }

    private static string SideChoices(IEnumerable<Street> streets) =>
        string.Join(", ", streets.Select(s => NameKey.Of(s.Sides)).Where(k => k.Length > 0).Distinct());

    /// <summary>The schedule expanded to dated entries, ordered; days a month doesn't have are skipped (logged).</summary>
    public List<ScheduleEntry> ToEntries(GetSchedulesResponse schedule)
    {
        var descriptionById = schedule.ScheduleDescription.ToDictionary(d => d.Id);
        return schedule.Schedules
            .Where(row => descriptionById.ContainsKey(row.ScheduleDescriptionId))
            .SelectMany(row => row.Days
                .Where(day => IsValidDay(row, day))
                .Select(day => new ScheduleEntry(new DateOnly(row.Year, row.Month, day), descriptionById[row.ScheduleDescriptionId].Name)))
            .OrderBy(e => e.Date)
            .ToList();
    }

    /// <summary>One bad row (a day the month doesn't have) must not cost the user the whole calendar.</summary>
    private bool IsValidDay(Schedule schedule, int day)
    {
        if (schedule.Month is >= 1 and <= 12 && schedule.Year is >= 1 and <= 9999
            && day >= 1 && day <= DateTime.DaysInMonth(schedule.Year, schedule.Month))
            return true;
        _logger.LogWarning("Skipping invalid schedule date {Year}-{Month}-{Day} (schedule row {ScheduleId})",
            schedule.Year, schedule.Month, day, schedule.Id);
        return false;
    }

    /// <summary>A street entry in words: its property type, region and house numbers.</summary>
    internal static string Describe(Street street)
    {
        var parts = new[] { street.Sides, street.Region, string.IsNullOrEmpty(street.Numbers) ? "" : "numbers " + street.Numbers }
            .Where(p => !string.IsNullOrWhiteSpace(p));
        var text = string.Join(", ", parts);
        return text.Length == 0 ? $"id {street.Id}" : text;
    }
}

/// <summary>
/// api.php's date formats (docs/API-NOTES.md, "Encodings"): <c>yyyy-MM-dd</c> for period bounds and
/// <c>yyyy-MM-dd HH:mm:ss</c> for <c>changeDate</c>. Parsed exactly and culture-independently: the server's culture
/// must not change what a date means.
/// </summary>
internal static class ApiDates
{
    public static DateOnly ParseDate(string value) =>
        DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateTime ParseDateTime(string value) =>
        DateTime.ParseExact(value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
}

/// <summary>Today's date in Poland (Europe/Warsaw), whatever the server's time zone.</summary>
internal static class PolishClock
{
    private static readonly TimeZoneInfo? Warsaw = Find();

    public static DateOnly Today(TimeProvider time)
    {
        var utc = time.GetUtcNow();
        // Without tz data (a stripped container), fall back to CET; DST then shifts midnight by an hour at most.
        var local = Warsaw is null ? utc.ToOffset(TimeSpan.FromHours(1)) : TimeZoneInfo.ConvertTime(utc, Warsaw);
        return DateOnly.FromDateTime(local.DateTime);
    }

    private static TimeZoneInfo? Find()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw"); }
        catch (TimeZoneNotFoundException) { return null; }
        catch (InvalidTimeZoneException) { return null; }
    }
}
