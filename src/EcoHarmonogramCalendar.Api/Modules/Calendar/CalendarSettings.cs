using Microsoft.Extensions.Options;

namespace EcoHarmonogramCalendar.Api.Modules.Calendar;

/// <summary>Binds the <c>Calendar</c> section: limits on what a calendar request may ask for.</summary>
public class CalendarSettings
{
    public const string Section = "Calendar";

    /// <summary>Longest accepted <c>name=</c> (the calendar's display name), in characters. Default 100.</summary>
    public int MaxNameLength { get; init; } = 100;
}

public sealed class CalendarSettingsValidator : IValidateOptions<CalendarSettings>
{
    public const int MinMaxNameLength = 1;
    public const int MaxMaxNameLength = 1000;

    public ValidateOptionsResult Validate(string? name, CalendarSettings options) =>
        options.MaxNameLength is < MinMaxNameLength or > MaxMaxNameLength
            ? ValidateOptionsResult.Fail(
                $"Calendar:MaxNameLength must be between {MinMaxNameLength} and {MaxMaxNameLength} (got {options.MaxNameLength}).")
            : ValidateOptionsResult.Success;
}
