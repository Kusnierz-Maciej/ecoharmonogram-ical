using System.Net.Http.Headers;
using System.Web;

namespace EcoHarmonogramApiClient;

/// <summary>
/// ecoharmonogram.pl's api.php never reports an error: an unknown action, a missing parameter, a non-numeric id or an
/// unknown schedule period all come back as <c>200 OK</c> with a body that is only a UTF-8 BOM (docs/API-NOTES.md,
/// "Errors"). Refit would then fail with a generic "error deserializing the response"; this handler turns that case
/// into an <see cref="EcoHarmonogramEmptyResponseException"/> that names the action.
/// </summary>
/// <remarks>Buffers the body (the largest answer, the full town list, is about 1.3 MB) and hands it on unchanged.</remarks>
public sealed class EmptyResponseHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var response = await base.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            return response;

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (IsEmpty(bytes))
        {
            response.Dispose();
            throw new EcoHarmonogramEmptyResponseException(ActionOf(request.RequestUri));
        }

        var replacement = new ByteArrayContent(bytes);
        foreach (var (name, values) in response.Content.Headers)
            replacement.Headers.TryAddWithoutValidation(name, values);
        response.Content = replacement;
        return response;
    }

    /// <summary>Nothing but an optional UTF-8 BOM and whitespace.</summary>
    internal static bool IsEmpty(ReadOnlySpan<byte> body)
    {
        if (body.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            body = body[3..];
        foreach (var b in body)
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
                return false;
        return true;
    }

    private static string ActionOf(Uri? uri) =>
        uri is null ? "(unknown)" : HttpUtility.ParseQueryString(uri.Query)["action"] ?? "(no action)";
}

/// <summary>
/// api.php answered <c>200 OK</c> with an empty body: its only way of saying the request was wrong (unknown id or
/// period, missing or malformed parameter, unknown action). See docs/API-NOTES.md, "Errors".
/// </summary>
public sealed class EcoHarmonogramEmptyResponseException(string action)
    : Exception($"ecoharmonogram.pl returned an empty response to {action} (it does that for an unknown id or period, " +
                "or a missing or malformed parameter).")
{
    /// <summary>The api.php <c>action</c> of the request, e.g. <c>getStreets</c>.</summary>
    public string Action { get; } = action;
}
