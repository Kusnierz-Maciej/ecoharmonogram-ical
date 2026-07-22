namespace EcoHarmonogramApiClient.Tests;

/// <summary>
/// Discovery-style walk that does not hardcode an address: pick the first town that
/// has a usable schedule period and street, then verify a schedule can be retrieved.
/// Exercises the API against arbitrary data rather than one known address.
/// </summary>
public class DiscoveryFlowTests
{
    private readonly IEcoHarmonogramApi _api = ApiClientFactory.Create();

    [Test]
    public async Task Can_walk_from_first_town_to_a_schedule()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);

        // Get a broad list of towns (empty name returns all for the default app).
        var townsResponse = await _api.GetTownsAsync(new() { TownName = "" });
        await Assert.That(townsResponse.Towns).IsNotEmpty();

        // Skip Tarnowskie Góry so this covers a different code path/data set.
        var candidateTowns = townsResponse.Towns
            .Where(t => !string.Equals(t.Name, "Tarnowskie Góry", StringComparison.CurrentCultureIgnoreCase))
            .ToList();

        await Assert.That(candidateTowns).IsNotEmpty();

        // Walk towns until we find one with an active period, a street, and schedules.
        foreach (var town in candidateTowns)
        {
            var periodsResponse = await _api.GetSchedulePeriodsAsync(new() { TownId = town.Id });

            var period = periodsResponse.SchedulePeriods
                .Where(p => DateOnly.Parse(p.StartDate) <= today && DateOnly.Parse(p.EndDate) >= today)
                .OrderByDescending(p => DateTime.Parse(p.ChangeDate))
                .FirstOrDefault();

            if (period is null)
                continue;

            // Query streets with a blank name to list what's available for this town/period.
            var streetsResponse = await _api.GetStreetsAsync(new()
            {
                TownId = town.Id,
                SchedulePeriodId = period.Id,
                StreetName = "",
                Number = ""
            });

            var street = streetsResponse.Streets.FirstOrDefault();
            if (street is null)
                continue;

            var schedulesResponse = await _api.GetSchedulesAsync(new()
            {
                StreetId = street.Id,
                SchedulePeriodId = period.Id
            });

            if (schedulesResponse.Schedules.Count == 0)
                continue;

            // Found a complete chain — assert the shape and finish.
            await Assert.That(town.Id).IsGreaterThan(0);
            await Assert.That(street.Id).IsGreaterThan(0);
            await Assert.That(schedulesResponse.ScheduleDescription).IsNotEmpty();

            var descriptionById = schedulesResponse.ScheduleDescription.ToDictionary(d => d.Id);
            var entries = schedulesResponse.Schedules
                .Where(s => descriptionById.ContainsKey(s.ScheduleDescriptionId))
                .SelectMany(s => s.Days.Select(day => new DateOnly(s.Year, s.Month, day)))
                .ToList();

            await Assert.That(entries).IsNotEmpty();
            return;
        }

        Assert.Fail("No town with an active schedule period, street, and schedules was found.");
    }

    [Test]
    public async Task First_town_has_at_least_one_schedule_period()
    {
        var townsResponse = await _api.GetTownsAsync(new() { TownName = "" });
        var firstTown = townsResponse.Towns.First();

        var periodsResponse = await _api.GetSchedulePeriodsAsync(new() { TownId = firstTown.Id });

        await Assert.That(periodsResponse.SchedulePeriods).IsNotEmpty();
    }
}
