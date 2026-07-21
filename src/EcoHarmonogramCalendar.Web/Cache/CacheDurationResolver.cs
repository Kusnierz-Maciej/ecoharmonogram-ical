using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Web.Cache;

public interface ICacheDurationResolver
{
    TimeSpan Resolve(string cacheKey, TimeSpan fallback);
}

public class CacheDurationResolver : ICacheDurationResolver
{
    private readonly CacheSettings _settings;

    public CacheDurationResolver(IOptions<CacheSettings> settings)
    {
        _settings = settings.Value;
    }

    public TimeSpan Resolve(string cacheKey, TimeSpan fallback)
    {
        var match = _settings.Durations
            .FirstOrDefault(e => cacheKey.StartsWith(e.Prefix, StringComparison.OrdinalIgnoreCase));

        return match is not null ? match.Duration : fallback;
    }
}
