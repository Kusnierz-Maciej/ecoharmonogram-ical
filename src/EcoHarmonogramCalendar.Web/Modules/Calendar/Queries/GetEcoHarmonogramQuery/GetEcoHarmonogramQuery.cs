using EcoHarmonogramApiClient;
using EcoHarmonogramApiClient.Models.GetTowns;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace EcoHarmonogramCalendar.Web.Modules.Calendar.Queries.GetEcoHarmonogramQuery;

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

internal record Response(List<ScheduleEntry> Entries);

internal class RequestValidator : AbstractValidator<Request>
{
    public RequestValidator()
    {
        RuleFor(x => x.TownName).NotEmpty();
        RuleFor(x => x.StreetName).NotEmpty();
        RuleFor(x => x.HouseNumber).NotEmpty();
    }
}

internal class Endpoint
{
    public static RouteHandlerBuilder MapEndpoint(IEndpointRouteBuilder endpoints)
    {
        return endpoints
            .MapGet(
                "calendar",
                async Task<Results<Ok<Response>, ProblemHttpResult, ValidationProblem>> (
                    [FromServices] Handler handler,
                    [AsParameters] Request request,
                    CancellationToken cancellationToken)
                    => await handler.Handle(request, cancellationToken))
            .WithTags("Calendar")
            .WithName("GetEcoHarmonogram")
            .WithDescription("Returns the eco harmonogram collection calendar for a given address.");
    }
}

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddGetEcoHarmonogramQuery(this IServiceCollection services)
    {
        services.AddTransient<Handler>();
        services.AddTransient<IValidator<Request>, RequestValidator>();
        return services;
    }

    public static RouteHandlerBuilder MapGetEcoHarmonogramQuery(this IEndpointRouteBuilder endpoints)
    {
        return Endpoint.MapEndpoint(endpoints);
    }
}

internal class Handler
{
    private static readonly StringComparer CultureIgnoreCase = StringComparer.CurrentCultureIgnoreCase;

    private readonly IValidator<Request> _validator;
    private readonly IEcoHarmonogramApi _api;

    public Handler(IValidator<Request> validator, IEcoHarmonogramApi api)
    {
        _validator = validator;
        _api = api;
    }

    public async Task<Results<Ok<Response>, ProblemHttpResult, ValidationProblem>> Handle(
        Request request, CancellationToken cancellationToken = default)
    {
        var validationResult = await _validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
            return TypedResults.ValidationProblem(validationResult.ToDictionary());

        // Step 1: Find town
        var townsResponse = await _api.GetTownsAsync(
            new() { TownName = request.TownName }, cancellationToken);

        var matchingTowns = townsResponse.Towns
            .Where(t => CultureIgnoreCase.Equals(t.Name, request.TownName))
            .ToList();

        if (matchingTowns.Count == 0)
            return Problem(StatusCodes.Status400BadRequest,
                $"No town found with name '{request.TownName}'.");
        if (matchingTowns.Count > 1)
            return Problem(StatusCodes.Status400BadRequest,
                $"Multiple towns found with name '{request.TownName}'. Please be more specific.");

        var town = matchingTowns.Single();

        // Step 2: Get active schedule period (newest changeDate encapsulating today)
        var periodsResponse = await _api.GetSchedulePeriodsAsync(
            new() { TownId = town.Id }, cancellationToken);

        var today = DateOnly.FromDateTime(DateTime.Now);

        var period = periodsResponse.SchedulePeriods
            .Where(p => DateOnly.Parse(p.StartDate) <= today && DateOnly.Parse(p.EndDate) >= today)
            .OrderByDescending(p => DateTime.Parse(p.ChangeDate))
            .FirstOrDefault();

        if (period is null)
            return Problem(StatusCodes.Status400BadRequest,
                "No active schedule period found for the current date.");

        // Step 3: Get street
        var streetsResponse = await _api.GetStreetsAsync(new()
        {
            TownId = town.Id,
            SchedulePeriodId = period.Id,
            StreetName = request.StreetName,
            Number = request.HouseNumber
        }, cancellationToken);

        if (streetsResponse.Streets.Count == 0)
            return Problem(StatusCodes.Status400BadRequest,
                $"No street found matching '{request.StreetName} {request.HouseNumber}'.");
        if (streetsResponse.Streets.Count > 1)
            return Problem(StatusCodes.Status400BadRequest,
                $"Multiple streets found matching '{request.StreetName} {request.HouseNumber}'. Please be more specific.");

        var street = streetsResponse.Streets.Single();

        // Step 4: Get schedules and map to ScheduleEntry
        var schedulesResponse = await _api.GetSchedulesAsync(new()
        {
            StreetId = street.Id,
            SchedulePeriodId = period.Id
        }, cancellationToken);

        var excludedNames = (request.Exclude ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(CultureIgnoreCase);

        var descriptionById = schedulesResponse.ScheduleDescription
            .ToDictionary(d => d.Id);

        var entries = schedulesResponse.Schedules
            .Where(schedule => descriptionById.TryGetValue(schedule.ScheduleDescriptionId, out var description)
                        && !excludedNames.Contains(description.Name))
            .SelectMany(schedule =>
            {
                var description = descriptionById[schedule.ScheduleDescriptionId];
                return schedule.Days
                    .Select(day => new ScheduleEntry(
                        new DateOnly(schedule.Year, schedule.Month, day),
                        description.Name));
            })
            .OrderBy(e => e.Date)
            .ToList();

        return TypedResults.Ok(new Response(entries));
    }

    private static ProblemHttpResult Problem(int statusCode, string detail) =>
        TypedResults.Problem(detail: detail, statusCode: statusCode);
}
