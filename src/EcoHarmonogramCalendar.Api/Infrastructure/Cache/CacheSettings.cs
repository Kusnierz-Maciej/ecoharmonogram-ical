namespace EcoHarmonogramCalendar.Api.Infrastructure.Cache;

public class CacheDurationEntry
{
    public string Prefix { get; init; } = string.Empty;
    public TimeSpan Duration { get; init; }
}

public class CacheSettings
{
    public List<CacheDurationEntry> Durations { get; init; } = [];
}
