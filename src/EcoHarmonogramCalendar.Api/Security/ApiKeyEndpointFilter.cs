using EcoHarmonogramCalendar.Api.Infrastructure.Security;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Security;

public class ApiKeyEndpointFilter : IEndpointFilter
{
    private readonly SecuritySettings _settings;

    public ApiKeyEndpointFilter(IOptions<SecuritySettings> settings)
    {
        _settings = settings.Value;
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (_settings.ApiKeys.Count == 0)
            return await next(context);

        var apiKeyString = context.HttpContext.Request.Query["apiKey"].FirstOrDefault();

        if (apiKeyString is null || !Guid.TryParse(apiKeyString, out var apiKey) || !_settings.ApiKeys.Contains(apiKey))
            return TypedResults.Unauthorized();

        return await next(context);
    }
}
