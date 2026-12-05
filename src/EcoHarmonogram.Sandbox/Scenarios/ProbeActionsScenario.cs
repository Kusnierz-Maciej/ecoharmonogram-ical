using System.Text;
using System.Text.Json;
using EcoHarmonogram.Sandbox.Dumping;
using EcoHarmonogramApiClient;
using Microsoft.Extensions.DependencyInjection;

namespace EcoHarmonogram.Sandbox.Scenarios;

/// <summary>
/// WHAT: READ-ONLY. Resolves one real address with the typed client, then sends raw requests to
/// <c>/api/api.php</c> through the same named client (rate limit and dumps included): the four actions we use as
/// GET and as POST form bodies (with and without the mobile app's extra parameters), town-name variants,
/// <c>getTownsForCommunity</c>, missing and invalid parameters, unknown / empty / differently cased actions, and a
/// list of candidate action names. About 80 requests; the rate limit spreads them over ~40 s.
///
/// WHY: Phase 1 of docs/API-WORK-PLAN.md: find every action the service knows and how it reports errors, before
/// documenting them. Candidates come from the Home Assistant / other open-source clients (getTownsForCommunity, the
/// app's funcVersion/appVersion/systemId/clientId/lng and getStreets' groupId/choosedStreetIds) and from the
/// widget API's names on pluginecoapi.ecoharmonogram.pl (townsForCommunity, streetsForTown,
/// schedulePeriodsWithDataForCommunity).
///
/// Args: [town] [street] [number], default "Tarnowskie Góry" "Rynek" "4".
///
/// FOUND (2026-11-30), a Tarnowskie Góry address, 76 requests:
/// - Five actions answer: getTowns, getSchedulePeriods, getStreets, getSchedules and getTownsForCommunity
///   (communityId → the community's towns; same Town shape, but icon / isStrNmrReq null). All 26 other
///   candidates, lower/upper-case action names, an empty or missing action: empty body. Action names are
///   case-sensitive.
/// - Every response is 200, Content-Type text/html; charset=UTF-8, body starts with a UTF-8 BOM (EF BB BF);
///   getSchedules with lng=en adds a newline after the BOM. Errors are NOT signalled: unknown action, missing
///   required parameter, non-numeric id (townId=abc) and unknown schedulePeriodId all return the BOM alone
///   (3 bytes). Unknown numeric ids return empty lists instead (townId=0 / 999999999 → schedulePeriods[];
///   unknown streetId → schedules[], scheduleDescription[], no street/town/schedulePeriod keys).
/// - GET query and POST form-urlencoded give byte-identical answers; the app's extra parameters
///   (funcVersion, appVersion, systemId, clientId) change nothing. lng=en translates the texts (footer).
/// - All numbers are JSON strings ("id":"4549"), except Town.schedulePeriodId (number, always 1) and
///   getStreets.type (number). Polish characters are \u-escaped. Dates: "yyyy-MM-dd"; changeDate
///   "yyyy-MM-dd HH:mm:ss".
/// - getTowns: case-insensitive and diacritics-insensitive ("tarnowskie gory" matches), and a prefix/substring
///   match ("Tarno" → 10 towns). Empty or missing townName → all 6949 towns, 1.3 MB. customApp=gdansk
///   changes the town set.
/// - getSchedulePeriods for Tarnowskie Góry: one period (2026), id 11918 (the 2025 id in the .http files,
///   11341, is gone).
/// - getStreets: blank streetName/number → street "id" is a COMMA-SEPARATED list of ids (Street.Id is int:
///   would not deserialize); type 1 (no name), 2 (name, or name+number), 3 (house number with a letter suffix: 2
///   streets, the plain number's single-family one and a "Bloki" entry with empty numbers). Street name match is case-insensitive.
///   groupId=1 + empty choosedStreetIds: same streets, 2 bytes shorter (search differs).
/// - getSchedules: schedulePeriodId can be omitted (same answer). scheduleDescription entries also carry
///   month/days/year/scheduleDescriptionId copied from some schedule row: meaningless, ignore them.
/// </summary>
public sealed class ProbeActionsScenario : IScenario
{
    public string Name => "probe-actions";
    public string Description => "Read-only: every known/candidate action, GET vs POST, missing params, errors.";

    // Parameters the mobile app (and every open-source client copying it) sends with each call.
    private static readonly (string, string)[] AppParams =
    [
        ("funcVersion", "3"), ("appVersion", "107"), ("systemId", "1"), ("clientId", "0123456789abcdef"), ("lng", "pl"),
    ];

    private static readonly string[] CandidateActions =
    [
        // api.php analogues of the widget API's endpoints
        "getTownsForCommunity", "getStreetsForTown", "getSchedulePeriodsWithDataForCommunity",
        // singular / plural variants of what we use
        "getTown", "getStreet", "getSchedule", "getSchedulePeriod", "getScheduleDescriptions",
        // things a municipal waste app plausibly has
        "getCommunities", "getCommunity", "getCustomApps", "getApps", "getApp", "getConfig", "getSettings",
        "getVersion", "getInfo", "getNews", "getMessages", "getNotifications", "getProvinces", "getDistricts",
        "getWasteTypes", "getPszok", "getContact", "getFaq",
    ];

    public async Task RunAsync(IServiceProvider services, DumpRun run, string[] args, CancellationToken ct)
    {
        var townName = args.ElementAtOrDefault(0) ?? "Tarnowskie Góry";
        var streetName = args.ElementAtOrDefault(1) ?? "Rynek";
        var number = args.ElementAtOrDefault(2) ?? "4";

        var api = services.GetRequiredService<IEcoHarmonogramApi>();
        var http = services.GetRequiredService<IHttpClientFactory>().CreateClient(ServiceCollectionExtensions.HttpClientName);
        var probe = new Prober(http, run);

        // ── 0. Resolve a real address with the typed client (the app's own path) ────────────────────────────
        run.Log($"== 0. typed client: {townName} / {streetName} {number}");
        var town = (await api.GetTownsAsync(new() { TownName = townName }, ct)).Towns
            .First(t => string.Equals(t.Name, townName, StringComparison.OrdinalIgnoreCase));
        var periods = (await api.GetSchedulePeriodsAsync(new() { TownId = town.Id }, ct)).SchedulePeriods;
        var period = periods.OrderByDescending(p => p.EndDate, StringComparer.Ordinal).First();
        var streets = (await api.GetStreetsAsync(new()
            { TownId = town.Id, SchedulePeriodId = period.Id, StreetName = streetName, Number = number }, ct)).Streets;
        var street = streets.First();
        await api.GetSchedulesAsync(new() { StreetId = street.Id, SchedulePeriodId = period.Id }, ct);
        run.Log($"   town={town.Id} community={town.CommunityId} period={period.Id} ({period.StartDate}..{period.EndDate}) " +
                $"street={street.Id} streets={streets.Count}");

        var townId = town.Id.ToString();
        var communityId = town.CommunityId.ToString();
        var periodId = period.Id.ToString();
        var streetId = street.Id.ToString();

        var known = new (string Action, (string, string)[] Params)[]
        {
            ("getTowns", [("townName", townName)]),
            ("getSchedulePeriods", [("townId", townId)]),
            ("getStreets", [("townId", townId), ("schedulePeriodId", periodId), ("streetName", streetName), ("number", number)]),
            ("getSchedules", [("streetId", streetId), ("schedulePeriodId", periodId)]),
        };

        // ── 1. Known actions: GET (raw bytes), POST form, POST form + app params ──────────────────────────────
        run.Log("== 1. known actions: GET / POST / POST+app params");
        foreach (var (action, p) in known)
        {
            await probe.Get("GET", [("action", action), .. p], ct);
            await probe.Post("POST", [("action", action), .. p], ct);
            await probe.Post("POST+app", [("action", action), .. p, .. AppParams], ct);
        }

        // ── 2. getTowns name matching ─────────────────────────────────────────────────────────────────────────
        run.Log("== 2. getTowns name variants");
        await probe.Get("empty name", [("action", "getTowns"), ("townName", "")], ct);
        await probe.Get("no townName", [("action", "getTowns")], ct);
        await probe.Get("lower case", [("action", "getTowns"), ("townName", townName.ToLowerInvariant())], ct);
        await probe.Get("upper case", [("action", "getTowns"), ("townName", townName.ToUpperInvariant())], ct);
        await probe.Get("prefix", [("action", "getTowns"), ("townName", townName[..Math.Min(5, townName.Length)])], ct);
        await probe.Get("no diacritics", [("action", "getTowns"), ("townName", RemoveDiacritics(townName))], ct);
        await probe.Get("unknown town", [("action", "getTowns"), ("townName", "Xyzzyqwerty")], ct);
        await probe.Get("customApp=gdansk", [("action", "getTowns"), ("townName", ""), ("customApp", "gdansk")], ct);

        // ── 3. getTownsForCommunity ───────────────────────────────────────────────────────────────────────────
        run.Log("== 3. getTownsForCommunity");
        await probe.Get("GET", [("action", "getTownsForCommunity"), ("communityId", communityId)], ct);
        await probe.Post("POST+app", [("action", "getTownsForCommunity"), ("communityId", communityId), .. AppParams], ct);
        await probe.Get("no communityId", [("action", "getTownsForCommunity")], ct);

        // ── 4. getStreets variants ────────────────────────────────────────────────────────────────────────────
        run.Log("== 4. getStreets variants");
        await probe.Get("no number", [("action", "getStreets"), ("townId", townId), ("schedulePeriodId", periodId), ("streetName", streetName), ("number", "")], ct);
        await probe.Get("no street name", [("action", "getStreets"), ("townId", townId), ("schedulePeriodId", periodId), ("streetName", ""), ("number", "")], ct);
        await probe.Get("number+a", [("action", "getStreets"), ("townId", townId), ("schedulePeriodId", periodId), ("streetName", streetName), ("number", number + "a")], ct);
        await probe.Get("lower-case street", [("action", "getStreets"), ("townId", townId), ("schedulePeriodId", periodId), ("streetName", streetName.ToLowerInvariant()), ("number", number)], ct);
        await probe.Get("groupId+choosed", [("action", "getStreets"), ("townId", townId), ("schedulePeriodId", periodId), ("streetName", streetName), ("number", number), ("groupId", "1"), ("choosedStreetIds", "")], ct);

        // ── 5. getSchedules variants ──────────────────────────────────────────────────────────────────────────
        run.Log("== 5. getSchedules variants");
        await probe.Get("lng=en", [("action", "getSchedules"), ("streetId", streetId), ("schedulePeriodId", periodId), ("lng", "en")], ct);
        await probe.Get("no period", [("action", "getSchedules"), ("streetId", streetId)], ct);
        foreach (var other in periods.Where(p => p.Id != period.Id).Take(2))
            await probe.Get($"other period {other.Id} ({other.StartDate}..{other.EndDate})", [("action", "getSchedules"), ("streetId", streetId), ("schedulePeriodId", other.Id.ToString())], ct);

        // ── 6. Missing / invalid parameters ───────────────────────────────────────────────────────────────────
        run.Log("== 6. missing / invalid parameters");
        foreach (var (action, _) in known.Skip(1))
            await probe.Get("no params", [("action", action)], ct);
        await probe.Get("townId=0", [("action", "getSchedulePeriods"), ("townId", "0")], ct);
        await probe.Get("townId=abc", [("action", "getSchedulePeriods"), ("townId", "abc")], ct);
        await probe.Get("townId=999999999", [("action", "getSchedulePeriods"), ("townId", "999999999")], ct);
        await probe.Get("streetId=999999999", [("action", "getSchedules"), ("streetId", "999999999"), ("schedulePeriodId", periodId)], ct);
        await probe.Get("periodId=999999999", [("action", "getStreets"), ("townId", townId), ("schedulePeriodId", "999999999"), ("streetName", streetName), ("number", number)], ct);

        // ── 7. Action handling ────────────────────────────────────────────────────────────────────────────────
        run.Log("== 7. action handling");
        await probe.Get("no action", [], ct);
        await probe.Get("empty action", [("action", "")], ct);
        await probe.Get("unknown action", [("action", "noSuchAction")], ct);
        await probe.Post("unknown action POST+app", [("action", "noSuchAction"), .. AppParams], ct);
        await probe.Get("lower-case action", [("action", "gettowns"), ("townName", townName)], ct);
        await probe.Get("upper-case action", [("action", "GETTOWNS"), ("townName", townName)], ct);

        // ── 8. Candidate actions (context params so a real handler has what it needs) ─────────────────────────
        run.Log("== 8. candidate actions");
        (string, string)[] context =
            [("townId", townId), ("communityId", communityId), ("schedulePeriodId", periodId), ("streetId", streetId)];
        foreach (var action in CandidateActions)
            await probe.Get("candidate", [("action", action), .. context], ct);

        run.Log("== summary");
        foreach (var line in probe.Summary)
            run.Log("   " + line);
    }

    private static string RemoveDiacritics(string s)
    {
        var map = new Dictionary<char, char>
        {
            ['ą'] = 'a', ['ć'] = 'c', ['ę'] = 'e', ['ł'] = 'l', ['ń'] = 'n', ['ó'] = 'o', ['ś'] = 's', ['ź'] = 'z', ['ż'] = 'z',
            ['Ą'] = 'A', ['Ć'] = 'C', ['Ę'] = 'E', ['Ł'] = 'L', ['Ń'] = 'N', ['Ó'] = 'O', ['Ś'] = 'S', ['Ź'] = 'Z', ['Ż'] = 'Z',
        };
        return new string(s.Select(c => map.GetValueOrDefault(c, c)).ToArray());
    }

    /// <summary>Sends raw requests and logs a one-line digest of each response (the dump has the full exchange).</summary>
    private sealed class Prober(HttpClient http, DumpRun run)
    {
        private const string Path = "api/api.php";

        public List<string> Summary { get; } = [];

        public Task Get(string label, (string Name, string Value)[] query, CancellationToken ct) =>
            Send(label, new HttpRequestMessage(HttpMethod.Get, Path + (query.Length == 0 ? "" : "?" + Encode(query))), query, ct);

        public Task Post(string label, (string Name, string Value)[] form, CancellationToken ct) =>
            Send(label, new HttpRequestMessage(HttpMethod.Post, Path)
            {
                Content = new FormUrlEncodedContent(form.Select(p => KeyValuePair.Create(p.Name, p.Value))),
            }, form, ct);

        private async Task Send(string label, HttpRequestMessage request, (string Name, string Value)[] ps, CancellationToken ct)
        {
            var action = ps.FirstOrDefault(p => p.Name == "action").Value ?? "(none)";
            using var response = await http.SendAsync(request, ct);
            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var text = Encoding.UTF8.GetString(bom ? bytes[3..] : bytes);
            var line = $"{action,-40} {label,-28} {request.Method,-4} {(int)response.StatusCode} " +
                       $"{response.Content.Headers.ContentType?.ToString() ?? "-",-30} {bytes.Length,7} B{(bom ? " BOM" : "")}  {Digest(text)}";
            run.Log(line);
            Summary.Add(line);
        }

        private static string Encode((string Name, string Value)[] ps) =>
            string.Join('&', ps.Select(p => $"{Uri.EscapeDataString(p.Name)}={Uri.EscapeDataString(p.Value)}"));

        /// <summary>JSON: top-level keys with array counts; otherwise the first characters.</summary>
        private static string Digest(string text)
        {
            if (text.Length == 0) return "(empty)";
            try
            {
                using var doc = JsonDocument.Parse(text);
                return doc.RootElement.ValueKind switch
                {
                    JsonValueKind.Object => "{" + string.Join(", ", doc.RootElement.EnumerateObject().Select(Describe)) + "}",
                    JsonValueKind.Array => $"[{doc.RootElement.GetArrayLength()}]",
                    _ => Truncate(doc.RootElement.GetRawText()),
                };
            }
            catch (JsonException)
            {
                return "not JSON: " + Truncate(text.ReplaceLineEndings(" "));
            }
        }

        private static string Describe(JsonProperty p) => p.Value.ValueKind switch
        {
            JsonValueKind.Array => $"{p.Name}[{p.Value.GetArrayLength()}]",
            JsonValueKind.Object => $"{p.Name}{{}}",
            _ => $"{p.Name}={Truncate(p.Value.GetRawText(), 40)}",
        };

        private static string Truncate(string s, int max = 160) => s.Length <= max ? s : s[..max] + "…";
    }
}
