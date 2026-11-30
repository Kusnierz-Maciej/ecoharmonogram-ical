namespace EcoHarmonogramCalendar.Api.Modules.Lookup;

/// <summary>
/// Binds the <c>UrlBuilder</c> section. Read once at start: it decides whether the page (<c>/</c>) and the
/// <c>/lookup/*</c> endpoints exist at all. The calendar is unaffected. No validator: a bool has no invalid value,
/// and a value that isn't one fails the binding at start.
/// </summary>
public class UrlBuilderSettings
{
    public const string Section = "UrlBuilder";

    /// <summary>Serve the URL builder page and its lookups. Default true.</summary>
    public bool Enabled { get; init; } = true;
}
