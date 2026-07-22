using Microsoft.AspNetCore.HttpLogging;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Logging;

public static class LoggingServiceCollectionExtensions
{
    public static IServiceCollection AddRequestLogging(this IServiceCollection services)
    {
        services.AddHttpLogging(options =>
        {
            options.LoggingFields =
                HttpLoggingFields.RequestMethod
                | HttpLoggingFields.RequestPath
                | HttpLoggingFields.RequestQuery
                | HttpLoggingFields.ResponseStatusCode
                | HttpLoggingFields.Duration;
        });

        services.AddHttpLoggingInterceptor<ApiKeyRedactingHttpLoggingInterceptor>();

        return services;
    }
}
