using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using EcoHarmonogramCalendar.Api.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Logging;

/// <summary>
/// Turns an <c>apiKey</c> into a client id that is safe to log (a SHA-256 hash prefix), and replaces
/// <c>apiKey=&lt;value&gt;</c> in any text with <c>apiKey=&lt;client id&gt;</c>. Requests stay correlatable
/// per client without the raw key ever reaching logs or spans.
/// </summary>
public sealed partial class ApiKeyRedactor(IOptions<SecuritySettings> settings)
{
    public const string ParameterName = "apiKey";

    /// <summary>
    /// The header the URL builder page sends the key in. Never logged: request logs and spans carry the path and
    /// (redacted) query only, never request headers.
    /// </summary>
    public const string HeaderName = "X-Api-Key";

    private readonly int _length = settings.Value.ClientIdLength;

    /// <summary>
    /// The key a request carries: the <see cref="HeaderName"/> header when <paramref name="headerAllowed"/> and
    /// present, else <c>?apiKey=</c>; null when neither.
    /// </summary>
    public static string? RawKeyOf(HttpRequest request, bool headerAllowed = true)
    {
        if (headerAllowed && request.Headers[HeaderName].FirstOrDefault() is { Length: > 0 } header)
            return header;
        return request.Query[ParameterName].FirstOrDefault();
    }

    /// <summary>The client id for a raw key; empty for an empty key. Hashes the value exactly as sent.</summary>
    public string ClientId(string? apiKey) => ClientId(apiKey, _length);

    public static string ClientId(string? apiKey, int length)
    {
        if (string.IsNullOrEmpty(apiKey))
            return string.Empty;

        var hex = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(apiKey)));
        return hex[..Math.Clamp(length, 1, hex.Length)];
    }

    /// <summary>Quick check before the regex: does the text mention the parameter at all?</summary>
    public static bool MayContainKey(string? text) =>
        text is not null && text.Contains(ParameterName + "=", StringComparison.OrdinalIgnoreCase);

    /// <summary>Replaces every <c>apiKey=value</c> (query-string style, any case) with the client id.</summary>
    public string Redact(string text) =>
        MayContainKey(text)
            ? KeyValue().Replace(text, m => m.Groups["name"].Value + "=" + ClientId(Uri.UnescapeDataString(m.Groups["value"].Value)))
            : text;

    // Matches at the start of the text or after ? / & / whitespace, so "xapiKey=" is left alone.
    [GeneratedRegex(@"(?<=^|[?&\s])(?<name>apiKey)=(?<value>[^&\s#""']*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex KeyValue();
}
