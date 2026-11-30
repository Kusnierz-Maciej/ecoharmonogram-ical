using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramApiClient.Tests;

/// <summary>Offline: the outbound limit is a burst of 15, then 2 calls/s, and over-limit calls queue instead of failing.</summary>
public class RateLimiterTests
{
    [Test]
    public async Task Defaults_are_15_burst_and_half_second_period()
    {
        var defaults = new EcoHarmonogramRateLimitOptions();
        await Assert.That(defaults.TokenLimit).IsEqualTo(15);
        await Assert.That(defaults.ReplenishmentPeriod).IsEqualTo(TimeSpan.FromMilliseconds(500));
    }

    [Test]
    public async Task Burst_up_to_TokenLimit_is_immediate_then_calls_queue()
    {
        var options = new EcoHarmonogramRateLimitOptions();
        using var limiter = new EcoHarmonogramRateLimiter(Options.Create(options));

        for (var i = 0; i < options.TokenLimit; i++)
        {
            using var lease = limiter.Limiter.AttemptAcquire();
            await Assert.That(lease.IsAcquired).IsTrue();
        }

        // Bucket empty: an immediate attempt fails, but an awaited acquire queues until a token refills.
        using (var rejected = limiter.Limiter.AttemptAcquire())
            await Assert.That(rejected.IsAcquired).IsFalse();

        var sw = Stopwatch.StartNew();
        using var queued = await limiter.Limiter.AcquireAsync();
        sw.Stop();

        await Assert.That(queued.IsAcquired).IsTrue();
        await Assert.That(sw.Elapsed).IsLessThan(options.ReplenishmentPeriod * 4);
    }

    [Test]
    [Arguments(0, 500)]
    [Arguments(1001, 500)]
    [Arguments(15, 0)]
    [Arguments(15, 120_000)]
    public async Task Validator_rejects_nonsense(int tokenLimit, int periodMs) =>
        await Assert.That(new EcoHarmonogramRateLimitOptionsValidator().Validate(null, new EcoHarmonogramRateLimitOptions
        {
            TokenLimit = tokenLimit, ReplenishmentPeriod = TimeSpan.FromMilliseconds(periodMs),
        }).Failed).IsTrue();

    [Test]
    public async Task Validator_accepts_defaults() =>
        await Assert.That(new EcoHarmonogramRateLimitOptionsValidator()
            .Validate(null, new EcoHarmonogramRateLimitOptions()).Succeeded).IsTrue();
}
