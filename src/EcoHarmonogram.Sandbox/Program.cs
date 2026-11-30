using EcoHarmonogram.Sandbox;
using EcoHarmonogram.Sandbox.Dumping;
using EcoHarmonogram.Sandbox.Scenarios;

// ─────────────────────────────────────────────────────────────────────────────────────────────
// EcoHarmonogram.Sandbox — a private, local-only harness for driving the ecoharmonogram.pl API with
// FULL request/response dumping, for diagnosis. Not shipped, not a test project.
//
// Usage:
//   dotnet run --project src/EcoHarmonogram.Sandbox                          → list scenarios
//   dotnet run --project src/EcoHarmonogram.Sandbox -- probe-actions         → run a scenario
//   dotnet run --project src/EcoHarmonogram.Sandbox -- <scenario> [args]     → scenario with arguments
//
// Every run writes to src/EcoHarmonogram.Sandbox/out/<UTC-timestamp>/ : one NNNN_*.http file per HTTP
// exchange (full headers + body, request and response) plus run.log and meta.txt.
//
// SAFETY: the API is public and read-only, but it is a small vendor service: probe like a user (a handful of
// requests per question), never like a load test. Every call goes through the client's rate limit.
// ─────────────────────────────────────────────────────────────────────────────────────────────

var scenarioName = args.FirstOrDefault();

if (string.IsNullOrWhiteSpace(scenarioName))
{
    Console.WriteLine("Available scenarios:");
    foreach (var s in ScenarioRegistry.All)
        Console.WriteLine($"  {s.Name,-20} {s.Description}");
    Console.WriteLine();
    Console.WriteLine("Run one with:  dotnet run --project src/EcoHarmonogram.Sandbox -- <name> [args]");
    return 0;
}

var scenario = ScenarioRegistry.Find(scenarioName);
if (scenario is null)
{
    Console.Error.WriteLine($"Unknown scenario '{scenarioName}'. Known: {string.Join(", ", ScenarioRegistry.All.Select(s => s.Name))}");
    return 2;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

var run = new DumpRun(scenario.Name);
await using var services = SandboxHost.Build(run);

run.Log($"scenario '{scenario.Name}' starting…");
try
{
    await scenario.RunAsync(services, run, args[1..], cts.Token);
    run.Log($"scenario '{scenario.Name}' finished OK.");
}
catch (Exception ex)
{
    run.Log($"scenario '{scenario.Name}' FAILED: {ex}");
    Console.Error.WriteLine($"\nScenario failed — see the dump for the wire traffic. {ex.Message}");
    Console.WriteLine($"\nDump directory: {run.Directory}");
    return 1;
}

Console.WriteLine($"\nDump directory: {run.Directory}");
return 0;
