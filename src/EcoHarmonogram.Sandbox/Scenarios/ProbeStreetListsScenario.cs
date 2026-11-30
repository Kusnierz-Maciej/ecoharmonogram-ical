using EcoHarmonogram.Sandbox.Dumping;
using EcoHarmonogramApiClient;
using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogram.Sandbox.Scenarios;

/// <summary>
/// WHAT: READ-ONLY. For each town, getStreets with a blank street name and a blank number (the town-wide list,
/// <c>type</c> 1), then one listed name asked back with a blank number. Logs the type, the entry count, how many
/// names are blank, distinct and comma-id'd, and a few entries in full. Three requests per town plus getTowns.
///
/// WHY: the URL builder page (docs/API-WORK-PLAN.md, "Future: URL builder page") fills its street picker from this
/// list, one call per town, filtered in the browser. It must hold every street the calendar accepts, including
/// villages whose "street" is the village's own name.
///
/// Args: town names (default: Tarnowskie Góry, Ruda Dolna, Odrowąż, Koplin). The first town of that exact name.
///
/// FOUND (2026-12-01, 4 towns, 17 requests): a blank name gives <c>type</c> 1 with one entry per street name, no
/// <c>numbers</c> or <c>sides</c>, comma ids for streets with several entries (Tarnowskie Góry: 489 names, 441 with
/// comma ids; Ruda Dolna: "bez nazwy ulicy" and "Ruda Dolna"; Odrowąż: 4 names). A village without named streets
/// answers <c>type</c> 2 with its real entries instead (Koplin: two entries named "Koplin", one per property type).
/// No blank names anywhere. Every listed name asked back (blank number) gave <c>type</c> 2 with its entries (the
/// numbers and property types). So the distinct names of either answer are the picker's list.
/// </summary>
public sealed class ProbeStreetListsScenario : IScenario
{
    public string Name => "probe-street-lists";
    public string Description => "Read-only: getStreets with a blank name (town-wide list) per town, for the URL builder's picker.";

    public async Task RunAsync(IServiceProvider services, DumpRun run, string[] args, CancellationToken ct)
    {
        var towns = args.Length > 0 ? args : ["Tarnowskie Góry", "Ruda Dolna", "Odrowąż", "Koplin"];
        var api = services.GetRequiredService<IEcoHarmonogramApi>();

        foreach (var townName in towns)
        {
            run.Log($"== {townName}");
            try
            {
                var town = (await api.GetTownsAsync(new() { TownName = townName }, ct)).Towns
                    .FirstOrDefault(t => string.Equals(t.Name, townName, StringComparison.OrdinalIgnoreCase));
                if (town is null)
                {
                    run.Log("   no town of that exact name");
                    continue;
                }
                var period = (await api.GetSchedulePeriodsAsync(new() { TownId = town.Id }, ct)).SchedulePeriods
                    .OrderByDescending(p => p.EndDate, StringComparer.Ordinal).First();
                run.Log($"   town {town.Id} ({town.District}, {town.Province}), isStrNmrReq='{town.IsStrNmrReq}', period {period.Id} {period.StartDate}–{period.EndDate}");

                var all = await api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = "", Number = "" }, ct);
                var names = all.Streets.Select(s => s.Name).ToList();
                run.Log($"   blank name: type={all.Type}, {all.Streets.Count} entries, {names.Count(string.IsNullOrWhiteSpace)} blank names, " +
                        $"{names.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).Count()} distinct names, " +
                        $"{all.Streets.Count(s => s.Ids.Length > 1)} with comma ids");
                foreach (var s in all.Streets.Take(5))
                    run.Log($"     id='{s.IdRaw}' name='{s.Name}' region='{s.Region}' numbers='{s.Numbers}' sides='{s.Sides}'");

                var probe = names.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));
                if (probe is null)
                    continue;
                var back = await api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = probe, Number = "" }, ct);
                run.Log($"   '{probe}' asked back, blank number: type={back.Type}, {back.Streets.Count} entries: " +
                        string.Join("; ", back.Streets.Take(4).Select(s => $"id='{s.IdRaw}' numbers='{s.Numbers}' sides='{s.Sides}'")));
            }
            catch (Exception ex)
            {
                run.Log($"   THROWS {ex.GetType().Name}: {ex.Message.ReplaceLineEndings(" ")}");
            }
        }
    }
}
