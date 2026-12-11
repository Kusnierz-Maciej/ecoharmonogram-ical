namespace EcoHarmonogramApiClient;

/// <summary>
/// Timeouts and retries for ecoharmonogram.pl calls. Every call is a read-only GET, so retrying is safe. A hung
/// response used to hold a call for HttpClient's 100 s default (nightly run of 2026-12-11: one <c>getStreets</c>
/// never answered); now each attempt has <see cref="AttemptTimeout"/>, and a timeout, network error, 5xx, 408 or 429
/// is retried after a short exponential backoff with jitter. An empty 200 (<see cref="EcoHarmonogramEmptyResponseException"/>)
/// is the API's answer to a bad request and is not retried.
/// </summary>
/// <remarks>
/// <see cref="WorstCase"/>, every attempt timing out plus the longest backoffs, is at most 10 s. Waiting for a
/// rate-limit token is not counted: that is our own throttle, and each retry takes a token like any other call.
/// </remarks>
internal sealed record EcoHarmonogramResilience(
    int MaxRetryAttempts,
    TimeSpan AttemptTimeout,
    TimeSpan RetryDelay,
    TimeSpan MaxRetryDelay)
{
    /// <summary>3 attempts of 3 s each, backoff from 0.25 s capped at 0.5 s: worst case 3 × 3 s + 2 × 0.5 s = 10 s.</summary>
    public static EcoHarmonogramResilience Default { get; } = new(
        MaxRetryAttempts: 2,
        AttemptTimeout: TimeSpan.FromSeconds(3),
        RetryDelay: TimeSpan.FromMilliseconds(250),
        MaxRetryDelay: TimeSpan.FromMilliseconds(500));

    /// <summary>The longest one call can spend on ecoharmonogram.pl before failing, rate-limit waits aside.</summary>
    public TimeSpan WorstCase => AttemptTimeout * (MaxRetryAttempts + 1) + MaxRetryDelay * MaxRetryAttempts;
}
