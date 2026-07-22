using EcoHarmonogramApiClient;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace EcoHarmonogramCalendar.Api.Tests;

/// <summary>
/// Boots the real API in-memory, replacing only the outbound <see cref="IEcoHarmonogramApi"/>
/// with an NSubstitute mock. API keys can be supplied per-factory via configuration overrides.
/// </summary>
public class CalendarApiFactory : WebApplicationFactory<Program>
{
    public IEcoHarmonogramApi Api { get; } = Substitute.For<IEcoHarmonogramApi>();

    private readonly Dictionary<string, string?> _config = new();

    public CalendarApiFactory WithApiKeys(params string[] keys)
    {
        for (var i = 0; i < keys.Length; i++)
            _config[$"Security:ApiKeys:{i}"] = keys[i];
        return this;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(_config);
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEcoHarmonogramApi>();
            services.AddSingleton(Api);
        });
    }
}
