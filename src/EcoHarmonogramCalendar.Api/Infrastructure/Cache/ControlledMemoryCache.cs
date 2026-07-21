using Microsoft.Extensions.Caching.Memory;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Cache;

public class ControlledMemoryCache : IControlledMemoryCache
{
    private static readonly TimeSpan DefaultDuration = TimeSpan.FromHours(24);

    private readonly IMemoryCache _cache;
    private readonly ICacheDurationResolver _resolver;

    public ControlledMemoryCache(IMemoryCache cache, ICacheDurationResolver resolver)
    {
        _cache = cache;
        _resolver = resolver;
    }

    public bool TryGetValue<T>(string key, out T? value)
        => _cache.TryGetValue(key, out value);

    public void Set<T>(string key, T value)
    {
        var duration = _resolver.Resolve(key, DefaultDuration);
        _cache.Set(key, value, duration);
    }
}
