using System.Collections;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Logging;

/// <summary>
/// Wraps every registered <see cref="ILoggerProvider"/> (console, OTLP, …) so that no log entry carries the raw
/// <c>apiKey</c>, whatever category writes it. <c>Microsoft.AspNetCore.Hosting.Diagnostics</c> logs the full URL
/// before any middleware runs, so redaction has to happen here, at the logger. Also drops the request start/finish
/// lines of health-check probes (a Docker healthcheck would otherwise add thousands of lines a day).
/// </summary>
/// <remarks>
/// Provider-specific filter rules (<c>Logging:Console:LogLevel</c>, <c>Logging:OpenTelemetry:LogLevel</c>) no
/// longer match the wrapped providers; use <c>Logging:LogLevel</c>. Provider options (e.g. <c>Logging:Console:FormatterName</c>)
/// still apply, since the inner provider is built as before. Exception text is passed through unchanged.
/// </remarks>
internal static class RedactingLogging
{
    internal const string HostingCategory = "Microsoft.AspNetCore.Hosting.Diagnostics";

    /// <summary>
    /// Call after every logging provider has been registered (i.e. last, right before <c>Build()</c>). Safe to call
    /// again after adding more providers (tests do): already-wrapped providers are not wrapped twice.
    /// </summary>
    public static IServiceCollection DecorateLoggerProvidersWithApiKeyRedaction(this IServiceCollection services)
    {
        services.TryAddSingleton<ApiKeyRedactor>();

        var wrapped = services.Select(d => d.ImplementationInstance).OfType<WrappedProviders>().SingleOrDefault();
        if (wrapped is null)
        {
            wrapped = new WrappedProviders();
            services.AddSingleton(wrapped);
        }

        var providers = services
            .Where(d => d.ServiceType == typeof(ILoggerProvider) && !d.IsKeyedService && !wrapped.Contains(d))
            .ToList();
        foreach (var descriptor in providers)
        {
            var replacement = ServiceDescriptor.Singleton<ILoggerProvider>(sp =>
                Wrap(CreateInner(sp, descriptor), sp.GetRequiredService<ApiKeyRedactor>()));
            services.Remove(descriptor);
            services.Add(replacement);
            wrapped.Add(replacement);
        }

        return services;
    }

    /// <summary>Descriptors this class registered, so a second call leaves them alone.</summary>
    private sealed class WrappedProviders : HashSet<ServiceDescriptor>;

    internal static ILoggerProvider Wrap(ILoggerProvider inner, ApiKeyRedactor redactor) =>
        inner is ISupportExternalScope
            ? new RedactingLoggerProviderWithScopes(inner, redactor)
            : new RedactingLoggerProvider(inner, redactor);

    private static ILoggerProvider CreateInner(IServiceProvider sp, ServiceDescriptor d) =>
        (ILoggerProvider)(d.ImplementationInstance
                          ?? d.ImplementationFactory?.Invoke(sp)
                          ?? ActivatorUtilities.CreateInstance(sp, d.ImplementationType!));

    /// <summary>Health-check probes: <c>/alive</c>, <c>/health</c>.</summary>
    internal static bool IsHealthPath(string? path) =>
        path is not null
        && (path.Equals(HealthEndpoints.AlivePath, StringComparison.OrdinalIgnoreCase)
            || path.Equals(HealthEndpoints.HealthPath, StringComparison.OrdinalIgnoreCase));
}

internal class RedactingLoggerProvider(ILoggerProvider inner, ApiKeyRedactor redactor) : ILoggerProvider
{
    protected ILoggerProvider Inner { get; } = inner;

    public ILogger CreateLogger(string categoryName) =>
        new RedactingLogger(Inner.CreateLogger(categoryName), categoryName, redactor);

    public void Dispose() => Inner.Dispose();
}

/// <summary>Same, for providers that take the factory's shared scope provider (console, OpenTelemetry).</summary>
internal sealed class RedactingLoggerProviderWithScopes(ILoggerProvider inner, ApiKeyRedactor redactor)
    : RedactingLoggerProvider(inner, redactor), ISupportExternalScope
{
    public void SetScopeProvider(IExternalScopeProvider scopeProvider) =>
        ((ISupportExternalScope)Inner).SetScopeProvider(scopeProvider);
}

internal sealed class RedactingLogger(ILogger inner, string category, ApiKeyRedactor redactor) : ILogger
{
    private readonly bool _isHosting = category == RedactingLogging.HostingCategory;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

    public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        if (!inner.IsEnabled(logLevel))
            return;

        var values = state as IReadOnlyList<KeyValuePair<string, object?>>;

        if (_isHosting && values is not null && RedactingLogging.IsHealthPath(Find(values, "Path") as string))
            return;

        var message = formatter(state, exception);
        var hasKeyInValues = values is not null && values.Any(kv => ApiKeyRedactor.MayContainKey(kv.Value as string));
        if (!hasKeyInValues && !ApiKeyRedactor.MayContainKey(message))
        {
            inner.Log(logLevel, eventId, state, exception, formatter);
            return;
        }

        var redacted = new RedactedState(values, redactor.Redact(message), redactor);
        inner.Log(logLevel, eventId, redacted, exception, static (s, _) => s.Message);
    }

    private static object? Find(IReadOnlyList<KeyValuePair<string, object?>> values, string key)
    {
        foreach (var kv in values)
            if (kv.Key == key)
                return kv.Value;
        return null;
    }
}

/// <summary>
/// The original structured values with every string value redacted (the <c>{OriginalFormat}</c> template is kept, so
/// structured sinks still group by message template), plus the already-redacted formatted message.
/// </summary>
internal sealed class RedactedState : IReadOnlyList<KeyValuePair<string, object?>>
{
    private readonly KeyValuePair<string, object?>[] _values;

    public RedactedState(IReadOnlyList<KeyValuePair<string, object?>>? values, string message, ApiKeyRedactor redactor)
    {
        Message = message;
        _values = values is null
            ? []
            : values.Select(kv => kv.Key != "{OriginalFormat}" && kv.Value is string s
                    ? new KeyValuePair<string, object?>(kv.Key, redactor.Redact(s))
                    : kv)
                .ToArray();
    }

    public string Message { get; }

    public int Count => _values.Length;
    public KeyValuePair<string, object?> this[int index] => _values[index];
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => ((IEnumerable<KeyValuePair<string, object?>>)_values).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public override string ToString() => Message;
}
