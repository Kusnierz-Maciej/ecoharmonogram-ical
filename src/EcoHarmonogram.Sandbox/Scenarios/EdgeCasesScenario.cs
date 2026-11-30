using EcoHarmonogram.Sandbox.Dumping;
using EcoHarmonogramApiClient;
using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogram.Sandbox.Scenarios;

/// <summary>
/// WHAT: READ-ONLY. Drives the typed client through the odd cases: town names that are ambiguous, written without
/// diacritics or as a prefix; duplicate town names across Poland (one full town list, 1.3 MB); a blank house number
/// (comma-separated street ids); a letter suffix ("4a"); an unknown period (the API's empty-body "error"); the
/// waste-type names a schedule offers (what <c>exclude</c> matches). About 15 requests.
///
/// WHY: each case is something the calendar endpoint can meet from a user's input. The scenario logs how the
/// typed client behaves (value or exception), which is what the Handler then sees.
///
/// Args: [town] [street] [number], default "Tarnowskie Góry" "Rynek" "4".
///
/// FOUND: recorded below after each run, dated.
/// </summary>
public sealed class EdgeCasesScenario : IScenario
{
    public string Name => "edge-cases";
    public string Description => "Read-only: ambiguous/diacritics towns, duplicates, street ids, 4a, empty-body errors.";

    public async Task RunAsync(IServiceProvider services, DumpRun run, string[] args, CancellationToken ct)
    {
        var townName = args.ElementAtOrDefault(0) ?? "Tarnowskie Góry";
        var streetName = args.ElementAtOrDefault(1) ?? "Rynek";
        var number = args.ElementAtOrDefault(2) ?? "4";
        var api = services.GetRequiredService<IEcoHarmonogramApi>();

        async Task Try(string label, Func<Task<string>> call)
        {
            try { run.Log($"   {label}: {await call()}"); }
            catch (Exception ex) { run.Log($"   {label}: THROWS {ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}"); }
        }

        run.Log("== towns");
        foreach (var name in new[] { townName, townName.ToLowerInvariant(), Ascii(townName), townName[..5] })
            await Try($"getTowns '{name}'", async () =>
            {
                var towns = (await api.GetTownsAsync(new() { TownName = name }, ct)).Towns;
                return $"{towns.Count} town(s): " + string.Join("; ", towns.Take(5).Select(t => $"{t.Id} {t.Name} ({t.District}, {t.Province})"));
            });

        await Try("duplicate town names in the full list", async () =>
        {
            var all = (await api.GetTownsAsync(new() { TownName = "" }, ct)).Towns;
            var duplicates = all.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList();
            var withSameDistrict = duplicates.Count(g => g.GroupBy(t => t.District).Any(d => d.Count() > 1));
            return $"{all.Count} towns, {duplicates.Count} names used more than once ({withSameDistrict} also share a district). " +
                   "Examples: " + string.Join(" | ", duplicates.OrderByDescending(g => g.Count()).Take(3)
                       .Select(g => $"{g.Key} x{g.Count()}: " + string.Join(", ", g.Take(4).Select(t => $"{t.Id}/{t.District}/{t.CommunityId}"))));
        });

        var town = (await api.GetTownsAsync(new() { TownName = townName }, ct)).Towns
            .First(t => string.Equals(t.Name, townName, StringComparison.OrdinalIgnoreCase));
        var period = (await api.GetSchedulePeriodsAsync(new() { TownId = town.Id }, ct)).SchedulePeriods
            .OrderByDescending(p => p.EndDate, StringComparer.Ordinal).First();

        run.Log("== streets");
        foreach (var (name, nr) in new[] { (streetName, number), (streetName, ""), (streetName, number + "a"), (streetName.ToLowerInvariant(), number), (Ascii(streetName), number) })
            await Try($"getStreets '{name}' '{nr}'", async () =>
            {
                var r = await api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = name, Number = nr }, ct);
                return $"type={r.Type} {r.Streets.Count} street(s): " +
                       string.Join("; ", r.Streets.Take(4).Select(s => $"id={s.Id} '{s.Name}' numbers='{s.Numbers}' sides='{s.Sides}'"));
            });

        run.Log("== errors (empty body)");
        await Try("getStreets unknown period", async () =>
        {
            var r = await api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = 999999999, StreetName = streetName, Number = number }, ct);
            return $"{r.Streets.Count} street(s)";
        });
        await Try("getSchedulePeriods townId=0", async () =>
            $"{(await api.GetSchedulePeriodsAsync(new() { TownId = 0 }, ct)).SchedulePeriods.Count} period(s)");

        run.Log("== waste types (what exclude= matches)");
        await Try("getSchedules", async () =>
        {
            var street = (await api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = streetName, Number = number }, ct)).Streets.Single();
            var r = await api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id }, ct);
            return string.Join(", ", r.ScheduleDescription.Select(d => $"'{d.Name}' (type {d.TypeId}, {r.Schedules.Count(s => s.ScheduleDescriptionId == d.Id)} rows)"));
        });
    }

    internal static string Ascii(string s) => new(s.Select(c => c switch
    {
        'ą' => 'a', 'ć' => 'c', 'ę' => 'e', 'ł' => 'l', 'ń' => 'n', 'ó' => 'o', 'ś' => 's', 'ź' => 'z', 'ż' => 'z',
        'Ą' => 'A', 'Ć' => 'C', 'Ę' => 'E', 'Ł' => 'L', 'Ń' => 'N', 'Ó' => 'O', 'Ś' => 'S', 'Ź' => 'Z', 'Ż' => 'Z',
        _ => c,
    }).ToArray());
}
