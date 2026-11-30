using EcoHarmonogramApiClient;
using EcoHarmonogramCalendar.Api.Infrastructure.Cache;
using EcoHarmonogramCalendar.Api.Infrastructure.Logging;
using EcoHarmonogramCalendar.Api.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SecuritySettings>().Bind(configuration.GetSection("Security")).ValidateOnStart();
        services.AddSingleton<IValidateOptions<SecuritySettings>, SecuritySettingsValidator>();
        services.AddSingleton<ApiKeyRedactor>();

        services.AddOptions<CacheSettings>().Bind(configuration.GetSection(CacheSettings.Section)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<CacheSettings>, CacheSettingsValidator>();
        services.AddMemoryCache();
        services.AddSingleton<ICacheDurationResolver, CacheDurationResolver>();
        services.AddTransient<IControlledMemoryCache, ControlledMemoryCache>();

        // Outbound limit on ecoharmonogram.pl calls (the limiter itself is registered with the API client).
        services.AddOptions<EcoHarmonogramRateLimitOptions>()
            .Bind(configuration.GetSection(EcoHarmonogramRateLimitOptions.Section));

        services.AddHealthEndpoints();
        return services;
    }
}
