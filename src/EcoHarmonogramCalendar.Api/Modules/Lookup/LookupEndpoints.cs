using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetTowns;
using EcoHarmonogramCalendar.Api.Infrastructure.Cache;
using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;
using EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;
using EcoHarmonogramCalendar.Api.Modules.Calendar.Resolution;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace EcoHarmonogramCalendar.Api.Modules.Lookup;

/// <summary>A town in the picker. <paramref name="Shared"/>: the name exists more than once, so the calendar URL
/// needs <c>district=</c> (<paramref name="DistrictKey"/>).</summary>
internal sealed record TownChoice(string Name, string District, string Province, string DistrictKey, bool Shared);

/// <param name="More">More towns matched than were returned: the user should type more.</param>
internal sealed record TownsResponse(List<TownChoice> Towns, bool More);

internal sealed record TownInfo(string Name, string District, string Province);

internal sealed record StreetsResponse(TownInfo Town, List<string> Streets);

/// <summary>A property type to choose: its name, the value for <c>side=</c>, and the entry in words.</summary>
internal sealed record SideChoice(string Name, string Key, string Description);

/// <summary>A waste type: its name, the value for <c>exclude=</c>, its next collection (null: none left), and
/// whether the request's <c>exclude</c> names it (a pasted URL's ticks).</summary>
internal sealed record WasteType(string Name, string Key, DateOnly? NextDate, bool Excluded);

/// <summary>
/// The address as the calendar would resolve it. <see cref="Status"/> is <c>ok</c> (town, street and waste types
/// filled) or <c>sideRequired</c> (<see cref="Sides"/> to choose from, <see cref="Message"/> the calendar's error).
/// <see cref="UnknownExcludes"/>: the request's <c>exclude</c> entries that name none of the waste types.
/// <see cref="DefaultName"/>: the calendar's name without <c>name=</c> (<c>ok</c> only).
/// </summary>
internal sealed record AddressResponse(
    string Status,
    TownInfo Town,
    string? Street,
    string? Side,
    List<WasteType> WasteTypes,
    List<SideChoice> Sides,
    string? Message,
    List<string> UnknownExcludes,
    string? DefaultName)
{
    public const string Ok = "ok";
    public const string SideRequired = "sideRequired";
}

/// <summary>
/// The URL builder page's lookups (docs/API-WORK-PLAN.md, "URL builder page"): small JSON answers behind the API key,
/// cached, resolved by the calendar's own <see cref="AddressResolver"/> so the page and the calendar can't disagree.
/// Failures are the calendar's own messages as a 400 problem.
/// </summary>
internal static class LookupEndpoints
{
    /// <summary>Shortest town query: a type-ahead must not hit ecoharmonogram.pl for every letter.</summary>
    public const int MinTownQueryLength = 3;

    /// <summary>Longest town query accepted (no town name comes close).</summary>
    public const int MaxTownQueryLength = 100;

    /// <summary>Most towns returned; the rest are reported as <see cref="TownsResponse.More"/>.</summary>
    public const int MaxTowns = 30;

    private static readonly StringComparer Polish =
        StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("pl-PL"), ignoreCase: true);

    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("check", () => TypedResults.NoContent())
            .WithName("LookupCheck")
            .WithDescription("204 when the API key is accepted (401 otherwise). Calls nothing upstream.");

        group.MapGet("towns", Towns)
            .WithName("LookupTowns")
            .WithDescription($"Towns whose name contains q (at least {MinTownQueryLength} characters), exact matches first.");

        group.MapGet("streets", Streets)
            .WithName("LookupStreets")
            .WithDescription("The town's street names, resolved like the calendar's townName and district.");

        group.MapGet("address", Address)
            .WithName("LookupAddress")
            .WithDescription("The address resolved like the calendar: its waste types with their next dates, or the property types to choose from.");
    }

    private static async Task<Results<Ok<TownsResponse>, ProblemHttpResult>> Towns(
        [FromQuery] string? q,
        [FromServices] IEcoHarmonogramApi api,
        [FromServices] IControlledMemoryCache cache,
        CancellationToken ct)
    {
        var query = (q ?? "").Trim();
        if (query.Length is < MinTownQueryLength or > MaxTownQueryLength)
            return TypedResults.Problem(
                detail: $"q must be {MinTownQueryLength} to {MaxTownQueryLength} characters long.", statusCode: StatusCodes.Status400BadRequest);

        // getTowns ignores case and Polish characters, so "tarn", "TARN" and "társ"-style spellings share one entry.
        var folded = NameKey.FoldDiacritics(query).ToLowerInvariant();
        var (towns, hit) = await cache.GetOrCreateAsync($"lookup:towns:{folded}", async token =>
        {
            using (EcoTelemetry.Phase(EcoTelemetry.Phases.Town))
                return (await api.GetTownsAsync(new() { TownName = query }, token)).Towns;
        }, ct);
        EcoTelemetry.Tag(EcoTelemetry.Tags.Cache, hit ? "hit" : "miss");

        var all = towns ?? [];
        var countByName = all.GroupBy(t => t.Name, Polish).ToDictionary(g => g.Key, g => g.Count(), Polish);
        var ranked = all
            .OrderBy(t => Rank(t, folded))
            .ThenBy(t => t.Name, Polish)
            .ThenBy(t => t.District, Polish)
            .Take(MaxTowns)
            .Select(t => new TownChoice(t.Name, t.District, t.Province, NameKey.Of(t.District), countByName[t.Name] > 1))
            .ToList();

        EcoTelemetry.Outcome(EcoTelemetry.Outcomes.Ok);
        return TypedResults.Ok(new TownsResponse(ranked, all.Count > MaxTowns));
    }

    /// <summary>0: the whole name, 1: the name starts with the query, 2: anything else getTowns found.</summary>
    private static int Rank(Town town, string foldedQuery)
    {
        var name = NameKey.FoldDiacritics(town.Name).ToLowerInvariant();
        return name == foldedQuery ? 0 : name.StartsWith(foldedQuery, StringComparison.Ordinal) ? 1 : 2;
    }

    private static async Task<Results<Ok<StreetsResponse>, ProblemHttpResult>> Streets(
        [FromQuery] string? townName,
        [FromQuery] string? district,
        [FromServices] AddressResolver resolver,
        [FromServices] IControlledMemoryCache cache,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(townName))
            return TypedResults.Problem(detail: "townName is required.", statusCode: StatusCodes.Status400BadRequest);
        EcoTelemetry.Tag(EcoTelemetry.Tags.Town, townName);
        EcoTelemetry.Tag(EcoTelemetry.Tags.District, district);

        QueryResult? failure = null;
        var (streets, hit) = await cache.GetOrCreateAsync(
            $"lookup:streets:{townName.Trim().ToLowerInvariant()}:{NameKey.Of(district)}", async token =>
            {
                var town = await resolver.FindTownAsync(townName.Trim(), district, token);
                if (town.Failure is not null)
                {
                    failure = town.Failure;
                    return null;
                }
                var period = await resolver.FindPeriodAsync(town.Town!, token);
                if (period.Failure is not null)
                {
                    failure = period.Failure;
                    return null;
                }
                var names = await resolver.ListStreetNamesAsync(town.Town!, period.Period!.Id, token);
                return new StreetsResponse(Info(town.Town!), names);
            }, ct);
        EcoTelemetry.Tag(EcoTelemetry.Tags.Cache, hit ? "hit" : "miss");

        if (streets is null)
            return Problem(failure);
        EcoTelemetry.Tag(EcoTelemetry.Tags.ResultsCount, streets.Streets.Count);
        EcoTelemetry.Outcome(EcoTelemetry.Outcomes.Ok);
        return TypedResults.Ok(streets);
    }

    private static async Task<Results<Ok<AddressResponse>, ProblemHttpResult, ValidationProblem>> Address(
        [FromQuery] string? townName,
        [FromQuery] string? district,
        [FromQuery] string? streetName,
        [FromQuery] string? houseNumber,
        [FromQuery] string? side,
        [FromQuery] string? exclude,
        [FromServices] AddressResolver resolver,
        [FromServices] IControlledMemoryCache cache,
        [FromServices] TimeProvider time,
        CancellationToken ct)
    {
        var missing = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(townName)) missing["townName"] = ["'Town Name' must not be empty."];
        if (string.IsNullOrWhiteSpace(streetName)) missing["streetName"] = ["'Street Name' must not be empty."];
        if (string.IsNullOrWhiteSpace(houseNumber)) missing["houseNumber"] = ["'House Number' must not be empty."];
        if (missing.Count > 0)
        {
            EcoTelemetry.Fail(EcoTelemetry.Outcomes.ValidationFailed, "Missing required parameters.");
            return TypedResults.ValidationProblem(missing);
        }
        EcoTelemetry.Tag(EcoTelemetry.Tags.Town, townName);
        EcoTelemetry.Tag(EcoTelemetry.Tags.Street, streetName);
        EcoTelemetry.Tag(EcoTelemetry.Tags.HouseNumber, houseNumber);
        EcoTelemetry.Tag(EcoTelemetry.Tags.District, district);
        EcoTelemetry.Tag(EcoTelemetry.Tags.Side, side);

        // Every parameter that changes the answer, as the calendar's key spells them (apiKey is checked before this).
        var cacheKey = $"lookup:address:{townName}:{streetName}:{houseNumber}:{NameKey.Of(district)}:{NameKey.Of(side)}".ToLowerInvariant();

        // Resolved entries are cached, not "next dates": those are worked out per request against today.
        QueryResult? failure = null;
        var (resolved, hit) = await cache.GetOrCreateAsync(cacheKey, async token =>
        {
            var result = await resolver.ResolveAsync(new AddressQuery(townName!, district, streetName!, houseNumber!, side), token);
            if (result.Failure is not null && result.SideChoices.Count == 0)
            {
                failure = result.Failure;
                return null;
            }
            return result;
        }, ct);
        EcoTelemetry.Tag(EcoTelemetry.Tags.Cache, hit ? "hit" : "miss");

        if (resolved is null)
            return Problem(failure);

        if (resolved.Failure is QueryResult.NotFound sideRequired)
        {
            EcoTelemetry.Outcome(EcoTelemetry.Outcomes.Ok);
            return TypedResults.Ok(new AddressResponse(AddressResponse.SideRequired, Info(resolved.Town!), null, null, [],
                resolved.SideChoices.Select(s => new SideChoice(s.Sides, NameKey.Of(s.Sides), AddressResolver.Describe(s))).ToList(),
                sideRequired.Message, [], null));
        }

        // exclude= is read exactly as the calendar reads it (Handler): comma-separated NameKeys. Not in the cache key:
        // it only marks the answer, it doesn't change what is resolved.
        var excludeEntries = (exclude ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(e => NameKey.Of(e).Length > 0)
            .ToList();
        var excludedKeys = excludeEntries.Select(NameKey.Of).ToHashSet();

        var today = PolishClock.Today(time);
        var wasteTypes = resolved.Entries!
            .GroupBy(e => NameKey.Of(e.Title))
            .Select(g => new WasteType(g.First().Title, g.Key,
                g.Where(e => e.Date >= today).Select(e => (DateOnly?)e.Date).FirstOrDefault(),
                excludedKeys.Contains(g.Key)))
            .OrderBy(w => w.NextDate is null)
            .ThenBy(w => w.NextDate)
            .ThenBy(w => w.Name, Polish)
            .ToList();

        EcoTelemetry.Tag(EcoTelemetry.Tags.ResultsCount, wasteTypes.Count);
        EcoTelemetry.Outcome(EcoTelemetry.Outcomes.Ok);
        var sideName = string.IsNullOrWhiteSpace(resolved.Street!.Sides) ? null : resolved.Street.Sides;
        return TypedResults.Ok(new AddressResponse(AddressResponse.Ok, Info(resolved.Town!), resolved.StreetName, sideName,
            wasteTypes, [], null,
            excludeEntries.Where(e => wasteTypes.All(w => w.Key != NameKey.Of(e))).ToList(),
            CalendarNames.Default(CalendarNames.Address(resolved.StreetName!, houseNumber!, resolved.Town!.Name))));
    }

    private static TownInfo Info(Town town) => new(town.Name, town.District, town.Province);

    /// <summary>
    /// A failure as a 400/500 problem: the calendar's message in <c>detail</c> and, when known, a stable
    /// <c>reason</c> code (e.g. <c>no_active_period</c>) the page turns into its own Polish text.
    /// </summary>
    private static ProblemHttpResult Problem(QueryResult? failure) => failure switch
    {
        QueryResult.NotFound notFound => TypedResults.Problem(detail: notFound.Message, statusCode: StatusCodes.Status400BadRequest,
            extensions: notFound.Reason is null ? null : new Dictionary<string, object?> { ["reason"] = notFound.Reason }),
        QueryResult.Error error => TypedResults.Problem(detail: error.Message, statusCode: StatusCodes.Status500InternalServerError),
        _ => TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError),
    };
}
