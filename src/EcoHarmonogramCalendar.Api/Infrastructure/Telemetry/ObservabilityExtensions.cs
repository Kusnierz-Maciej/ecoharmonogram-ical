using EcoHarmonogramCalendar.Api.Infrastructure.Logging;
using Microsoft.Extensions.Options;
using OpenTelemetry.Logs;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;

/// <summary>
/// Logging and telemetry. Console logs are always on (single line with scopes: readable in <c>docker logs</c> on
/// the NAS) and are the fallback; OpenTelemetry export of traces and logs over OTLP is opt-in
/// (<c>Telemetry:Enabled</c>). If the collector is down, the console output is unaffected.
/// </summary>
public static class ObservabilityExtensions
{
    public const string ServiceName = "ecoharmonogram-calendar";

    /// <summary>Call last, after every other service registration: it wraps all logging providers.</summary>
    public static WebApplicationBuilder AddObservability(this WebApplicationBuilder builder)
    {
        // Outbound URLs are logged with their query string (.NET shows "?*" by default) in HttpClient logs and spans:
        // ecoharmonogram.pl is a public API, its queries (town, street, ids) carry no secrets and are what makes a
        // wrong calendar traceable. Our own apiKey is inbound only and is redacted separately. Process-wide.
        AppContext.SetSwitch("System.Net.Http.DisableUriRedaction", true);

        // Telemetry is decided at build time (it changes what gets registered), so read it eagerly here; the same
        // section is also registered as validated options, so a bad endpoint fails at start.
        var section = builder.Configuration.GetSection(TelemetryOptions.Section);
        var telemetry = section.Get<TelemetryOptions>() ?? new TelemetryOptions();
        builder.Services.AddOptions<TelemetryOptions>().Bind(section).ValidateOnStart();
        builder.Services.AddSingleton<IValidateOptions<TelemetryOptions>, TelemetryOptionsValidator>();

        if (telemetry.Enabled)
        {
            // Only applied when valid: an invalid endpoint is reported by TelemetryOptionsValidator instead.
            TelemetryOptionsValidator.IsValidEndpoint(telemetry.OtlpEndpoint, out var otlpEndpoint);

            var resource = ResourceBuilder.CreateDefault()
                .AddService(ServiceName, serviceVersion: AppVersion.Current);

            builder.Services.AddOpenTelemetry()
                .WithTracing(tracing => tracing
                    .SetResourceBuilder(resource)
                    .AddAspNetCoreInstrumentation(o =>
                    {
                        // Attach unhandled exceptions (type, message, stack trace) to the request span.
                        o.RecordException = true;
                        o.Filter = ctx => !TelemetryNoise.IsNoise(ctx.Request.Path);
                        // url.query with the apiKey value replaced by the client id (never the raw key).
                        o.EnrichWithHttpRequest = (activity, request) =>
                        {
                            if (request.QueryString.HasValue)
                                activity.SetTag("url.query", request.HttpContext.RequestServices
                                    .GetRequiredService<ApiKeyRedactor>().Redact(request.QueryString.Value!.TrimStart('?')));
                        };
                    })
                    // .NET built-in HttpClient spans: each ecoharmonogram.pl call, with its query string.
                    .AddSource("System.Net.Http")
                    // App spans: one phase per upstream step, business tags on the request span.
                    .AddSource(EcoTelemetry.SourceName)
                    .AddOtlpExporter(o =>
                    {
                        if (otlpEndpoint is not null) o.Endpoint = otlpEndpoint;
                    }))
                .WithLogging(logging => logging
                    .SetResourceBuilder(resource)
                    .AddOtlpExporter(o =>
                    {
                        if (otlpEndpoint is not null) o.Endpoint = otlpEndpoint;
                    }));

            builder.Logging.AddOpenTelemetry(o =>
            {
                o.IncludeScopes = true;
                o.IncludeFormattedMessage = true;
            });
        }

        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();

        // Last: every provider (console, OTLP) is registered by now.
        builder.Services.DecorateLoggerProvidersWithApiKeyRedaction();

        return builder;
    }

    /// <summary>Exception handler, then the per-request log scope (RequestId, TraceId, Client).</summary>
    public static WebApplication UseObservability(this WebApplication app)
    {
        app.UseExceptionHandler();
        app.UseMiddleware<RequestLoggingMiddleware>();
        return app;
    }
}

public static class AppVersion
{
    public static string Current { get; } = typeof(AppVersion).Assembly.GetName().Version?.ToString(3) ?? "unknown";
}
