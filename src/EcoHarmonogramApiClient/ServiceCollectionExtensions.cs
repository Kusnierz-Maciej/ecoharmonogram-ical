using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Polly;
using Refit;

namespace EcoHarmonogramApiClient;

public static class ServiceCollectionExtensions
{
    private const string DefaultBaseUrl = "https://www.ecoharmonogram.pl/";
    private const string RateLimitPipeline = "ecoharmonogram-rate-limit";

    /// <summary>
    /// Named HttpClient, so its logs read <c>System.Net.Http.HttpClient.EcoHarmonogram.*</c> instead of the generated
    /// Refit type name.
    /// </summary>
    public const string HttpClientName = "EcoHarmonogram";

    public static IServiceCollection AddEcoHarmonogramApiClient(this IServiceCollection services)
        => services.AddEcoHarmonogramApiClient(client => client.BaseAddress = new Uri(DefaultBaseUrl));

    /// <summary>
    /// Registers <see cref="IEcoHarmonogramApi"/> behind the shared <see cref="EcoHarmonogramRateLimiter"/>.
    /// The limit uses <see cref="EcoHarmonogramRateLimitOptions"/> defaults; bind the <c>RateLimit</c> section onto
    /// those options to change them (validated at start).
    /// </summary>
    public static IServiceCollection AddEcoHarmonogramApiClient(
        this IServiceCollection services,
        Action<HttpClient> configureClient)
    {
        services.AddOptions<EcoHarmonogramRateLimitOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor
            .Singleton<IValidateOptions<EcoHarmonogramRateLimitOptions>, EcoHarmonogramRateLimitOptionsValidator>());
        services.TryAddSingleton<EcoHarmonogramRateLimiter>();

        services
            .AddRefitClient<IEcoHarmonogramApi>(settings: null, httpClientName: HttpClientName)
            .ConfigureHttpClient(configureClient)
            // Outermost handler: a call waits for a token before anything else happens.
            .AddResilienceHandler(RateLimitPipeline, (pipeline, context) =>
                pipeline.AddRateLimiter(context.ServiceProvider.GetRequiredService<EcoHarmonogramRateLimiter>().Limiter));

        return services;
    }
}
