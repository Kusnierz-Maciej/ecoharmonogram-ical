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

    /// <summary>
    /// The page (<c>/</c>, <c>index.html</c>): public and the same for everyone, so a browser or a CDN (Cloudflare)
    /// may keep it for a day. A changed page reaches users within a day of a deploy (sooner after a CDN purge).
    /// </summary>
    public const string PageCacheControl = "public, max-age=86400";

    /// <summary>
    /// Every lookup answer, 401s and errors included: never stored by a CDN or browser. The key comes in a header,
    /// which a CDN's cache key ignores: a cached answer would be served to callers without a key.
    /// </summary>
    public const string LookupCacheControl = "private, no-store";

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
            // First, so it also covers the key filter's 401. OnStarting: the exception handler clears headers before
            // writing a 502, and callbacks still run then.
            .AddEndpointFilter(async (context, next) =>
            {
                var response = context.HttpContext.Response;
                response.OnStarting(() =>
                {
                    response.Headers.CacheControl = LookupCacheControl;
                    return Task.CompletedTask;
                });
                return await next(context);
            })
            .AddEndpointFilter<ApiKeyEndpointFilter>();
        LookupEndpoints.Map(group);
        return app;
    }
}
