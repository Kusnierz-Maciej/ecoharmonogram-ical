# Configuration

Every setting lives in `src/EcoHarmonogramIcal/appsettings.json` with its default, built into the image.
Override any of them with an environment variable (`Section__Key`, array items as `Section__List__0__Key`). In
Docker, as in apcoa-flow-mcp and listonic-mcp: **secrets** (the API keys) go in `.env` (template `docker/example.env`,
loaded with `env_file`), and **every other setting** is listed in `docker/docker-compose.prod.yml` under
`environment:` with its default, commented out. A test
(`SettingsTests.Secrets_are_in_example_env_and_every_other_setting_in_the_compose_file`) keeps both in sync with
`appsettings.json`.

Invalid values stop the app at start with a readable message (exit code ≠ 0) instead of misbehaving later.

## Settings

| Setting | Default | Meaning |
|---|---|---|
| `Security__ApiKeys__N` | — (none) | Allowed `apiKey` GUIDs. None configured = no authentication. Keep them in `.env`. |
| `Security__ClientIdLength` | `8` | Length (4–64) of the client id written to logs and spans instead of the key: the first N hex chars of the key's SHA-256. `8` matches logs since v1.1.1; a longer id starts with the shorter one. |
| `Calendar__MaxNameLength` | `100` | Longest accepted `name=` (the calendar's display name), 1–1000 characters; longer is a `400`. |
| `UrlBuilder__Enabled` | `true` | Serve the URL builder page at `/` and its `/lookup/*` endpoints ([CALENDAR-URL.md](CALENDAR-URL.md#url-builder-page)). `false`: both are gone (404); the calendar is unaffected. |
| `Cache__DefaultDuration` | `1.00:00:00` | Cache lifetime for keys no prefix entry matches. |
| `Cache__Durations__N__Prefix` / `__Duration` | `calendar` / `1.00:00:00`, `lookup` / `00:10:00` | Per-prefix cache lifetime; the first matching prefix wins. `calendar`: the calendar files. `lookup`: the URL builder's answers (town lists, street lists, an address's property types and waste types), which only need to last one editing session. |
| `RateLimit__TokenLimit` | `15` | Outbound limit on ecoharmonogram.pl calls: burst size (1–1000). |
| `RateLimit__ReplenishmentPeriod` | `00:00:00.5` | Then one more call per period (> 0, ≤ 1 min); 0.5 s = 2 calls/s. Extra calls wait, never fail. |
| `Logging__LogLevel__Default` | `Information` | App logs: one summary line per calendar request plus the lookup steps. |
| `Logging__LogLevel__Microsoft.AspNetCore` | `Warning` | Framework noise (routing, result writing) off. |
| `Logging__LogLevel__Microsoft.AspNetCore.Hosting.Diagnostics` | `Information` | One start + one finished line per request (status, duration). The `apiKey` value is replaced by the client id; `/alive` and `/health` probes are not logged. |
| `Logging__LogLevel__System.Net.Http.HttpClient` | `Information` | Each ecoharmonogram.pl call with its **full URL** (the API is public), status and duration. `Warning` quiets it. |
| `Logging__LogLevel__System.Net.Http.HttpClient.EcoHarmonogram.ClientHandler` | `Warning` | Drops the second, wire-level pair of lines per call (the kept pair includes rate-limit wait time). |
| `Logging__Console__FormatterName` / `__FormatterOptions__SingleLine` / `__IncludeScopes` | `simple` / `true` / `true` | One readable line per entry for `docker logs`, with request scopes (`TraceId`, `RequestId`, `Client`). |
| `Telemetry__Enabled` | `false` | Export traces + logs over OTLP, see [OPENTELEMETRY.md](OPENTELEMETRY.md). Console logs stay on either way. |
| `Telemetry__OtlpEndpoint` | `http://localhost:4317` | Absolute http(s) OTLP endpoint, e.g. `http://alloy:4317`. |
| `AllowedHosts` | `*` | ASP.NET Core host filtering. |

`appsettings.Development.json` only shortens the calendar cache to 10 seconds.

## The TimeSpan trap

.NET reads `"24:00:00"` as **24 days**, not 24 hours (hours above 23 roll into days). Write one day as
`1.00:00:00`. v1.2.0 shipped `"24:00:00"` and cached calendars for 24 days; durations are now capped at 7 days, so
this mistake fails at start.

## Outbound rate limit: what a burst looks like

One uncached `/calendar` request makes 4 calls in a row (`getTowns`, `getSchedulePeriods`, `getStreets`,
`getSchedules`); a cache hit makes none.

| Situation | Calls |
|---|---|
| Cache hit | 0 |
| One cold address | 4, within about a second |
| One person subscribing to 2–3 addresses at once | 8–12: the realistic peak |
| Two requests for the same cold address at the same moment | 4: the second waits for the first and reads the cache |
| Same address with a different `exclude=`, `name=` or letter case | 4 each: those are separate cache keys (every parameter that changes the calendar is in the key; `name=` keeps its case) |

Calendar apps refresh subscriptions every few hours (Google about every 8–24 h, Apple 5 min to 1 week, user
setting); with the one-day cache the usual load is one 4-call burst per address per day. A burst of 15 covers about
3 cold addresses at once, then one cold address every 2 s.

### Timeouts and retries

Each call to ecoharmonogram.pl gets 3 s per attempt and up to 3 attempts. A timeout, network error, 5xx, 408 or 429
is retried after a short exponential backoff with jitter (from 0.25 s, at most 0.5 s); an empty answer (the API's
"bad request") and other 4xx are not. Worst case, one call gives up after 10 s, not counting time spent waiting
for a rate-limit token: each retry takes a token like any other call. A call that still fails is answered with a 502.
These timings are fixed in code (`EcoHarmonogramResilience`), not configuration.

## Health checks

| Endpoint | Checks | Used by |
|---|---|---|
| `/alive` | the process answers; no upstream calls | Docker `healthcheck:` (every 30 s) |
| `/health` | also that ecoharmonogram.pl answers (cached 5 min, so probes don't use up the rate limit) | manual checks, an uptime monitor |

Both are public (no `apiKey`), not traced, and their request lines are not logged.
