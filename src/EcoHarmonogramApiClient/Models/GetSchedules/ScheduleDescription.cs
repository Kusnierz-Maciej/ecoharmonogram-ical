namespace EcoHarmonogramApiClient.Models.GetSchedules;

// Known names: TERMIN PŁATNOŚCI, ODPADY ZMIESZANE, WIELKOGABARYTY, BIO, ODPADY SEGREGOWANE
public class ScheduleDescription
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int TypeId { get; init; }
    public string Color { get; init; } = string.Empty;
    public string NotificationType { get; init; } = string.Empty;
    public string NotificationText { get; init; } = string.Empty;
    public string NotificationDaysBefore { get; init; } = string.Empty;
    public string VisInCompl { get; init; } = string.Empty;
    public string CustomTextWhenNoDates { get; init; } = string.Empty;
    public string DoNotShowDates { get; init; } = string.Empty;
}
