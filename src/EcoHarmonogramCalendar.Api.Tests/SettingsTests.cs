using System.Text.Json;
using EcoHarmonogramCalendar.Api.Infrastructure.Cache;
using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;
using EcoHarmonogramCalendar.Api.Modules.Calendar;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Tests;

/// <summary>
/// The shipped settings: valid, documented, and listed for Docker (secrets in example.env, the rest in the compose file). Guards the v1.2.0 bug where
/// <c>"24:00:00"</c> cached every calendar for 24 days instead of 24 hours.
/// </summary>
public class SettingsTests
{
    private static readonly string ApiDir = FindApiDir();

    private static string FindApiDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "EcoHarmonogramCalendar.Api");
            if (File.Exists(Path.Combine(candidate, "appsettings.json")))
                return candidate;
        }

        throw new InvalidOperationException("EcoHarmonogramCalendar.Api/appsettings.json not found above the test output.");
    }

    private static IConfiguration Shipped() =>
        new ConfigurationBuilder().AddJsonFile(Path.Combine(ApiDir, "appsettings.json")).Build();

    [Test]
    public async Task Shipped_cache_durations_are_one_day()
    {
        var cache = Shipped().GetSection(CacheSettings.Section).Get<CacheSettings>()!;

        await Assert.That(cache.DefaultDuration).IsEqualTo(TimeSpan.FromDays(1));
        await Assert.That(cache.Durations.Single(d => d.Prefix == "calendar").Duration).IsEqualTo(TimeSpan.FromDays(1));
        await Assert.That(new CacheSettingsValidator().Validate(null, cache).Succeeded).IsTrue();
    }

    [Test]
    public async Task Shipped_lookup_answers_are_cached_for_ten_minutes_and_calendars_still_a_day()
    {
        // The URL builder's lookups (town and street lists, an address's property types and waste types) use the
        // "lookup" prefix (LookupEndpoints' cache keys); the calendar's own entries keep their day.
        var cache = Shipped().GetSection(CacheSettings.Section).Get<CacheSettings>()!;
        var resolver = new CacheDurationResolver(Options.Create(cache));

        foreach (var key in new[] { "lookup:towns:dabrowa", "lookup:streets:testowo:", "lookup:address:testowo:testowa:1::" })
            await Assert.That(resolver.Resolve(key, cache.DefaultDuration)).IsEqualTo(TimeSpan.FromMinutes(10));
        await Assert.That(resolver.Resolve("calendar:testowo:testowa:1::::", cache.DefaultDuration)).IsEqualTo(TimeSpan.FromDays(1));
    }

    [Test]
    public async Task Cache_duration_written_as_24_hours_with_colons_fails_validation()
    {
        var settings = new CacheSettings
        {
            Durations = [new CacheDurationEntry { Prefix = "calendar", Duration = TimeSpan.Parse("24:00:00") }],
        };

        var result = new CacheSettingsValidator().Validate(null, settings);
        await Assert.That(result.Failed).IsTrue();
        await Assert.That(result.FailureMessage).Contains("1.00:00:00");
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task Cache_duration_must_be_positive(int seconds) =>
        await Assert.That(new CacheSettingsValidator()
            .Validate(null, new CacheSettings { DefaultDuration = TimeSpan.FromSeconds(seconds) }).Failed).IsTrue();

    [Test]
    public async Task Cache_prefix_must_not_be_empty() =>
        await Assert.That(new CacheSettingsValidator().Validate(null, new CacheSettings
        {
            Durations = [new CacheDurationEntry { Prefix = "", Duration = TimeSpan.FromHours(1) }],
        }).Failed).IsTrue();

    [Test]
    public async Task Shipped_calendar_name_limit_is_100()
    {
        var calendar = Shipped().GetSection(CalendarSettings.Section).Get<CalendarSettings>()!;

        await Assert.That(calendar.MaxNameLength).IsEqualTo(100);
        await Assert.That(new CalendarSettingsValidator().Validate(null, calendar).Succeeded).IsTrue();
    }

    [Test]
    [Arguments(0, false)]
    [Arguments(-1, false)]
    [Arguments(1, true)]
    [Arguments(1000, true)]
    [Arguments(1001, false)]
    public async Task Calendar_name_limit_validation(int maxNameLength, bool valid) =>
        await Assert.That(new CalendarSettingsValidator()
            .Validate(null, new CalendarSettings { MaxNameLength = maxNameLength }).Succeeded).IsEqualTo(valid);

    [Test]
    [Arguments(false, null, true)]
    [Arguments(true, "http://alloy:4317", true)]
    [Arguments(true, "https://otel.example:4318", true)]
    [Arguments(true, null, false)]
    [Arguments(true, "alloy:4317", false)]
    [Arguments(true, "/otlp", false)]
    public async Task Telemetry_endpoint_validation(bool enabled, string? endpoint, bool valid) =>
        await Assert.That(new TelemetryOptionsValidator()
            .Validate(null, new TelemetryOptions { Enabled = enabled, OtlpEndpoint = endpoint }).Succeeded).IsEqualTo(valid);

    /// <summary>Settings that are secrets: they go in .env (example.env), never in the compose file.</summary>
    private static readonly string[] Secrets = ["Security__ApiKeys__0"];

    /// <summary>
    /// Same split as apcoa-flow-mcp and listonic-mcp: secrets in example.env (the template for the .env the compose
    /// file loads), every other setting in appsettings.json listed in the compose file with its default, usually
    /// commented out. Array settings are checked by their first element (<c>__0</c>).
    /// </summary>
    [Test]
    public async Task Secrets_are_in_example_env_and_every_other_setting_in_the_compose_file()
    {
        var compose = File.ReadAllText(Path.Combine(ApiDir, "docker", "docker-compose.prod.yml"));
        var exampleEnv = File.ReadAllText(Path.Combine(ApiDir, "docker", "example.env"));

        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(ApiDir, "appsettings.json")));
        var settings = EnvNames(json.RootElement, "").ToList();

        await Assert.That(settings).Contains(Secrets[0]); // guards the list against a renamed setting
        await Assert.That(Secrets.Where(s => !exampleEnv.Contains(s + "="))).IsEmpty();
        await Assert.That(Secrets.Where(s => compose.Contains(s + "="))).IsEmpty();
        await Assert.That(settings.Except(Secrets).Where(s => !compose.Contains(s + "="))).IsEmpty();
    }

    private static IEnumerable<string> EnvNames(JsonElement element, string prefix) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(p => EnvNames(p.Value, Join(prefix, p.Name))),
        // Empty array (e.g. Security:ApiKeys): the first element is what an operator sets.
        JsonValueKind.Array when element.GetArrayLength() == 0 => [Join(prefix, "0")],
        JsonValueKind.Array => EnvNames(element[0], Join(prefix, "0")),
        _ => [prefix],
    };

    private static string Join(string prefix, string name) => prefix.Length == 0 ? name : prefix + "__" + name;
}
