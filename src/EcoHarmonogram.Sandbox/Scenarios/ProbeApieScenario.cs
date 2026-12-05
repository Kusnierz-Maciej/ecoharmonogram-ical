using System.Text;
using System.Text.Json;
using EcoHarmonogram.Sandbox.Dumping;
using EcoHarmonogramApiClient;
using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogram.Sandbox.Scenarios;

/// <summary>
/// WHAT: READ-ONLY. About 10 POSTs to the mobile app's own API, <c>https://apie.ecoharmonogram.pl/ecoapp/v1/app/v1</c>
/// (towns → schedulePeriods → streets → schedule), through the same named client (rate limit and dumps included),
/// with and without the app's default parameters.
///
/// WHY: the Android app (pl.codever.ecoharmonogram 1.1.144, read 2026-11-30 with jadx: RestApiKtl, HecoHttpClient,
/// AppDataProvider.addDefaultParams) no longer calls api.php. If api.php is the legacy API, this is where the
/// service is going, and it may answer with real errors.
///
/// [static] 2026-11-30, from the app's code: every call is POST, form-urlencoded, headers X-Requested-With:
/// XMLHttpRequest and Accept: application/json, optional Bearer JWT (only for account features). Default params on
/// every call: communityId, lng (pl/en/uk/ru), customApp, clientId, systemId, phonedata (JSON), appdata (JSON).
/// Response envelope {success, status, data}. Paths: /towns (townName), /schedulePeriods (townId), /streets
/// (townId, schedulePeriodId, streetName, number, groupId, choosedStreetIds), /schedule and /tryGetSchedule (townId,
/// schedulePeriodId, streetName, streetId, number, choosedStreetIds, clientstamps[]), plus /functions, /news,
/// /new, /newscategories, /regulations, /clientData, /appStatus, /weather, /registerHubNotifications, /tips,
/// /checkUpdates, /checkNotifications, /saveAnalitics and account/card endpoints (login, register, userCards…).
///
/// Args: [town] [street] [number], default "Tarnowskie Góry" "Rynek" "4".
///
/// FOUND (2026-11-30), a Tarnowskie Góry address, 10 requests:
/// - Works without a login or the device fingerprint: clientId is the only required default (missing → 400
///   {"success":false,"status":"error","data":{"clientId":{"clientId":"clientId must not be empty"}}}). communityId
///   may be empty; phonedata/appdata are optional. GET with a query string answers the same as POST.
/// - Same data as api.php (town 4549, period 11918, the same street id, the same 50 schedule rows), proper
///   Content-Type application/json, no BOM. Envelope {success, status, data}.
/// - Real errors: missing parameter → 400 with per-field messages (/schedule without streetName). BUT every
///   400 body holds the error object TWICE, back to back (not valid JSON as a whole). townId=abc → 200 and
///   data[] (not an error). Unknown path → 200 text/html, a PHP "Fatal error: Uncaught
///   Slim\Exception\HttpNotFoundException" page with the server's file path.
/// - Shapes differ from api.php: towns have searchName, customName, community_id (snake case), no
///   schedulePeriodId; streets add stampId, evenOdd, g6, and no groups object when there is one match; schedule
///   rows use scheduleDescription_id (+ subschedule_id); scheduleDescription adds scheduleperiod_id, isHtml,
///   sortOrder, visInPlugin, masterId, slaveId and drops the stray month/days/year; the schedule adds
///   schedulegroup_id, scheduleperiod_id, stamp, schstamp, hubtopics (push-notification topics built from the
///   address and our clientId) and clientstamp; no street/town objects.
/// </summary>
public sealed class ProbeApieScenario : IScenario
{
    private const string BaseUrl = "https://apie.ecoharmonogram.pl/ecoapp/v1/app/v1";

    public string Name => "probe-apie";
    public string Description => "Read-only: the mobile app's REST API (apie.ecoharmonogram.pl), ~10 POSTs.";

    public async Task RunAsync(IServiceProvider services, DumpRun run, string[] args, CancellationToken ct)
    {
        var townName = args.ElementAtOrDefault(0) ?? "Tarnowskie Góry";
        var streetName = args.ElementAtOrDefault(1) ?? "Rynek";
        var number = args.ElementAtOrDefault(2) ?? "4";

        var http = services.GetRequiredService<IHttpClientFactory>().CreateClient(ServiceCollectionExtensions.HttpClientName);

        // The app's defaults, minus the device fingerprint (phonedata / appdata are probed separately, empty).
        (string, string)[] defaults =
            [("communityId", ""), ("lng", "pl"), ("customApp", ""), ("clientId", "0123456789abcdef"), ("systemId", "")];

        run.Log("== towns");
        var towns = await Post(http, run, "/towns", [("townName", townName), .. defaults], ct);
        await Post(http, run, "/towns", [("townName", townName)], ct, "no default params");
        await Post(http, run, "/towns", [("townName", townName), .. defaults, ("phonedata", "{}"), ("appdata", "{}")], ct, "with empty phonedata/appdata");
        await Get(http, run, "/towns", [("townName", townName), .. defaults], ct);

        var town = FirstData(towns);
        var townId = Str(town, "id");
        var communityId = Str(town, "communityId");
        run.Log($"   town id={townId} communityId={communityId}");
        if (townId is null) return;

        (string, string)[] withCommunity = [.. defaults.Where(d => d.Item1 != "communityId"), ("communityId", communityId ?? "")];

        run.Log("== schedulePeriods");
        var periods = await Post(http, run, "/schedulePeriods", [("townId", townId), .. withCommunity], ct);
        var periodId = Str(FirstData(periods), "id");
        if (periodId is null) return;

        run.Log("== streets");
        var streets = await Post(http, run, "/streets",
            [("townId", townId), ("schedulePeriodId", periodId), ("streetName", streetName), ("number", number), ("groupId", "1"), ("choosedStreetIds", ""), .. withCommunity], ct);
        var street = streets?.TryGetProperty("data", out var d) == true && d.TryGetProperty("streets", out var s) && s.GetArrayLength() > 0 ? s[0] : (JsonElement?)null;
        var streetId = Str(street, "id");
        if (streetId is null) return;

        run.Log("== schedule");
        (string, string)[] schedule =
            [("townId", townId), ("schedulePeriodId", periodId), ("streetName", streetName), ("streetId", streetId), ("number", number), ("choosedStreetIds", ""), .. withCommunity];
        await Post(http, run, "/schedule", schedule, ct);

        run.Log("== error behaviour");
        await Post(http, run, "/schedulePeriods", [("townId", "abc"), .. withCommunity], ct, "townId=abc");
        await Post(http, run, "/schedule", [("streetId", "999999999"), ("schedulePeriodId", periodId), .. withCommunity], ct, "unknown streetId");
        await Post(http, run, "/noSuchEndpoint", withCommunity, ct, "unknown path");
    }

    private static JsonElement? FirstData(JsonElement? root) =>
        root?.TryGetProperty("data", out var data) == true && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0
            ? data[0] : null;

    private static string? Str(JsonElement? e, string name) =>
        e?.ValueKind == JsonValueKind.Object && e.Value.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText()
            : null;

    private static Task<JsonElement?> Post(HttpClient http, DumpRun run, string path, (string, string)[] form, CancellationToken ct, string label = "") =>
        Send(http, run, new HttpRequestMessage(HttpMethod.Post, BaseUrl + path)
        {
            Content = new FormUrlEncodedContent(form.Select(p => KeyValuePair.Create(p.Item1, p.Item2))),
        }, label, ct);

    private static Task<JsonElement?> Get(HttpClient http, DumpRun run, string path, (string, string)[] query, CancellationToken ct) =>
        Send(http, run, new HttpRequestMessage(HttpMethod.Get,
            BaseUrl + path + "?" + string.Join('&', query.Select(p => $"{Uri.EscapeDataString(p.Item1)}={Uri.EscapeDataString(p.Item2)}"))), "GET", ct);

    private static async Task<JsonElement?> Send(HttpClient http, DumpRun run, HttpRequestMessage request, string label, CancellationToken ct)
    {
        // The app's headers.
        request.Headers.TryAddWithoutValidation("X-Requested-With", "XMLHttpRequest");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        using var response = await http.SendAsync(request, ct);
        var bytes = await response.Content.ReadAsByteArrayAsync(ct);
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = Encoding.UTF8.GetString(bom ? bytes[3..] : bytes).Trim();
        JsonElement? root = null;
        string digest;
        try
        {
            using var doc = JsonDocument.Parse(text);
            root = doc.RootElement.Clone();
            digest = root.Value.ValueKind == JsonValueKind.Object
                ? "{" + string.Join(", ", root.Value.EnumerateObject().Select(p => p.Value.ValueKind switch
                {
                    JsonValueKind.Array => $"{p.Name}[{p.Value.GetArrayLength()}]",
                    JsonValueKind.Object => $"{p.Name}{{{string.Join(",", p.Value.EnumerateObject().Select(c => c.Name))}}}",
                    _ => $"{p.Name}={Cut(p.Value.GetRawText(), 60)}",
                })) + "}"
                : Cut(text, 160);
        }
        catch (JsonException)
        {
            digest = text.Length == 0 ? "(empty)" : "not JSON: " + Cut(text.ReplaceLineEndings(" "), 160);
        }

        run.Log($"   {request.Method} {request.RequestUri?.AbsolutePath} {label} -> {(int)response.StatusCode} " +
                $"{response.Content.Headers.ContentType} {bytes.Length} B{(bom ? " BOM" : "")}  {digest}");
        return root;
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
