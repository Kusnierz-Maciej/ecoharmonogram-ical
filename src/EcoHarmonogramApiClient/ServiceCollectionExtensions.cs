using Microsoft.Extensions.DependencyInjection;
using Refit;

namespace EcoHarmonogramApiClient;

public static class ServiceCollectionExtensions
{
    private const string DefaultBaseUrl = "https://www.ecoharmonogram.pl/";

    public static IServiceCollection AddEcoHarmonogramApiClient(this IServiceCollection services)
        => services.AddEcoHarmonogramApiClient(client => client.BaseAddress = new Uri(DefaultBaseUrl));

    public static IServiceCollection AddEcoHarmonogramApiClient(
        this IServiceCollection services,
        Action<HttpClient> configureClient)
    {
        services
            .AddRefitClient<IEcoHarmonogramApi>()
            .ConfigureHttpClient(configureClient);

        return services;
    }
}
