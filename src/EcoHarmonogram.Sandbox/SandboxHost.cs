using EcoHarmonogram.Sandbox.Dumping;
using EcoHarmonogramApiClient;
using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogram.Sandbox;

/// <summary>
/// Builds the sandbox DI container: the real ecoharmonogram.pl client (same handler chain as the app, rate limit
/// included) plus the innermost <see cref="DumpingHttpHandler"/>. The API is public: no credentials.
/// </summary>
/// <remarks>
/// Scenarios that need a request the typed client can't express (unknown actions, POST bodies, missing parameters)
/// use <see cref="IHttpClientFactory.CreateClient(string)"/> with <see cref="ServiceCollectionExtensions.HttpClientName"/>:
/// the same named client, so the same base address, rate limit and dump handler.
/// </remarks>
public static class SandboxHost
{
    public static ServiceProvider Build(DumpRun run)
    {
        var services = new ServiceCollection();
        services.AddLogging();

        services.AddSingleton(run);
        services.AddTransient<DumpingHttpHandler>();
        services.AddEcoHarmonogramApiClient(client => client.AddHttpMessageHandler<DumpingHttpHandler>());

        return services.BuildServiceProvider();
    }
}
