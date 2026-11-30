using EcoHarmonogramCalendar.Api.Infrastructure.Logging;
using EcoHarmonogramCalendar.Api.Infrastructure.Security;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Security;

/// <summary>
/// Lets a request through when it carries one of <c>Security:ApiKeys</c> (or none are configured). The key is read
/// from <c>?apiKey=</c>; endpoints marked with <see cref="HeaderAllowed"/> (the URL builder's lookups) also accept the
/// <c>X-Api-Key</c> header, which keeps the key out of URLs. The calendar stays query-only: calendar apps can't send
/// headers.
/// </summary>
public class ApiKeyEndpointFilter : IEndpointFilter
{
    /// <summary>Endpoint metadata: the key may come in the <c>X-Api-Key</c> header.</summary>
    public static readonly object HeaderAllowed = new ApiKeyHeaderAllowed();

    private readonly SecuritySettings _settings;

    public ApiKeyEndpointFilter(IOptions<SecuritySettings> settings)
    {
        _settings = settings.Value;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (_settings.ApiKeys.Count == 0)
            return await next(context);

        var http = context.HttpContext;
        var headerAllowed = http.GetEndpoint()?.Metadata.GetMetadata<ApiKeyHeaderAllowed>() is not null;
        var apiKeyString = ApiKeyRedactor.RawKeyOf(http.Request, headerAllowed);

        if (apiKeyString is null || !Guid.TryParse(apiKeyString, out var apiKey) || !_settings.ApiKeys.Contains(apiKey))
            return TypedResults.Unauthorized();

        return await next(context);
    }

    private sealed class ApiKeyHeaderAllowed;
}
