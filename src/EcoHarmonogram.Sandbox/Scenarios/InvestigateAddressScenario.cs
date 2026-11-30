using EcoHarmonogram.Sandbox.Dumping;
using EcoHarmonogramApiClient;
using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogram.Sandbox.Scenarios;

/// <summary>
/// WHAT: READ-ONLY. Everything the API says about one address, through the typed client: matching towns, all their
/// periods, the street candidates (with and without the house number), and for each candidate street the schedule
/// (waste types with their dates). 4 + 2 per candidate street requests.
///
/// WHY: the first step when a user reports a wrong or failing calendar. It replaces the planned dump-towns /
/// dump-periods / dump-streets / dump-schedules scenarios: those are the four steps of this walk, and the raw
/// payloads are in the dump files.
///
/// Args: [town] [street] [number], or SANDBOX_TOWN / SANDBOX_STREET / SANDBOX_NUMBER, default
/// "Tarnowskie Góry" "Rynek" "4".
///
/// FOUND: recorded below after each run, dated.
/// </summary>
public sealed class InvestigateAddressScenario : IScenario
{
    public string Name => "investigate-address";
    public string Description => "Read-only: every town/period/street/schedule the API has for one address.";

    public async Task RunAsync(IServiceProvider services, DumpRun run, string[] args, CancellationToken ct)
    {
        var townName = args.ElementAtOrDefault(0) ?? Environment.GetEnvironmentVariable("SANDBOX_TOWN") ?? "Tarnowskie Góry";
        var streetName = args.ElementAtOrDefault(1) ?? Environment.GetEnvironmentVariable("SANDBOX_STREET") ?? "Rynek";
        var number = args.ElementAtOrDefault(2) ?? Environment.GetEnvironmentVariable("SANDBOX_NUMBER") ?? "4";
        var api = services.GetRequiredService<IEcoHarmonogramApi>();
        run.Log($"address: {townName} / {streetName} {number}");

        var towns = (await api.GetTownsAsync(new() { TownName = townName }, ct)).Towns;
        run.Log($"== getTowns: {towns.Count}");
        foreach (var t in towns)
            run.Log($"   {t.Id} '{t.Name}' district='{t.District}' province='{t.Province}' community={t.CommunityId} isStrNmrReq={t.IsStrNmrReq}");

        var town = towns.FirstOrDefault(t => string.Equals(t.Name, townName, StringComparison.CurrentCultureIgnoreCase));
        if (town is null) { run.Log("no exact town match: stop"); return; }

        var periods = (await api.GetSchedulePeriodsAsync(new() { TownId = town.Id }, ct)).SchedulePeriods;
        run.Log($"== getSchedulePeriods: {periods.Count}");
        foreach (var p in periods)
            run.Log($"   {p.Id} {p.StartDate}..{p.EndDate} changed {p.ChangeDate}");
        var period = periods.OrderByDescending(p => p.EndDate, StringComparer.Ordinal).FirstOrDefault();
        if (period is null) { run.Log("no period: stop"); return; }

        foreach (var nr in new[] { "", number })
        {
            var r = await api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = streetName, Number = nr }, ct);
            run.Log($"== getStreets number='{nr}': type={r.Type} {r.Streets.Count} street(s), groups={r.Groups.Items.Count} (groupId='{r.Groups.GroupId}')");
            foreach (var s in r.Streets.Take(20))
                run.Log($"   {s.Id} '{s.Name}' region='{s.Region}' numbers='{s.Numbers}' from='{s.NumberFrom}' to='{s.NumberTo}' sides='{s.Sides}' " +
                        $"g1..g5='{s.G1}|{s.G2}|{s.G3}|{s.G4}|{s.G5}'");
            foreach (var g in r.Groups.Items)
                run.Log($"   group '{g.Name}' street='{g.StreetName}' ids={g.ChoosedStreetIds}");

            if (nr != number) continue;
            foreach (var s in r.Streets.Take(4))
            {
                var schedule = await api.GetSchedulesAsync(new() { StreetId = s.Id, SchedulePeriodId = period.Id }, ct);
                run.Log($"== getSchedules street {s.Id} ('{s.Sides}'): group='{schedule.GroupName}' name='{schedule.Name}' " +
                        $"{schedule.Schedules.Count} rows, period {schedule.SchedulePeriod.StartDate}..{schedule.SchedulePeriod.EndDate}");
                foreach (var d in schedule.ScheduleDescription)
                {
                    var dates = schedule.Schedules.Where(x => x.ScheduleDescriptionId == d.Id)
                        .OrderBy(x => x.Year).ThenBy(x => x.Month)
                        .Select(x => $"{x.Year}-{x.Month:00}:{x.DaysRaw}");
                    run.Log($"   '{d.Name}' (type {d.TypeId}): {string.Join(" ", dates)}");
                }
            }
        }
    }
}
