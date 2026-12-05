using EcoHarmonogramApiClient;
using EcoHarmonogramIcal.Infrastructure.Cache;
using EcoHarmonogramIcal.Infrastructure.Logging;
using EcoHarmonogramIcal.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramIcal.Infrastructure;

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
