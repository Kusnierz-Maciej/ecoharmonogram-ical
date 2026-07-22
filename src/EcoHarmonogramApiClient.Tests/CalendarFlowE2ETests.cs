using EcoHarmonogramApiClient.Models.GetSchedulePeriods;

namespace EcoHarmonogramApiClient.Tests;

/// <summary>
/// Full end-to-end walk of the API for a known address, mirroring the flow the
/// calendar endpoint performs: town -> schedule period -> street -> schedules.
/// </summary>
public class CalendarFlowE2ETests
{
    private const string TownName = "Tarnowskie Góry";
    private const string StreetName = "Rynek";
    private const string HouseNumber = "4";

    private readonly IEcoHarmonogramApi _api = ApiClientFactory.Create();

    [Test]
    public async Task Full_calendar_flow_returns_schedule_for_known_address()
    {
        // Step 1: Find the town by name (exact, culture-aware match).
        var townsResponse = await _api.GetTownsAsync(new() { TownName = TownName });

        var town = townsResponse.Towns
            .Single(t => string.Equals(t.Name, TownName, StringComparison.CurrentCultureIgnoreCase));

        await Assert.That(town.Id).IsGreaterThan(0);

        // Step 2: Get the active schedule period encapsulating today (newest changeDate wins).
        var periodsResponse = await _api.GetSchedulePeriodsAsync(new() { TownId = town.Id });
        var today = DateOnly.FromDateTime(DateTime.Now);

        var period = periodsResponse.SchedulePeriods
            .Where(p => DateOnly.Parse(p.StartDate) <= today && DateOnly.Parse(p.EndDate) >= today)
            .OrderByDescending(p => DateTime.Parse(p.ChangeDate))
            .FirstOrDefault();

        await Assert.That(period).IsNotNull();

        // Step 3: Resolve the street for the given house number (must be exactly one).
        var streetsResponse = await _api.GetStreetsAsync(new()
        {
            TownId = town.Id,
            SchedulePeriodId = period!.Id,
            StreetName = StreetName,
            Number = HouseNumber
        });

        var street = streetsResponse.Streets.Single();
        await Assert.That(street.Id).IsGreaterThan(0);
        await Assert.That(street.Name).IsEqualTo(StreetName);

        // Step 4: Fetch schedules and verify they map to concrete dated entries.
        var schedulesResponse = await _api.GetSchedulesAsync(new()
        {
            StreetId = street.Id,
            SchedulePeriodId = period.Id
        });

        await Assert.That(schedulesResponse.Schedules).IsNotEmpty();
        await Assert.That(schedulesResponse.ScheduleDescription).IsNotEmpty();

        var descriptionById = schedulesResponse.ScheduleDescription.ToDictionary(d => d.Id);

        var entries = schedulesResponse.Schedules
            .Where(s => descriptionById.ContainsKey(s.ScheduleDescriptionId))
            .SelectMany(s => s.Days.Select(day => new
            {
                Date = new DateOnly(s.Year, s.Month, day),
                Title = descriptionById[s.ScheduleDescriptionId].Name
            }))
            .ToList();

        await Assert.That(entries).IsNotEmpty();
        // Every entry must have a non-empty title and a date within the schedule period.
        await Assert.That(entries.All(e => !string.IsNullOrWhiteSpace(e.Title))).IsTrue();
        await Assert.That(entries.All(e =>
            e.Date >= DateOnly.Parse(period.StartDate) && e.Date <= DateOnly.Parse(period.EndDate))).IsTrue();
    }
}
