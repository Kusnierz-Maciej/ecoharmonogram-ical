using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogramApiClient.Tests.Live;

/// <summary>
/// Shared plumbing for the live contract tests (framework guideline 09 §9.3): one real client for the whole run (one
/// rate limit), a reachability preflight that runs once, and <see cref="Warn"/> for things a person should act on
/// although the test passed.
/// </summary>
/// <remarks>
/// Run only these: <c>dotnet test --project src/EcoHarmonogramApiClient.Tests --treenode-filter '/**[Category=LiveApi]'</c>.
/// Every live class carries <c>[Category(LiveApi.Category)]</c>, <c>[NotInParallel(LiveApi.Serial)]</c> and a
/// <c>[Before(HookType.Class)]</c> hook calling <see cref="EnsureReachableAsync"/>.
/// </remarks>
internal static class LiveApi
{
    public const string Category = "LiveApi";
    public const string Serial = "LiveApi";

    private static readonly ServiceProvider Services = BuildServices();
    private static readonly Lazy<Task> Preflight = new(CheckReachableAsync);

    /// <summary>The typed client, with the production handler chain (rate limit, empty-response handler).</summary>
    public static IEcoHarmonogramApi Api => Services.GetRequiredService<IEcoHarmonogramApi>();

    /// <summary>
    /// The same named client for raw requests (status, content type, raw bytes): base address
    /// https://www.ecoharmonogram.pl/, same rate limit. Note the empty-response handler is in its chain too.
    /// </summary>
    public static HttpClient Http =>
        Services.GetRequiredService<IHttpClientFactory>().CreateClient(ServiceCollectionExtensions.HttpClientName);

    /// <summary>
    /// A plain HttpClient with no handlers of ours, for the raw wire (e.g. the empty body itself) and for the app's
    /// API on another host. Throttle by hand: these tests make one or two calls each.
    /// </summary>
    public static readonly HttpClient RawHttp = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>
    /// Fails every live class fast, with one clear reason, when ecoharmonogram.pl can't be reached at all, so a
    /// network outage doesn't look like a broken contract in every test. Runs once per test run.
    /// </summary>
    public static Task EnsureReachableAsync() => Preflight.Value;

    private static async Task CheckReachableAsync()
    {
        try
        {
            using var response = await RawHttp.GetAsync(
                "https://www.ecoharmonogram.pl/api/api.php?action=getSchedulePeriods&townId=4549");
            if ((int)response.StatusCode >= 500)
                throw new InvalidOperationException($"ecoharmonogram.pl answered {(int)response.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            throw new InvalidOperationException(
                "Live API preflight: ecoharmonogram.pl is not reachable (" + ex.Message + "). This is a network or " +
                "server outage, not an API change: no live test ran. Re-run when the site is up.", ex);
        }
    }

    /// <summary>
    /// A warning that shows on a passing run: a GitHub annotation, a line in the job summary (best effort) and
    /// stderr for local runs. TUnit hides a passing test's console output, so a plain WriteLine is never seen.
    /// </summary>
    /// <remarks>
    /// TUnit keeps a passing test's console output to itself, so a <c>::warning</c> line printed here would never
    /// reach the GitHub log. The nightly workflow sets <c>LIVE_API_WARNINGS</c> to a file instead and turns each line
    /// into an annotation after the run.
    /// </remarks>
    public static void Warn(string message)
    {
        var oneLine = message.ReplaceLineEndings(" ");
        Console.Error.WriteLine("WARNING (live API): " + oneLine);
        AppendBestEffort(Environment.GetEnvironmentVariable("LIVE_API_WARNINGS"), oneLine);
        AppendBestEffort(Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY"), "- ⚠️ " + oneLine);
    }

    // No BOM: these files are read line by line (annotations) or rendered as Markdown (the job summary).
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static void AppendBestEffort(string? path, string line)
    {
        if (string.IsNullOrEmpty(path)) return;
        try { File.AppendAllText(path, line + Environment.NewLine, Utf8NoBom); }
        catch (IOException) { /* best effort: never fail a test over its warning */ }
    }

    /// <summary>Today in Poland, as the calendar endpoint computes it (periods are Polish dates).</summary>
    public static DateOnly PolishToday()
    {
        var warsaw = TimeZoneInfo.FindSystemTimeZoneById("Europe/Warsaw");
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, warsaw).DateTime);
    }

    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        services.AddEcoHarmonogramApiClient();
        return services.BuildServiceProvider();
    }
}
