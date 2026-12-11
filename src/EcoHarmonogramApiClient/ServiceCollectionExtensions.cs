using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Refit;

namespace EcoHarmonogramApiClient;

public static class ServiceCollectionExtensions
{
    private const string DefaultBaseUrl = "https://www.ecoharmonogram.pl/";
    private const string ResiliencePipeline = "ecoharmonogram-resilience";

    /// <summary>
    /// Named HttpClient, so its logs read <c>System.Net.Http.HttpClient.EcoHarmonogram.*</c> instead of the generated
    /// Refit type name.
    /// </summary>
    public const string HttpClientName = "EcoHarmonogram";

    /// <summary>
    /// Registers <see cref="IEcoHarmonogramApi"/> behind the shared <see cref="EcoHarmonogramRateLimiter"/>, with
    /// per-attempt timeouts and retries (<see cref="EcoHarmonogramResilience.Default"/>).
    /// The limit uses <see cref="EcoHarmonogramRateLimitOptions"/> defaults; bind the <c>RateLimit</c> section onto
    /// those options to change them (validated at start).
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="configureClient">
    /// Optional hook run last on the client builder, so handlers it adds sit <b>innermost</b> (after the rate
    /// limiter and retries): the sandbox attaches its dumping handler here and sees each physical send, every retry
    /// attempt included.
    /// </param>
    public static IServiceCollection AddEcoHarmonogramApiClient(
        this IServiceCollection services,
        Action<IHttpClientBuilder>? configureClient = null) =>
        services.AddEcoHarmonogramApiClient(EcoHarmonogramResilience.Default, configureClient);

    /// <summary>The same, with other timings: offline tests use short ones.</summary>
    internal static IServiceCollection AddEcoHarmonogramApiClient(
        this IServiceCollection services,
        EcoHarmonogramResilience resilience,
        Action<IHttpClientBuilder>? configureClient = null)
    {
        services.AddOptions<EcoHarmonogramRateLimitOptions>().ValidateOnStart();
        services.TryAddEnumerable(ServiceDescriptor
            .Singleton<IValidateOptions<EcoHarmonogramRateLimitOptions>, EcoHarmonogramRateLimitOptionsValidator>());
        services.TryAddSingleton<EcoHarmonogramRateLimiter>();

        var builder = services
            .AddRefitClient<IEcoHarmonogramApi>(settings: null, httpClientName: HttpClientName)
            .ConfigureHttpClient(client => client.BaseAddress = new Uri(DefaultBaseUrl));

        // Outermost handler, in this order: retry (backoff with jitter) → rate limiter (every attempt, retries
        // included, waits for a token) → per-attempt timeout (covers the body read: EmptyResponseHandler, inside it,
        // buffers the whole body). Retry-After is ignored so a header can't stretch a call past the 10 s worst case.
        builder.AddResilienceHandler(ResiliencePipeline, (pipeline, context) => pipeline
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = resilience.MaxRetryAttempts,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = resilience.RetryDelay,
                MaxDelay = resilience.MaxRetryDelay,
                ShouldRetryAfterHeader = false,
            })
            .AddRateLimiter(context.ServiceProvider.GetRequiredService<EcoHarmonogramRateLimiter>().Limiter)
            .AddTimeout(resilience.AttemptTimeout));

        // The API's only error signal is an empty 200 body: name it before Refit fails to deserialize it.
        services.TryAddTransient<EmptyResponseHandler>();
        builder.AddHttpMessageHandler<EmptyResponseHandler>();

        configureClient?.Invoke(builder);

        return services;
    }
}
