namespace EcoHarmonogramApiClient.Models.GetSchedules;

// Known names: TERMIN PŁATNOŚCI, ODPADY ZMIESZANE, WIELKOGABARYTY, BIO, ODPADY SEGREGOWANE
/// <summary>A waste type (or a payment deadline). The trailing <c>month/days/year/scheduleDescriptionId</c> the API adds are copied from an unrelated row and deliberately not mapped (docs/API-NOTES.md#getschedules).</summary>
public class ScheduleDescription
{
    public int Id { get; init; }
    /// <summary>The municipality's free text (any case, even typos, may contain a comma); the calendar entry title and what <c>exclude=</c> matches.</summary>
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    /// <summary>The vendor's category (not unique per name). Not used.</summary>
    public int TypeId { get; init; }
    public string Color { get; init; } = string.Empty;
    public string NotificationType { get; init; } = string.Empty;
    public string NotificationText { get; init; } = string.Empty;
    public string NotificationDaysBefore { get; init; } = string.Empty;
    public string VisInCompl { get; init; } = string.Empty;
    public string CustomTextWhenNoDates { get; init; } = string.Empty;
    public string DoNotShowDates { get; init; } = string.Empty;
}
