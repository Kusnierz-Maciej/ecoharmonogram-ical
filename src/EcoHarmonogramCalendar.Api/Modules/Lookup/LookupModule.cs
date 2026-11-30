using EcoHarmonogramApiClient;
using EcoHarmonogramCalendar.Api.Modules.Calendar.Resolution;
using EcoHarmonogramCalendar.Api.Security;

namespace EcoHarmonogramCalendar.Api.Modules.Lookup;

/// <summary>
/// The URL builder page's backend: <c>/lookup/*</c>, behind the API key (header <c>X-Api-Key</c> or <c>?apiKey=</c>).
/// The page itself (<c>wwwroot/index.html</c>, served at <c>/</c>) holds nothing secret and needs no key.
/// </summary>
public static class LookupModule
{
    public const string Prefix = "lookup";

    public static IServiceCollection AddLookupModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<UrlBuilderSettings>().Bind(configuration.GetSection(UrlBuilderSettings.Section)).ValidateOnStart();
        services.AddTransient(sp => new AddressResolver(
            sp.GetRequiredService<ILogger<AddressResolver>>(),
            sp.GetRequiredService<IEcoHarmonogramApi>(),
            sp.GetService<TimeProvider>() ?? TimeProvider.System));
        return services;
    }

    public static IEndpointRouteBuilder MapLookupModule(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Prefix)
            .WithTags("Lookup")
            .WithMetadata(ApiKeyEndpointFilter.HeaderAllowed)
            .AddEndpointFilter<ApiKeyEndpointFilter>();
        LookupEndpoints.Map(group);
        return app;
    }
}
