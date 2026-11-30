using EcoHarmonogramCalendar.Api.Modules.Calendar.Queries.GetEcoHarmonogramQuery;
using EcoHarmonogramCalendar.Api.Security;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar;

public static class CalendarModule
{
    public static IServiceCollection AddCalendarModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<CalendarSettings>().Bind(configuration.GetSection(CalendarSettings.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<CalendarSettings>, CalendarSettingsValidator>();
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
