using System.Globalization;
using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetSchedulePeriods;
using EcoHarmonogramApiClient.Models.GetSchedules;
using EcoHarmonogramApiClient.Models.GetStreets;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;
using EcoHarmonogramCalendar.Api.Modules.Calendar;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;

internal class Handler
{
    private static readonly StringComparer CultureIgnoreCase = StringComparer.CurrentCultureIgnoreCase;

    /// <summary>
    /// Most street entries compared to decide whether a property type has to be chosen (one getSchedules call each).
    /// More candidates than this need an explicit <c>side</c>.
    /// </summary>
    internal const int MaxStreetsToCompare = 4;

    /// <summary><c>getStreets</c> <c>type</c> when the street name matched nothing (the town-wide list follows).</summary>
    internal const int StreetNameNotFound = 1;

    private readonly ILogger<Handler> _logger;
    private readonly IValidator<Request> _validator;
    private readonly IEcoHarmonogramApi _api;
    private readonly TimeProvider _time;

    public Handler(ILogger<Handler> logger, IValidator<Request> validator, IEcoHarmonogramApi api, TimeProvider? time = null)
    {
        _logger = logger;
        _validator = validator;
        _api = api;
        _time = time ?? TimeProvider.System;
    }

    public async Task<QueryResult> Handle(Request request, CancellationToken cancellationToken = default)
    {
        var validationResult = await _validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.ValidationFailed, "Missing required parameters.");
            return new QueryResult.ValidationFailed(validationResult.ToDictionary());
        }

        // Step 1: Find town
        GetTownsResponse townsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Town))
            townsResponse = await _api.GetTownsAsync(new() { TownName = request.TownName! }, cancellationToken);

        var townOrFailure = ResolveTown(request, townsResponse.Towns);
        if (townOrFailure.Failure is { } townFailure)
            return townFailure;
        var town = townOrFailure.Town!;
        _logger.LogInformation("Resolved town '{TownName}' in {District} (id={TownId})", town.Name, town.District, town.Id);
        EcoTelemetry.Tag(EcoTelemetry.Tags.TownId, town.Id);

        // Step 2: Get active schedule period
        GetSchedulePeriodsResponse periodsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Period))
            periodsResponse = await _api.GetSchedulePeriodsAsync(new() { TownId = town.Id }, cancellationToken);
        // Periods are Polish calendar dates: "today" is today in Poland, not on the server's clock.
        var today = PolishClock.Today(_time);

        var period = periodsResponse.SchedulePeriods
            .Where(p => ApiDates.ParseDate(p.StartDate) <= today && ApiDates.ParseDate(p.EndDate) >= today)
            .OrderByDescending(p => ApiDates.ParseDateTime(p.ChangeDate))
            .FirstOrDefault();

        if (period is null)
        {
            _logger.LogWarning("No active schedule period found for town '{TownName}' on {Today}", town.Name, today);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.NoActivePeriod, "No schedule period covers today.");
            return new QueryResult.NotFound("No active schedule period found for the current date.");
        }

        _logger.LogInformation("Using schedule period {PeriodId} ({Start}–{End})", period.Id, period.StartDate, period.EndDate);
        EcoTelemetry.Tag(EcoTelemetry.Tags.PeriodId, period.Id);

        // Step 3: Get street (and, when a property type had to be told apart, its schedule already)
        GetStreetsResponse streetsResponse;
        using (EcoTelemetry.Phase(EcoTelemetry.Phases.Street))
            streetsResponse = await _api.GetStreetsAsync(new()
            {
                TownId = town.Id,
                SchedulePeriodId = period.Id,
                StreetName = request.StreetName!,
                Number = request.HouseNumber!
            }, cancellationToken);

        // type 1 = the name matched no street: the API then lists the whole town instead (docs/API-NOTES.md).
        var streets = streetsResponse.Type == StreetNameNotFound ? [] : streetsResponse.Streets;
        var streetOrFailure = await ResolveStreetAsync(request, streets, period.Id, cancellationToken);
        if (streetOrFailure.Failure is { } streetFailure)
            return streetFailure;
        var street = streetOrFailure.Street!;
        _logger.LogInformation("Resolved street '{StreetName}' '{Sides}' (id={StreetId})", street.Name, street.Sides, street.Id);
        EcoTelemetry.Tag(EcoTelemetry.Tags.StreetId, street.Id);

        // Step 4: Get schedules and map to ScheduleEntry
        var schedulesResponse = streetOrFailure.Schedule;
        if (schedulesResponse is null)
            using (EcoTelemetry.Phase(EcoTelemetry.Phases.Schedules))
                schedulesResponse = await _api.GetSchedulesAsync(new()
                {
                    StreetId = street.Id,
                    SchedulePeriodId = period.Id
                }, cancellationToken);

        // exclude= names whole waste types, compared as NameKeys: "termin platnosci", "TERMIN_PŁATNOŚCI" and
        // "termin_platnosci" are the same; a name containing a comma is written with "_" in its place.
        var excludedKeys = (request.Exclude ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(NameKey.Of)
            .Where(k => k.Length > 0)
            .ToHashSet();

        var entries = ToEntries(schedulesResponse)
            .Where(e => !excludedKeys.Contains(NameKey.Of(e.Title)))
            .ToList();

        EcoTelemetry.Tag(EcoTelemetry.Tags.ResultsCount, entries.Count);
        _logger.LogInformation("Returning {EntryCount} schedule entries for '{StreetName} {HouseNumber}'", entries.Count, request.StreetName, request.HouseNumber);

        // The official spelling for the calendar's name and location; a village's entry may carry no street name.
        var streetName = string.IsNullOrWhiteSpace(street.Name) ? request.StreetName! : street.Name;
        return new QueryResult.Success(entries, town.Name, streetName);
    }

    private sealed record TownResult(Town? Town, QueryResult? Failure);

    private sealed record StreetResult(Street? Street, GetSchedulesResponse? Schedule, QueryResult? Failure);

    /// <summary>
    /// getTowns is a fuzzy search (substring, case- and diacritics-insensitive; docs/API-NOTES.md "getTowns"): keep
    /// the exact name, else a single match differing only in Polish diacritics ("Tarnowskie Gory"). 578 names exist
    /// more than once, so <c>district</c> (the gmina, matched by <see cref="NameKey"/>) narrows them; if it names a
    /// district none of them is in, or several towns remain, the request fails.
    /// </summary>
    private TownResult ResolveTown(Request request, List<Town> towns)
    {
        var matching = towns.Where(t => CultureIgnoreCase.Equals(t.Name, request.TownName)).ToList();
        if (matching.Count == 0)
            matching = towns
                .Where(t => string.Equals(NameKey.FoldDiacritics(t.Name), NameKey.FoldDiacritics(request.TownName!), StringComparison.OrdinalIgnoreCase))
                .ToList();

        if (matching.Count == 0)
        {
            _logger.LogWarning("No town found with name '{TownName}'", request.TownName);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.TownNotFound, "No matching town.");
            return new(null, new QueryResult.NotFound($"No town found with name '{request.TownName}'."));
        }

        var districtKey = NameKey.Of(request.District);
        if (districtKey.Length > 0)
        {
            var inDistrict = matching.Where(t => NameKey.Of(t.District) == districtKey).ToList();
            if (inDistrict.Count == 0)
            {
                _logger.LogWarning("No town '{TownName}' in district '{District}'", request.TownName, request.District);
                EcoTelemetry.Fail(EcoTelemetry.Outcomes.TownNotFound, "No matching town in the district.");
                return new(null, new QueryResult.NotFound(
                    $"No town '{request.TownName}' in district '{request.District}'. It exists in: {DistrictChoices(matching)}."));
            }
            matching = inDistrict;
        }

        if (matching.Count > 1)
        {
            _logger.LogWarning("Multiple towns found with name '{TownName}' (district '{District}')", request.TownName, request.District);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.TownAmbiguous, "More than one matching town.");
            var hint = districtKey.Length == 0
                ? $" Add district= with one of: {DistrictChoices(matching)}."
                : " They share the district, so they can't be told apart.";
            return new(null, new QueryResult.NotFound(
                $"Multiple towns found with name '{request.TownName}' (in: " +
                string.Join("; ", matching.Select(t => $"{t.District}, {t.Province}")) + ")." + hint));
        }

        return new(matching[0], null);
    }

    private static string DistrictChoices(IEnumerable<Town> towns) =>
        string.Join(", ", towns.Select(t => $"{NameKey.Of(t.District)} ({t.District}, {t.Province})").Distinct());

    /// <summary>
    /// getStreets returns one entry per street, house-number set and property type ("sides": e.g. "Zabudowa
    /// jednorodzinna" / "Bloki", "nieruchomości zamieszkałe" / "firmy"). One entry: use it (any <c>side</c> is
    /// ignored: there is nothing to choose). Several: a given <c>side</c> picks the one whose whole name has the same
    /// <see cref="NameKey"/>; without one, the entries' schedules are compared and, when they
    /// are all the same, the first is used, so <c>side</c> is only required when the choice really matters.
    /// </summary>
    private async Task<StreetResult> ResolveStreetAsync(Request request, List<Street> streets, int periodId, CancellationToken ct)
    {
        var address = $"{request.StreetName} {request.HouseNumber}";
        if (streets.Count == 0)
        {
            _logger.LogWarning("No street found matching '{Address}'", address);
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.StreetNotFound, "No matching street.");
            return new(null, null, new QueryResult.NotFound($"No street found matching '{address}'."));
        }
        if (streets.Count == 1)
            return new(streets[0], null, null);

        var sideKey = NameKey.Of(request.Side);
        if (sideKey.Length > 0)
        {
            var chosen = streets.Where(s => NameKey.Of(s.Sides) == sideKey).ToList();
            if (chosen.Count == 1)
                return new(chosen[0], null, null);

            _logger.LogWarning("Side '{Side}' matches {Count} of the streets for '{Address}'", request.Side, chosen.Count, address);
            EcoTelemetry.Fail(chosen.Count == 0 ? EcoTelemetry.Outcomes.StreetNotFound : EcoTelemetry.Outcomes.StreetAmbiguous,
                "The side matches no single street.");
            return new(null, null, new QueryResult.NotFound(
                $"side '{request.Side}' matches {(chosen.Count == 0 ? "none" : "more than one")} of the streets found for '{address}' (" +
                string.Join("; ", streets.Select(Describe)) + "). Use one of: " + SideChoices(streets) + "."));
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
                return new(streets[0], schedules[0], null);
            }
        }

        _logger.LogWarning("Multiple streets with different schedules match '{Address}'", address);
        EcoTelemetry.Fail(EcoTelemetry.Outcomes.StreetAmbiguous, "More than one matching street.");
        var sideHint = streets.Select(s => NameKey.Of(s.Sides)).Distinct().Count() == streets.Count
            ? $" Add side= with one of: {SideChoices(streets)}."
            : " They can't be told apart by side.";
        return new(null, null, new QueryResult.NotFound(
            $"Multiple streets found matching '{address}' (" + string.Join("; ", streets.Select(Describe)) + ")." + sideHint));
    }

    private static string SideChoices(IEnumerable<Street> streets) =>
        string.Join(", ", streets.Select(s => NameKey.Of(s.Sides)).Where(k => k.Length > 0).Distinct());

    /// <summary>The schedule expanded to dated entries, ordered; days a month doesn't have are skipped (logged).</summary>
    private IEnumerable<ScheduleEntry> ToEntries(GetSchedulesResponse schedule)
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

    private static string Describe(Street street)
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

internal class RequestValidator : AbstractValidator<Request>
{
    public RequestValidator(IOptions<CalendarSettings> settings)
    {
        RuleFor(x => x.TownName).NotEmpty();
        RuleFor(x => x.StreetName).NotEmpty();
        RuleFor(x => x.HouseNumber).NotEmpty();
        RuleFor(x => x.Name)
            .MaximumLength(settings.Value.MaxNameLength)
            .Must(name => name is null || !name.Any(char.IsControl))
            .WithMessage("'Name' must not contain control characters (such as line breaks).");
    }
}
