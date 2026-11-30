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

    /// <summary>
    /// Registers <see cref="IEcoHarmonogramApi"/> behind the shared <see cref="EcoHarmonogramRateLimiter"/>.
    /// The limit uses <see cref="EcoHarmonogramRateLimitOptions"/> defaults; bind the <c>RateLimit</c> section onto
    /// those options to change them (validated at start).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureClient">
    /// Optional hook run last on the client builder, so handlers it adds sit <b>innermost</b> (after the rate
    /// limiter): the sandbox attaches its dumping handler here and sees each physical send.
    /// </param>
    public static IServiceCollection AddEcoHarmonogramApiClient(
        this IServiceCollection services,
        Action<IHttpClientBuilder>? configureClient = null)
    {
        services.AddOptions<EcoHarmonogramRateLimitOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor
            .Singleton<IValidateOptions<EcoHarmonogramRateLimitOptions>, EcoHarmonogramRateLimitOptionsValidator>());
        services.TryAddSingleton<EcoHarmonogramRateLimiter>();

        var builder = services
            .AddRefitClient<IEcoHarmonogramApi>(settings: null, httpClientName: HttpClientName)
            .ConfigureHttpClient(client => client.BaseAddress = new Uri(DefaultBaseUrl));

        // Outermost handler: a call waits for a token before anything else happens.
        builder.AddResilienceHandler(RateLimitPipeline, (pipeline, context) =>
            pipeline.AddRateLimiter(context.ServiceProvider.GetRequiredService<EcoHarmonogramRateLimiter>().Limiter));

        // The API's only error signal is an empty 200 body: name it before Refit fails to deserialize it.
        services.TryAddTransient<EmptyResponseHandler>();
        builder.AddHttpMessageHandler<EmptyResponseHandler>();

        configureClient?.Invoke(builder);

        return services;
    }
}
