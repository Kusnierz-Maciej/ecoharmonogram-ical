using System.Text.Json;
using EcoHarmonogram.Sandbox.Dumping;
using EcoHarmonogramApiClient;
using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogram.Sandbox.Scenarios;

/// <summary>
/// WHAT: READ-ONLY. Picks random towns (one per province where possible) from the full town list, and for each
/// tries to find one address that resolves cleanly: an active period, a street, a house number that returns exactly
/// one street, and a non-empty schedule. Prints the result as C# lines for <c>TestAddresses.All</c> in
/// EcoHarmonogramApiClient.Tests. Args: [count], default 8. Roughly 6 requests per town tried.
///
/// WHY: live tests take a random address from a saved, dated list instead of one hard-coded address (framework
/// 09 §9.3), so one town changing its data doesn't hide or fake a contract break.
///
/// Note: the town-wide street list (blank streetName) has comma-separated ids, so it is read raw, not through the
/// typed client.
///
/// FOUND: recorded below after each run, dated.
/// </summary>
public sealed class FindTestAddressesScenario : IScenario
{
    public string Name => "find-test-addresses";
    public string Description => "Read-only: find N clean test addresses across provinces, print them as C#.";

    public async Task RunAsync(IServiceProvider services, DumpRun run, string[] args, CancellationToken ct)
    {
        var wanted = int.TryParse(args.ElementAtOrDefault(0), out var n) ? n : 8;
        var api = services.GetRequiredService<IEcoHarmonogramApi>();
        var http = services.GetRequiredService<IHttpClientFactory>().CreateClient(ServiceCollectionExtensions.HttpClientName);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var all = (await api.GetTownsAsync(new() { TownName = "" }, ct)).Towns;
        var duplicateNames = all.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Unique names only (the endpoint can't pick among duplicates), shuffled, round-robin over provinces.
        var queue = all.Where(t => !duplicateNames.Contains(t.Name))
            .OrderBy(_ => Random.Shared.Next())
            .GroupBy(t => t.Province)
            .SelectMany(g => g.Select((t, i) => (t, i)))
            .OrderBy(x => x.i).Select(x => x.t)
            .ToList();
        run.Log($"{all.Count} towns, {queue.Count} with a unique name, {queue.Select(t => t.Province).Distinct().Count()} provinces");

        var found = new List<string>();
        var provinces = new HashSet<string>();
        var tried = 0;
        foreach (var town in queue)
        {
            if (found.Count >= wanted || tried >= wanted * 3) break;
            if (!provinces.Add(town.Province) && provinces.Count < 16) continue;
            tried++;

            var period = (await api.GetSchedulePeriodsAsync(new() { TownId = town.Id }, ct)).SchedulePeriods
                .FirstOrDefault(p => DateOnly.Parse(p.StartDate) <= today && DateOnly.Parse(p.EndDate) >= today);
            if (period is null) { run.Log($"   {town.Name}: no active period"); continue; }

            var url = $"api/api.php?action=getStreets&townId={town.Id}&schedulePeriodId={period.Id}&streetName=&number=";
            var json = (await http.GetStringAsync(url, ct)).TrimStart('﻿').Trim();
            if (json.Length == 0) { run.Log($"   {town.Name}: empty street list"); continue; }
            var names = JsonDocument.Parse(json).RootElement.GetProperty("streets").EnumerateArray()
                .Select(s => s.GetProperty("name").GetString()!).Where(s => s.Length > 0).ToList();
            if (names.Count == 0) { run.Log($"   {town.Name}: no named streets"); continue; }
            var streetName = names[Random.Shared.Next(names.Count)];

            var variants = (await api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = streetName, Number = "" }, ct)).Streets;
            var number = variants.Select(s => FirstNumber(s.Numbers)).FirstOrDefault(x => x is not null) ?? "1";

            var streets = (await api.GetStreetsAsync(new() { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = streetName, Number = number }, ct)).Streets;
            if (streets.Count != 1) { run.Log($"   {town.Name} / {streetName} {number}: {streets.Count} streets"); continue; }

            var schedule = await api.GetSchedulesAsync(new() { StreetId = streets[0].Id, SchedulePeriodId = period.Id }, ct);
            if (schedule.Schedules.Count == 0) { run.Log($"   {town.Name} / {streetName} {number}: empty schedule"); continue; }

            var line = $"new(\"{town.Name}\", \"{streetName}\", \"{number}\"), // {town.District}, {town.Province}: " +
                       $"{schedule.ScheduleDescription.Count} types, {schedule.Schedules.Count} rows";
            run.Log("   OK " + line);
            found.Add(line);
        }

        run.Log($"== {found.Count} address(es), found {today:yyyy-MM-dd}:");
        foreach (var line in found) run.Log("        " + line);
    }

    /// <summary>The first plain house number in a "numbers" field such as "1-15", "2,4,6a" or "17".</summary>
    private static string? FirstNumber(string numbers) =>
        numbers.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(token => new string(token.TakeWhile(char.IsDigit).ToArray()))
            .FirstOrDefault(digits => digits.Length > 0);
}
