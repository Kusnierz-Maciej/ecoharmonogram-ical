using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogramApiClient.Tests;

/// <summary>
/// Builds a real <see cref="IEcoHarmonogramApi"/> pointing at the live ecoharmonogram.pl API.
/// </summary>
internal static class ApiClientFactory
{
    public static IEcoHarmonogramApi Create()
    {
        var services = new ServiceCollection();
        services.AddEcoHarmonogramApiClient();
        return services.BuildServiceProvider().GetRequiredService<IEcoHarmonogramApi>();
    }
}
