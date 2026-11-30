using EcoHarmonogramCalendar.Api.Infrastructure.Cache;
using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;

internal record Request
{
    [FromQuery]
    public string? TownName { get; init; }

    [FromQuery]
    public string? StreetName { get; init; }

    [FromQuery]
    public string? HouseNumber { get; init; }

    /// <summary>
    /// Optional: the town's gmina, when several towns share the name (578 names do). Matched by <see cref="NameKey"/>:
    /// "Śrem", "srem" and "SREM" are the same.
    /// </summary>
    [FromQuery]
    public string? District { get; init; }

    /// <summary>
    /// Optional: the property type ("sides", e.g. <c>firmy</c>, <c>bloki</c>, <c>nieruchomosci_zamieszkale</c>), when
    /// the address has several with different schedules. Ignored when there is nothing to choose. Matched by
    /// <see cref="NameKey"/>; a unique part is enough (<c>zamieszkale</c>).
    /// </summary>
    [FromQuery]
    public string? Side { get; init; }

    /// <summary>
    /// Optional: comma-separated waste types to leave out. A token drops every type whose <see cref="NameKey"/>
    /// contains it (case, Polish characters, spaces and punctuation don't matter): <c>zmieszane</c> drops
    /// "ODPADY ZMIESZANE"; <c>zielone</c> drops "ODPADY ZIELONE" and "ODPADY ZIELONE I BIODEGRADOWALNE".
    /// </summary>
    [FromQuery]
    public string? Exclude { get; init; }
}

internal record ScheduleEntry(DateOnly Date, string Title);

internal abstract record QueryResult
{
    internal record Success(List<ScheduleEntry> Entries) : QueryResult;
    internal record ValidationFailed(IDictionary<string, string[]> Errors) : QueryResult;
    internal record NotFound(string Message) : QueryResult;
    internal record Error(string Message) : QueryResult;
}

internal class Endpoint
{
    private const string ICalendarContentType = "text/calendar; charset=utf-8";
    private const string ICalendarFileName = "ecoharmonogram.ics";
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder endpoints) =>
        endpoints
            .MapGet(
                "calendar",
                async Task<Results<FileContentHttpResult, ProblemHttpResult, ValidationProblem>> (
                    [FromServices] Handler handler,
                    [FromServices] IControlledMemoryCache cache,
                    [FromServices] ILogger<Endpoint> logger,
                    [AsParameters] Request request,
                    CancellationToken cancellationToken) =>
                {
                    EcoTelemetry.Tag(EcoTelemetry.Tags.Town, request.TownName);
                    EcoTelemetry.Tag(EcoTelemetry.Tags.Street, request.StreetName);
                    EcoTelemetry.Tag(EcoTelemetry.Tags.HouseNumber, request.HouseNumber);
                    EcoTelemetry.Tag(EcoTelemetry.Tags.Exclude, request.Exclude);
                    EcoTelemetry.Tag(EcoTelemetry.Tags.District, request.District);
                    EcoTelemetry.Tag(EcoTelemetry.Tags.Side, request.Side);

                    var cacheKey = ($"calendar:{request.TownName}:{request.StreetName}:{request.HouseNumber}:" +
                                    $"{NameKey.Of(request.District)}:{NameKey.Of(request.Side)}:{request.Exclude}").ToLowerInvariant();

                    // One upstream round per cold key: concurrent requests for the same address wait for the first.
                    // A failed lookup returns null (not cached) and leaves its result in `failure`.
                    QueryResult? failure = null;
                    var (calendar, hit) = await cache.GetOrCreateAsync(cacheKey, async ct =>
                    {
                        var result = await handler.Handle(request, ct);
                        if (result is not QueryResult.Success success)
                        {
                            failure = result;
                            return null;
                        }

                        var location = $"{request.StreetName} {request.HouseNumber}, {request.TownName}, Poland";
                        var calendarName = $"Harmonogram odpadów – {request.StreetName} {request.HouseNumber}, {request.TownName}";

                        string? icalContent;
                        using (EcoTelemetry.Phase(EcoTelemetry.Phases.BuildCalendar))
                            icalContent = BuildCalendar(success.Entries, location, calendarName);

                        if (icalContent is null)
                        {
                            EcoTelemetry.Fail(EcoTelemetry.Outcomes.SerializeFailed, "Failed to serialize calendar.");
                            failure = new QueryResult.Error("Failed to serialize calendar.");
                            return null;
                        }

                        return new CachedCalendar(icalContent, success.Entries.Count);
                    }, cancellationToken);

                    EcoTelemetry.Tag(EcoTelemetry.Tags.Cache, hit ? "hit" : "miss");

                    if (calendar is not null)
                    {
                        EcoTelemetry.Tag(EcoTelemetry.Tags.ResultsCount, calendar.EntryCount);
                        EcoTelemetry.Outcome(EcoTelemetry.Outcomes.Ok);
                        logger.LogInformation("Calendar {TownName} / {StreetName} {HouseNumber}: {EntryCount} entries, cache {Cache}",
                            request.TownName, request.StreetName, request.HouseNumber, calendar.EntryCount, hit ? "hit" : "miss");

                        return TypedResults.File(
                            System.Text.Encoding.UTF8.GetBytes(calendar.Ical),
                            contentType: ICalendarContentType,
                            fileDownloadName: ICalendarFileName);
                    }

                    logger.LogInformation("Calendar {TownName} / {StreetName} {HouseNumber}: {Result}",
                        request.TownName, request.StreetName, request.HouseNumber, Describe(failure));

                    return failure switch
                    {
                        QueryResult.ValidationFailed failed => TypedResults.ValidationProblem(failed.Errors),
                        QueryResult.NotFound notFound => TypedResults.Problem(detail: notFound.Message, statusCode: StatusCodes.Status400BadRequest),
                        QueryResult.Error error => TypedResults.Problem(detail: error.Message, statusCode: StatusCodes.Status500InternalServerError),
                        _ => TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError)
                    };
                })
            .WithTags("Calendar")
            .WithName("GetEcoHarmonogram")
            .WithDescription("Returns the eco harmonogram collection calendar for a given address in iCalendar format.");

    /// <summary>What is cached per address: the serialized calendar and its entry count (for logs and spans).</summary>
    private sealed record CachedCalendar(string Ical, int EntryCount);

    private static string Describe(QueryResult? result) => result switch
    {
        QueryResult.ValidationFailed failed => "validation failed (" + string.Join(", ", failed.Errors.Keys) + ")",
        QueryResult.NotFound notFound => "not found: " + notFound.Message,
        QueryResult.Error error => "error: " + error.Message,
        _ => "error",
    };

    private const string PolishTimeZone = "Europe/Warsaw";

    private static string? BuildCalendar(List<ScheduleEntry> entries, string location, string calendarName)
    {
        var calendar = new Ical.Net.Calendar();
        calendar.AddTimeZone(new VTimeZone(PolishTimeZone));
        // RFC 7986 NAME + widely-supported X-WR-CALNAME for the display name.
        // Do NOT use calendar.Name — that is the component name (VCALENDAR), not a property.
        calendar.AddProperty("NAME", calendarName);
        calendar.AddProperty("X-WR-CALNAME", calendarName);

        foreach (var entry in entries)
        {
            var end = entry.Date.AddDays(1);
            calendar.Events.Add(new CalendarEvent
            {
                Summary = entry.Title,
                Location = location,
                Start = new CalDateTime(entry.Date.Year, entry.Date.Month, entry.Date.Day),
                End = new CalDateTime(end.Year, end.Month, end.Day),
            });
        }
        return new CalendarSerializer().SerializeToString(calendar);
    }
}
