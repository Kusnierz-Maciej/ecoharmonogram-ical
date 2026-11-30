using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Cache;

public class CacheDurationEntry
{
    /// <summary>Cache-key prefix this duration applies to (case-insensitive), e.g. <c>calendar</c>.</summary>
    public string Prefix { get; init; } = string.Empty;

    /// <summary>How long a matching entry is kept. Format <c>d.hh:mm:ss</c>: one day is <c>1.00:00:00</c>.</summary>
    public TimeSpan Duration { get; init; }
}

/// <summary>Binds the <c>Cache</c> section.</summary>
public class CacheSettings
{
    public const string Section = "Cache";

    /// <summary>Duration for keys no <see cref="Durations"/> entry matches. Default one day.</summary>
    public TimeSpan DefaultDuration { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Per-prefix durations; the first matching prefix wins.</summary>
    public List<CacheDurationEntry> Durations { get; init; } = [];
}

/// <summary>
/// Every duration must be positive and at most <see cref="MaxDuration"/>. This catches the <c>TimeSpan</c> trap
/// <c>"24:00:00"</c>, which .NET reads as 24 <em>days</em>, not 24 hours (write <c>1.00:00:00</c>).
/// </summary>
public sealed class CacheSettingsValidator : IValidateOptions<CacheSettings>
{
    public static readonly TimeSpan MaxDuration = TimeSpan.FromDays(7);

    public ValidateOptionsResult Validate(string? name, CacheSettings options)
    {
        var failures = new List<string>();

        if (!IsValid(options.DefaultDuration))
            failures.Add($"Cache:DefaultDuration must be greater than 0 and at most {MaxDuration} (got {options.DefaultDuration}).");

        for (var i = 0; i < options.Durations.Count; i++)
        {
            var entry = options.Durations[i];
            if (string.IsNullOrWhiteSpace(entry.Prefix))
                failures.Add($"Cache:Durations:{i}:Prefix must not be empty.");
            if (!IsValid(entry.Duration))
                failures.Add($"Cache:Durations:{i}:Duration must be greater than 0 and at most {MaxDuration} " +
                             $"(got {entry.Duration}; note \"24:00:00\" means 24 days, write \"1.00:00:00\" for one day).");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool IsValid(TimeSpan duration) => duration > TimeSpan.Zero && duration <= MaxDuration;
}
