using System.Collections.Concurrent;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Cache;

public class ControlledMemoryCache : IControlledMemoryCache
{
    // Shared across instances (this class is transient): one gate per key being created right now.
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new();

    private readonly IMemoryCache _cache;
    private readonly ICacheDurationResolver _resolver;
    private readonly TimeSpan _defaultDuration;

    public ControlledMemoryCache(IMemoryCache cache, ICacheDurationResolver resolver, IOptions<CacheSettings> settings)
    {
        _cache = cache;
        _resolver = resolver;
        _defaultDuration = settings.Value.DefaultDuration;
    }

    public bool TryGetValue<T>(string key, out T? value)
        => _cache.TryGetValue(key, out value);

    public void Set<T>(string key, T value)
    {
        var duration = _resolver.Resolve(key, _defaultDuration);
        _cache.Set(key, value, duration);
    }

    public async Task<(T? Value, bool Hit)> GetOrCreateAsync<T>(
        string key, Func<CancellationToken, Task<T?>> factory, CancellationToken cancellationToken = default)
        where T : class
    {
        if (TryGetValue(key, out T? cached) && cached is not null)
            return (cached, true);

        var gate = Gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Someone else may have filled it while we waited.
            if (TryGetValue(key, out cached) && cached is not null)
                return (cached, true);

            var created = await factory(cancellationToken);
            if (created is not null)
                Set(key, created);
            return (created, false);
        }
        finally
        {
            gate.Release();
            // Drop the gate when nobody else is queued on it (a racing waiter just re-creates one).
            if (gate.CurrentCount == 1)
                Gates.TryRemove(new KeyValuePair<string, SemaphoreSlim>(key, gate));
        }
    }
}
