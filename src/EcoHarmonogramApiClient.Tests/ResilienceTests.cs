using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Polly.Timeout;

namespace EcoHarmonogramApiClient.Tests;

/// <summary>
/// Offline: the client's handler chain (retry → rate limiter → per-attempt timeout → empty-response handler) against a
/// scripted server. A hung or failing attempt is retried with a short backoff, a bad request (empty 200, 4xx) is not,
/// and the production timings never let one call spend more than 10 s on ecoharmonogram.pl.
/// </summary>
public class ResilienceTests
{
    /// <summary>Short timings with the production shape: 3 attempts, so the tests take well under a second.</summary>
    private static readonly EcoHarmonogramResilience Fast = new(
        MaxRetryAttempts: 2,
        AttemptTimeout: TimeSpan.FromMilliseconds(200),
        RetryDelay: TimeSpan.FromMilliseconds(20),
        MaxRetryDelay: TimeSpan.FromMilliseconds(40));

    private const string Url = "api/api.php?action=getTowns&townName=x";

    [Test]
    public async Task Default_worst_case_is_at_most_10_seconds()
    {
        var d = EcoHarmonogramResilience.Default;
        await Assert.That(d.WorstCase).IsLessThanOrEqualTo(TimeSpan.FromSeconds(10));
        await Assert.That(d.MaxRetryAttempts).IsGreaterThanOrEqualTo(1);
        // The largest answer (all ~7,000 towns, 1.3 MB) took under 1 s on 2026-12-11: an attempt must fit it.
        await Assert.That(d.AttemptTimeout).IsGreaterThanOrEqualTo(TimeSpan.FromSeconds(2));
    }

    [Test]
    public async Task Hung_attempt_times_out_and_the_retry_succeeds()
    {
        var server = new ScriptedServer(Hang, Ok);

        var response = await Client(server).GetAsync(Url);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(server.Calls).IsEqualTo(2);
    }

    [Test]
    public async Task Server_errors_and_network_failures_are_retried()
    {
        var server = new ScriptedServer(Status(HttpStatusCode.ServiceUnavailable), NetworkFailure, Ok);

        var response = await Client(server).GetAsync(Url);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(server.Calls).IsEqualTo(3);
    }

    [Test]
    public async Task Every_attempt_hanging_fails_with_a_timeout_after_three_attempts()
    {
        var server = new ScriptedServer(Hang, Hang, Hang, Ok);
        var sw = Stopwatch.StartNew();

        await Assert.ThrowsAsync<TimeoutRejectedException>(() => Client(server).GetAsync(Url));
        sw.Stop();

        await Assert.That(server.Calls).IsEqualTo(3);
        await Assert.That(sw.Elapsed).IsLessThan(Fast.WorstCase + TimeSpan.FromSeconds(1));
    }

    [Test]
    public async Task Persistent_server_error_returns_the_last_response_after_three_attempts()
    {
        var server = new ScriptedServer(Status(HttpStatusCode.BadGateway));

        var response = await Client(server).GetAsync(Url);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.BadGateway);
        await Assert.That(server.Calls).IsEqualTo(3);
    }

    [Test]
    public async Task Empty_response_is_not_retried()
    {
        // The API's answer to a bad request (docs/API-NOTES.md, "Errors"): asking again gives the same answer.
        var server = new ScriptedServer(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([0xEF, 0xBB, 0xBF]),
        }));

        await Assert.ThrowsAsync<EcoHarmonogramEmptyResponseException>(() => Client(server).GetAsync(Url));
        await Assert.That(server.Calls).IsEqualTo(1);
    }

    [Test]
    public async Task Client_errors_are_not_retried()
    {
        var server = new ScriptedServer(Status(HttpStatusCode.NotFound));

        var response = await Client(server).GetAsync(Url);

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(server.Calls).IsEqualTo(1);
    }

    private static HttpClient Client(ScriptedServer server)
    {
        var services = new ServiceCollection();
        services.AddEcoHarmonogramApiClient(Fast, client => client.ConfigurePrimaryHttpMessageHandler(() => server));
        return services.BuildServiceProvider()
            .GetRequiredService<IHttpClientFactory>()
            .CreateClient(ServiceCollectionExtensions.HttpClientName);
    }

    private static async Task<HttpResponseMessage> Hang(CancellationToken ct)
    {
        await Task.Delay(Timeout.Infinite, ct);
        throw new UnreachableException();
    }

    private static Task<HttpResponseMessage> Ok(CancellationToken _) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });

    private static Task<HttpResponseMessage> NetworkFailure(CancellationToken _) =>
        throw new HttpRequestException("Connection reset by peer");

    private static Func<CancellationToken, Task<HttpResponseMessage>> Status(HttpStatusCode status) =>
        _ => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent("error") });

    /// <summary>Answers the n-th call with the n-th step; the last step repeats.</summary>
    private sealed class ScriptedServer(params Func<CancellationToken, Task<HttpResponseMessage>>[] steps) : HttpMessageHandler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var n = Interlocked.Increment(ref _calls);
            return steps[Math.Min(n, steps.Length) - 1](cancellationToken);
        }
    }
}
