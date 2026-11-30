namespace EcoHarmonogramApiClient.Tests.Live;

/// <summary>
/// What "all" means today (framework 09 §9.3, coverage tests): every saved test address still resolves (a
/// disappearing one fails: the list needs updating), and every waste type they show is one we know (a new one is a
/// <see cref="LiveApi.Warn"/>: add it to <see cref="KnownWasteTypes"/>; the names are what <c>exclude=</c> matches).
/// Walks all saved addresses: about 45 requests, ~25 s at the client's rate limit.
/// </summary>
[Category(LiveApi.Category)]
[NotInParallel(LiveApi.Serial)]
public class LiveApiCoverageTests
{
    /// <summary>
    /// Waste-type names (<c>scheduleDescription[].name</c>) seen at the saved addresses, 2026-11-30. Names are each
    /// municipality's free text (mixed case, even typos); <c>exclude=</c> matches them exactly, ignoring case.
    /// </summary>
    internal static readonly HashSet<string> KnownWasteTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "TERMIN PŁATNOŚCI", "ODPADY ZMIESZANE", "WIELKOGABARYTY", "BIO", "ODPADY SEGREGOWANE",
        "METALE I TWORZYWA SZTUCZNE", "SZKŁO", "PAPIER", "ODPADY ZIELONE", "ODPADY ZIELONE I BIODEGRADOWALNE",
        "Odpady biodegradowalne", "POPIÓŁ", "TEKSTYLIA", "Choinki",
        "Wielkogabaryty, ZSEiE oraz odzież i tekstylia", // one name, with a comma: exclude= can't express it
        "ZUŻYTY SPRZĘT ELEKTRYCZNY I ELEKTRONICZNY",
        "ZUŻYTY SPRZĘT ELEKTYRCZNY I ELEKTRONICZNY", // sic: the municipality's own typo
    };

    [Before(HookType.Class)]
    public static Task Preflight() => LiveApi.EnsureReachableAsync();

    [Test]
    public async Task Saved_test_addresses_still_resolve()
    {
        var broken = new List<string>();
        foreach (var address in TestAddresses.All)
        {
            try
            {
                var (town, period) = await LiveApiContractTests.TownAndPeriodAsync(address);
                var street = await LiveApiContractTests.SingleStreetAsync(address, town, period);
                var schedule = await LiveApi.Api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id });
                if (schedule.Schedules.Count == 0)
                    broken.Add($"{address}: empty schedule");
            }
            catch (Exception ex) when (ex is InvalidOperationException or Refit.ApiRequestException)
            {
                broken.Add($"{address}: {ex.Message}");
            }
        }

        if (broken.Count > 0)
            Assert.Fail("Saved test addresses no longer resolve (re-run the sandbox's find-test-addresses and update " +
                        "TestAddresses.All): " + string.Join(" | ", broken));
    }

    [Test]
    public async Task Waste_types_at_the_saved_addresses_are_known()
    {
        var seen = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var address in TestAddresses.All)
        {
            var (town, period) = await LiveApiContractTests.TownAndPeriodAsync(address);
            var street = await LiveApiContractTests.SingleStreetAsync(address, town, period);
            var schedule = await LiveApi.Api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id });
            foreach (var d in schedule.ScheduleDescription)
                seen.Add(d.Name.Trim());
        }

        var unknown = seen.Where(n => !KnownWasteTypes.Contains(n)).ToList();
        if (unknown.Count > 0)
            LiveApi.Warn("New waste types at the saved addresses (add them to LiveApiCoverageTests.KnownWasteTypes; " +
                         "they are what exclude= matches): " + string.Join(" | ", unknown));

        await Assert.That(seen).IsNotEmpty();
    }
}
