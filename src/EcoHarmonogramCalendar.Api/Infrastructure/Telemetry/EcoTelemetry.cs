using System.Diagnostics;

namespace EcoHarmonogramCalendar.Api.Infrastructure.Telemetry;

/// <summary>
/// App tracing: one <see cref="ActivitySource"/> plus null-safe helpers that tag or mark the current span. With no
/// listener (telemetry off) every call is a cheap no-op. Business tags go on the request span; each upstream step
/// gets its own phase span, so a trace shows which ecoharmonogram.pl call took the time.
/// </summary>
public static class EcoTelemetry
{
    /// <summary>Subscribe with <c>tracing.AddSource(EcoTelemetry.SourceName)</c>.</summary>
    public const string SourceName = "EcoHarmonogram";

    public static readonly ActivitySource Source = new(SourceName);

    /// <summary>Span attribute keys (<c>eco.*</c>).</summary>
    public static class Tags
    {
        public const string Client = "eco.client";
        public const string Outcome = "eco.outcome";
        public const string Cache = "eco.cache";
        public const string Town = "eco.town";
        public const string Street = "eco.street";
        public const string HouseNumber = "eco.house_number";
        public const string Exclude = "eco.exclude";
        public const string District = "eco.district";
        public const string Side = "eco.side";
        public const string Name = "eco.name";
        public const string TownId = "eco.town_id";
        public const string PeriodId = "eco.period_id";
        public const string StreetId = "eco.street_id";
        public const string ResultsCount = "eco.results.count";
    }

    /// <summary>Values of <see cref="Tags.Outcome"/>; every one except <see cref="Ok"/> marks the span as an error.</summary>
    public static class Outcomes
    {
        public const string Ok = "ok";
        public const string ValidationFailed = "validation_failed";
        public const string TownNotFound = "town_not_found";
        public const string TownAmbiguous = "town_ambiguous";
        public const string NoActivePeriod = "no_active_period";
        public const string StreetNotFound = "street_not_found";
        public const string StreetAmbiguous = "street_ambiguous";
        public const string SerializeFailed = "serialize_failed";
        public const string UpstreamError = "upstream_error";
        public const string Error = "error";
    }

    /// <summary>Phase span names (children of the request span).</summary>
    public static class Phases
    {
        public const string Town = "eco.town";
        public const string Period = "eco.period";
        public const string Street = "eco.street";
        public const string Schedules = "eco.schedules";
        public const string BuildCalendar = "eco.build_calendar";
    }

    /// <summary>A child span for one phase of a request. Dispose to end it.</summary>
    public static Activity? Phase(string name) => Source.StartActivity(name);

    /// <summary>Sets a tag on the current span.</summary>
    public static void Tag(string key, object? value) => Activity.Current?.SetTag(key, value);

    /// <summary>Records a successful outcome on the current span.</summary>
    public static void Outcome(string outcome) => Tag(Tags.Outcome, outcome);

    /// <summary>Marks the current span failed for a handled failure, with an outcome tag.</summary>
    public static void Fail(string outcome, string description)
    {
        var activity = Activity.Current;
        if (activity is null) return;
        activity.SetTag(Tags.Outcome, outcome);
        activity.SetStatus(ActivityStatusCode.Error, description);
    }
}
