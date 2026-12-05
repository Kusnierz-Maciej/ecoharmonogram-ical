namespace EcoHarmonogramIcal.Infrastructure.Cache;

public interface ICacheDurationResolver
{
    TimeSpan Resolve(string cacheKey, TimeSpan fallback);
}
