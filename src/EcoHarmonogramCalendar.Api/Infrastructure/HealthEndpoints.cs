using EcoHarmonogramApiClient;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace EcoHarmonogramCalendar.Api.Infrastructure;

/// <summary>
/// Health endpoints, following the current .NET (Aspire service defaults) convention:
/// <list type="bullet">
/// <item><c>/alive</c>: liveness, the process answers; no upstream calls. Used by the Docker <c>healthcheck:</c>.</item>
/// <item><c>/health</c>: readiness, also checks that ecoharmonogram.pl answers (result cached, see
/// <see cref="EcoHarmonogramHealthCheck"/>). For manual checks or an uptime monitor, not for Docker, so an upstream
/// outage doesn't mark the container unhealthy.</item>
/// </list>
/// Both are public (no <c>apiKey</c>), left out of tracing, and their request log lines are dropped.
/// </summary>
public static class HealthEndpoints
{
    public const string AlivePath = "/alive";
    public const string HealthPath = "/health";
    private const string LiveTag = "live";

    public static IServiceCollection AddHealthEndpoints(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<EcoHarmonogramHealthCheck>();
        services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), [LiveTag])
            .AddCheck<EcoHarmonogramHealthCheck>("ecoharmonogram");
        return services;
    }

    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks(AlivePath, new HealthCheckOptions { Predicate = r => r.Tags.Contains(LiveTag) });
        app.MapHealthChecks(HealthPath);
        return app;
    }
}

/// <summary>
/// ecoharmonogram.pl answers a small <c>getTowns</c> query. The result is cached for <see cref="CacheFor"/>, so
/// frequent probes don't use up the outbound rate limit.
/// </summary>
internal sealed class EcoHarmonogramHealthCheck(IServiceScopeFactory scopes, TimeProvider time) : IHealthCheck
{
    internal static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);
    private const string ProbeTownName = "Tarnowskie Góry";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private (DateTimeOffset At, HealthCheckResult Result)? _last;

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_last is { } last && time.GetUtcNow() - last.At < CacheFor)
                return last.Result;

            HealthCheckResult result;
            try
            {
                using var scope = scopes.CreateScope();
                var api = scope.ServiceProvider.GetRequiredService<IEcoHarmonogramApi>();
                var response = await api.GetTownsAsync(new() { TownName = ProbeTownName }, cancellationToken);
                result = response.Towns.Count > 0
                    ? HealthCheckResult.Healthy("ecoharmonogram.pl answers.")
                    : HealthCheckResult.Degraded($"ecoharmonogram.pl answers, but finds no town '{ProbeTownName}'.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                result = HealthCheckResult.Unhealthy("ecoharmonogram.pl does not answer.", ex);
            }

            _last = (time.GetUtcNow(), result);
            return result;
        }
        finally
        {
            _gate.Release();
        }
    }
}
