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
}

internal record Response();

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
                async Task<Results<Ok<Response>, ValidationProblem>> (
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
    private readonly IValidator<Request> _validator;

    public Handler(IValidator<Request> validator)
    {
        _validator = validator;
    }

    public async Task<Results<Ok<Response>, ValidationProblem>> Handle(Request request, CancellationToken cancellationToken = default)
    {
        var validationResult = await _validator.ValidateAsync(request, cancellationToken);
        if (!validationResult.IsValid)
        {
            return TypedResults.ValidationProblem(validationResult.ToDictionary());
        }

        return TypedResults.Ok(new Response());
    }
}
