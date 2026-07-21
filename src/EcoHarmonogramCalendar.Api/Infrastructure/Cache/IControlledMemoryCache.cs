namespace EcoHarmonogramCalendar.Api.Infrastructure.Cache;

public interface IControlledMemoryCache
{
    bool TryGetValue<T>(string key, out T? value);
    void Set<T>(string key, T value);
}
