using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramApiClient;

/// <summary>Binds the <c>RateLimit</c> section: the client-side limit on every ecoharmonogram.pl call.</summary>
public sealed class EcoHarmonogramRateLimitOptions
{
    public const string Section = "RateLimit";

    /// <summary>Burst size: calls allowed back to back before throttling. Default 15.</summary>
    public int TokenLimit { get; set; } = 15;

    /// <summary>One more call is allowed per period once the burst is used. Default 0.5 s (2 calls/s).</summary>
    public TimeSpan ReplenishmentPeriod { get; set; } = TimeSpan.FromMilliseconds(500);
}

/// <summary>Positive, sane values only: a typo must not disable the limit or stall every call.</summary>
public sealed class EcoHarmonogramRateLimitOptionsValidator : IValidateOptions<EcoHarmonogramRateLimitOptions>
{
    public ValidateOptionsResult Validate(string? name, EcoHarmonogramRateLimitOptions options)
    {
        var failures = new List<string>();
        if (options.TokenLimit is < 1 or > 1000)
            failures.Add($"RateLimit:TokenLimit must be between 1 and 1000 (got {options.TokenLimit}).");
        if (options.ReplenishmentPeriod <= TimeSpan.Zero || options.ReplenishmentPeriod > TimeSpan.FromMinutes(1))
            failures.Add($"RateLimit:ReplenishmentPeriod must be greater than 0 and at most 00:01:00 (got {options.ReplenishmentPeriod}).");
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

/// <summary>
/// Client-side rate limit shared by every ecoharmonogram.pl call, so the process as a whole never hammers the
/// backend. Token bucket: a burst of up to <see cref="EcoHarmonogramRateLimitOptions.TokenLimit"/> calls, then one
/// call per <see cref="EcoHarmonogramRateLimitOptions.ReplenishmentPeriod"/>. Calls over the limit queue (FIFO)
/// rather than fail, so callers just slow down. Singleton.
/// </summary>
/// <remarks>One uncached calendar request makes 4 calls (towns, periods, streets, schedules).</remarks>
public sealed class EcoHarmonogramRateLimiter(IOptions<EcoHarmonogramRateLimitOptions> options) : IDisposable
{
    public EcoHarmonogramRateLimitOptions Options { get; } = options.Value;

    public RateLimiter Limiter { get; } = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
    {
        TokenLimit = options.Value.TokenLimit,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = options.Value.ReplenishmentPeriod,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        QueueLimit = int.MaxValue,
        AutoReplenishment = true,
    });

    public void Dispose() => Limiter.Dispose();
}
