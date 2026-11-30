namespace EcoHarmonogramCalendar.Api.Infrastructure.Cache;

public interface IControlledMemoryCache
{
    bool TryGetValue<T>(string key, out T? value);
    void Set<T>(string key, T value);

    /// <summary>
    /// Returns the cached value, or runs <paramref name="factory"/> and caches a non-null result. Only one factory
    /// runs per key at a time: concurrent requests for the same key wait and then read the cached value, so one
    /// cold address costs one round of upstream calls, not one per request. A <c>null</c> result is not cached.
    /// </summary>
    Task<(T? Value, bool Hit)> GetOrCreateAsync<T>(
        string key, Func<CancellationToken, Task<T?>> factory, CancellationToken cancellationToken = default)
        where T : class;
}
