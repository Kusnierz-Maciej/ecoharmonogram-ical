using EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;
using EcoHarmonogramCalendar.Api.Security;
using FluentValidation;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar;

public static class CalendarModule
{
    public static IServiceCollection AddCalendarModule(this IServiceCollection services)
    {
        services.AddTransient<Handler>();
        services.AddTransient<IValidator<Request>, RequestValidator>();
        return services;
    }

    public static IEndpointRouteBuilder MapCalendarModule(this IEndpointRouteBuilder app)
    {
        Queries.GetEcoHarmonogramQuery.Endpoint.Map(app).AddEndpointFilter<ApiKeyEndpointFilter>();
        return app;
    }
}
