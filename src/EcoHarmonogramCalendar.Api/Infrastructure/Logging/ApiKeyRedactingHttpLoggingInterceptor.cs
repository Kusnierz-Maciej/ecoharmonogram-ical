using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.HttpLogging;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Logging;

/// <summary>
/// Logs the request query string but replaces the value of the <c>apiKey</c>
/// parameter with a short SHA-256 hash, so requests can be correlated per client
/// without ever writing the raw key to logs.
/// </summary>
public class ApiKeyRedactingHttpLoggingInterceptor : IHttpLoggingInterceptor
{
    private const string ApiKeyParameter = "apiKey";

    public ValueTask OnRequestAsync(HttpLoggingInterceptorContext logContext)
    {
        var request = logContext.HttpContext.Request;

        // Rebuild the query string, hashing apiKey's value.
        var parts = request.Query.Select(kvp =>
            kvp.Key.Equals(ApiKeyParameter, StringComparison.OrdinalIgnoreCase)
                ? $"{kvp.Key}={Hash(kvp.Value.ToString())}"
                : $"{kvp.Key}={kvp.Value}");

        var redactedQuery = string.Join('&', parts);

        // Drop the raw query field and add our redacted version instead.
        logContext.LoggingFields &= ~HttpLoggingFields.RequestQuery;
        logContext.AddParameter("Query", redactedQuery);

        return ValueTask.CompletedTask;
    }

    public ValueTask OnResponseAsync(HttpLoggingInterceptorContext logContext) => ValueTask.CompletedTask;

    private static string Hash(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexStringLower(bytes)[..8];
    }
}
