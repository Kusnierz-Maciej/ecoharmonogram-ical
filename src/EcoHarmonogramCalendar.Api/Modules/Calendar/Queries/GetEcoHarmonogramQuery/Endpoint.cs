using EcoHarmonogramCalendar.Api.Infrastructure.Cache;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using Ical.Net.Serialization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;

internal record Request
{
    [FromQuery]
    public required string TownName { get; init; }

    [FromQuery]
    public required string StreetName { get; init; }

    [FromQuery]
    public required string HouseNumber { get; init; }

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
    private static readonly TimeSpan DefaultCacheDuration = TimeSpan.FromHours(24);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder endpoints) =>
        endpoints
            .MapGet(
                "calendar",
                async Task<Results<FileContentHttpResult, ProblemHttpResult, ValidationProblem>> (
                    [FromServices] Handler handler,
                    [FromServices] IMemoryCache cache,
                    [FromServices] ICacheDurationResolver cacheDurationResolver,
                    [AsParameters] Request request,
                    CancellationToken cancellationToken) =>
                {
                    var cacheKey = $"calendar:{request.TownName}:{request.StreetName}:{request.HouseNumber}:{request.Exclude}".ToLowerInvariant();

                    if (cache.TryGetValue(cacheKey, out string? cachedIcal) && cachedIcal is not null)
                        return TypedResults.File(
                            System.Text.Encoding.UTF8.GetBytes(cachedIcal),
                            contentType: "text/calendar; charset=utf-8",
                            fileDownloadName: "ecoharmonogram.ics");

                    var result = await handler.Handle(request, cancellationToken);

                    return result switch
                    {
                        QueryResult.Success success => BuildIcalResponse(success, request, cacheKey, cache, cacheDurationResolver),
                        QueryResult.ValidationFailed failed => TypedResults.ValidationProblem(failed.Errors),
                        QueryResult.NotFound notFound => TypedResults.Problem(detail: notFound.Message, statusCode: StatusCodes.Status400BadRequest),
                        QueryResult.Error error => TypedResults.Problem(detail: error.Message, statusCode: StatusCodes.Status500InternalServerError),
                        _ => TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError)
                    };
                })
            .WithTags("Calendar")
            .WithName("GetEcoHarmonogram")
            .WithDescription("Returns the eco harmonogram collection calendar for a given address in iCalendar format.");

    private static Results<FileContentHttpResult, ProblemHttpResult, ValidationProblem> BuildIcalResponse(
        QueryResult.Success success, Request request,
        string cacheKey, IMemoryCache cache, ICacheDurationResolver cacheDurationResolver)
    {
        var location = $"{request.StreetName} {request.HouseNumber}, {request.TownName}, Poland";
        var icalContent = BuildCalendar(success.Entries, location);

        if (icalContent is null)
            return TypedResults.Problem(detail: "Failed to serialize calendar.", statusCode: StatusCodes.Status500InternalServerError);

        var duration = cacheDurationResolver.Resolve(cacheKey, DefaultCacheDuration);
        cache.Set(cacheKey, icalContent, duration);

        return TypedResults.File(
            System.Text.Encoding.UTF8.GetBytes(icalContent),
            contentType: "text/calendar; charset=utf-8",
            fileDownloadName: "ecoharmonogram.ics");
    }

    private static string? BuildCalendar(List<ScheduleEntry> entries, string location)
    {
        var calendar = new Ical.Net.Calendar();
        foreach (var entry in entries)
        {
            calendar.Events.Add(new CalendarEvent
            {
                Summary = entry.Title,
                Location = location,
                Start = new CalDateTime(entry.Date.Year, entry.Date.Month, entry.Date.Day),
            });
        }
        return new CalendarSerializer().SerializeToString(calendar);
    }
}
