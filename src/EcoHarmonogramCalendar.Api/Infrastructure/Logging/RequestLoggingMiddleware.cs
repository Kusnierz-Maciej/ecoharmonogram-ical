using EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Logging;

/// <summary>
/// Adds the caller's <c>Client</c> id (hashed <c>apiKey</c>) to the log scope of every request that carries a key,
/// so all requests of one calendar client can be found together in <c>docker logs</c> or Loki, with or without OTLP
/// export. The client id is also tagged on the request span.
/// </summary>
/// <remarks>
/// <c>RequestId</c>, <c>TraceId</c> and <c>SpanId</c> are not added here: ASP.NET Core's own request scope already
/// carries them. The scope is a message template, not a dictionary: the simple console formatter prints a scope with
/// <c>ToString()</c>, which for a dictionary is its type name; a template prints <c>Client:666ff6cc</c> and still
/// gives OTLP a structured <c>Client</c> attribute.
/// </remarks>
internal sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger, ApiKeyRedactor redactor)
{
    public async Task InvokeAsync(HttpContext context)
    {
        // Header or query: the id is only for finding a client's requests, so it doesn't matter which one a given
        // endpoint accepts (the filter decides that).
        var clientId = redactor.ClientId(ApiKeyRedactor.RawKeyOf(context.Request));
        if (clientId.Length == 0)
        {
            await next(context);
            return;
        }

        EcoTelemetry.Tag(EcoTelemetry.Tags.Client, clientId);
        using (logger.BeginScope("Client:{Client}", clientId))
            await next(context);
    }
}
