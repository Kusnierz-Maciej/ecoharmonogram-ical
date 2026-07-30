using EcoHarmonogramCalendar.Api.Infrastructure.Cache;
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
                    [AsParameters] Request request,
                    CancellationToken cancellationToken) =>
                {
                    // Try getting cached result.
                    var cacheKey = $"calendar:{request.TownName}:{request.StreetName}:{request.HouseNumber}:{request.Exclude}".ToLowerInvariant();

                    if (cache.TryGetValue(cacheKey, out string? cachedIcal) && cachedIcal is not null)
                        return TypedResults.File(
                            System.Text.Encoding.UTF8.GetBytes(cachedIcal),
                            contentType: ICalendarContentType,
                            fileDownloadName: ICalendarFileName);

                    // If not cached, handle the request.
                    var result = await handler.Handle(request, cancellationToken);

                    if (result is QueryResult.Success success)
                    {
                        var location = $"{request.StreetName} {request.HouseNumber}, {request.TownName}, Poland";
                        var calendarName = $"Harmonogram odpadów – {request.StreetName} {request.HouseNumber}, {request.TownName}";
                        var icalContent = BuildCalendar(success.Entries, location, calendarName);

                        if (icalContent is null)
                            return TypedResults.Problem(detail: "Failed to serialize calendar.", statusCode: StatusCodes.Status500InternalServerError);

                        cache.Set(cacheKey, icalContent);

                        return TypedResults.File(
                            System.Text.Encoding.UTF8.GetBytes(icalContent),
                            contentType: ICalendarContentType,
                            fileDownloadName: ICalendarFileName);
                    }

                    return result switch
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
