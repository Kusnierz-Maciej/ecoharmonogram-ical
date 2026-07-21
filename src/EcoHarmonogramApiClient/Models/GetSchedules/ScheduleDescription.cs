namespace EcoHarmonogramApiClient.Models.GetSchedules;

public class ScheduleDescription
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string TypeId { get; init; } = string.Empty;
    public string Color { get; init; } = string.Empty;
    public string NotificationType { get; init; } = string.Empty;
    public string NotificationText { get; init; } = string.Empty;
    public string NotificationDaysBefore { get; init; } = string.Empty;
    public string VisInCompl { get; init; } = string.Empty;
    public string CustomTextWhenNoDates { get; init; } = string.Empty;
    public string DoNotShowDates { get; init; } = string.Empty;
}
