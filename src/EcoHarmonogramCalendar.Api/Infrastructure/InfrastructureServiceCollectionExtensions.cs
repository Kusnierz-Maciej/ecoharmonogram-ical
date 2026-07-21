using EcoHarmonogramCalendar.Api.Infrastructure.Cache;
using EcoHarmonogramCalendar.Api.Infrastructure.Security;

namespace EcoHarmonogramCalendar.Api.Infrastructure;

public static class InfrastructureServiceCollectionExtensions
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SecuritySettings>(configuration.GetSection("Security"));
        services.Configure<CacheSettings>(configuration.GetSection("Cache"));
        services.AddMemoryCache();
        services.AddSingleton<ICacheDurationResolver, CacheDurationResolver>();
        services.AddTransient<IControlledMemoryCache, ControlledMemoryCache>();
        return services;
    }
}
