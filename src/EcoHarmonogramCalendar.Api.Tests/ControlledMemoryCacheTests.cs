using EcoHarmonogramCalendar.Api.Infrastructure.Cache;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Tests;

/// <summary>
/// One upstream round per cold cache key: concurrent requests for the same address share one fetch, and failed
/// lookups are not cached.
/// </summary>
public class ControlledMemoryCacheTests
{
    private static ControlledMemoryCache Create()
    {
        var settings = Options.Create(new CacheSettings());
        return new ControlledMemoryCache(
            new MemoryCache(new MemoryCacheOptions()), new CacheDurationResolver(settings), settings);
    }

    [Test]
    public async Task Concurrent_requests_for_one_key_run_the_factory_once()
    {
        var cache = Create();
        var calls = 0;
        var release = new TaskCompletionSource();

        async Task<string?> Factory(CancellationToken _)
        {
            Interlocked.Increment(ref calls);
            await release.Task;
            return "ical";
        }

        var first = cache.GetOrCreateAsync("calendar:a", Factory);
        var second = cache.GetOrCreateAsync("calendar:a", Factory);
        release.SetResult();

        var results = await Task.WhenAll(first, second);

        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(results.Count(r => r.Hit)).IsEqualTo(1);
        await Assert.That(results.All(r => r.Value == "ical")).IsTrue();
    }

    [Test]
    public async Task Null_result_is_not_cached()
    {
        var cache = Create();
        var calls = 0;

        Task<string?> Factory(CancellationToken _)
        {
            calls++;
            return Task.FromResult<string?>(null);
        }

        await cache.GetOrCreateAsync("calendar:missing", Factory);
        var (value, hit) = await cache.GetOrCreateAsync("calendar:missing", Factory);

        await Assert.That(calls).IsEqualTo(2);
        await Assert.That(hit).IsFalse();
        await Assert.That(value).IsNull();
    }

    [Test]
    public async Task Different_keys_do_not_wait_for_each_other()
    {
        var cache = Create();
        var blocked = new TaskCompletionSource();

        var slow = cache.GetOrCreateAsync<string>("calendar:slow", async _ => { await blocked.Task; return "slow"; });
        var (fast, _) = await cache.GetOrCreateAsync<string>("calendar:fast", _ => Task.FromResult<string?>("fast"));

        await Assert.That(fast).IsEqualTo("fast");
        await Assert.That(slow.IsCompleted).IsFalse();
        blocked.SetResult();
        await slow;
    }
}
