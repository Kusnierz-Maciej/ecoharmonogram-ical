# Logging and OpenTelemetry

Two layers, same pattern as apcoa-flow-mcp and listonic-mcp:

1. **Console logs, always on.** Single line per entry with scopes, readable in `docker logs`. This is
   the fallback: it keeps working whether telemetry is off, misconfigured or the collector is down.
2. **OTLP export of traces and logs, opt-in** (`Telemetry:Enabled`, off by default) to a self-hosted stack
   (Alloy → Tempo + Loki).

## What a request logs

```
info: Microsoft.AspNetCore.Hosting.Diagnostics[1] => SpanId:…, TraceId:…, RequestId:… Request starting HTTP/1.1 GET http://…/calendar?apiKey=666ff6cc&townName=Tarnowskie%20G%C3%B3ry&streetName=Rynek&houseNumber=4 - - -
info: System.Net.Http.HttpClient.EcoHarmonogram.LogicalHandler[101] => … => Client:666ff6cc => … End processing HTTP request after 22.5ms - 200
info: …GetEcoHarmonogramQuery.Handler[0] => … Resolved town 'Tarnowskie Góry' (id=4549)
…
info: …GetEcoHarmonogramQuery.Endpoint[0] => … => Client:666ff6cc Calendar Tarnowskie Góry / Rynek 4: 75 entries, cache miss
info: Microsoft.AspNetCore.Hosting.Diagnostics[2] => … Request finished HTTP/1.1 GET http://…/calendar?apiKey=666ff6cc&… - 200 18014 text/calendar;+charset=utf-8 201.5ms
```

- **The `apiKey` never appears.** Every logging provider (console and OTLP) is wrapped
  (`Infrastructure/Logging/RedactingLoggerProvider.cs`): `apiKey=<value>` in any message or structured value
  becomes `apiKey=<client id>`, whatever category wrote it. That includes ASP.NET Core's own request lines, which
  are written before any middleware runs. The client id is the first `Security:ClientIdLength` (default 8) hex
  characters of SHA-256 of the key, the same id the logs have shown since v1.1.1.
- **`Client:<id>` scope** on every line inside a request that carries a key, so one calendar client's requests can
  be found together. ASP.NET Core's start/finish lines come before and after that scope; they show the id in the URL.
- **Outbound URLs are logged in full** (.NET shows `?*` by default): ecoharmonogram.pl is a public API and its
  query strings (town, street, ids) carry no secrets. They are what makes a wrong calendar traceable.
- **One summary line per request** (`Calendar <town> / <street> <number>: …`): entry count and cache hit/miss, or the
  reason it failed.
- Health probes (`/alive`, `/health`) are not logged.
- Unhandled exceptions: ecoharmonogram.pl failures (error status, network, timeout) give one warning line and a
  `502` problem response; anything else gives the framework's error line and a `500`.

## Local testing with the Aspire dashboard

```sh
brew install --cask microsoft/aspire/aspire   # once
aspire dashboard run
```

Then run the app with telemetry on:

```sh
Telemetry__Enabled=true Telemetry__OtlpEndpoint=http://localhost:4317 \
  dotnet run --project src/EcoHarmonogramIcal
```

Open **http://localhost:18888** → Traces or Structured Logs → service `ecoharmonogram-ical`. Each request is
one trace; its log lines share its `TraceId`.

## Production

In `docker-compose.prod.yml` (uncomment):

```yaml
- Telemetry__Enabled=true
- Telemetry__OtlpEndpoint=http://alloy:4317
```

The container must resolve the collector by name: when Alloy runs in its own compose project, join its shared
network. `docker-compose.prod.yml` has both `networks:` blocks ready, commented out. Rebuild (not restart) the
project after changing networks or env vars.

With OTLP on, don't also ship the container's stdout to Loki (e.g. a `logging=enabled` label for a Docker log
scraper): the same lines would arrive twice.

## Traces

| Source | Spans |
|---|---|
| ASP.NET Core instrumentation | the request (root), e.g. `GET calendar`; unhandled exceptions recorded. `url.query` has the client id in place of the key. `/alive`, `/health`, `/openapi` and the favicon are not traced. |
| `EcoHarmonogram` (app) | one **phase span** per step, so a trace shows which call took the time: `eco.town`, `eco.period`, `eco.street`, `eco.schedules`, `eco.build_calendar`. A cache hit has none. |
| `System.Net.Http` | each ecoharmonogram.pl call, with its full URL (`url.full`). |

**Business tags** on the request span:

| Tag | Value |
|---|---|
| `eco.client` | client id (hashed `apiKey`) |
| `eco.town`, `eco.street`, `eco.house_number`, `eco.district`, `eco.side`, `eco.exclude`, `eco.name` | the request's address, choices, filter and calendar name |
| `eco.town_id`, `eco.period_id`, `eco.street_id` | what the lookup resolved (cache miss only) |
| `eco.results.count` | calendar entries returned |
| `eco.cache` | `hit` / `miss` |
| `eco.outcome` | see below |

**Outcomes.** Every value except `ok` sets span status **Error**:

| `eco.outcome` | Meaning | HTTP |
|---|---|---|
| `ok` | calendar returned | 200 |
| `validation_failed` | town, street or house number missing | 400 |
| `town_not_found`, `town_ambiguous` | no town / several towns with that name | 400 |
| `no_active_period` | no schedule period covers today or starts within 31 days | 400 |
| `street_not_found`, `street_ambiguous` | no street / several streets for that address | 400 |
| `serialize_failed` | the iCalendar could not be written | 500 |
| `upstream_error` | ecoharmonogram.pl answered an error status, timed out or was unreachable | 502 |
| `error` | any other unhandled exception | 500 |

Useful TraceQL:

```
{ status = error }
{ span.eco.outcome = "street_not_found" }
{ span.eco.client = "666ff6cc" }
{ span.eco.cache = "miss" && duration > 2s }
```

> **Personal data:** spans and logs carry the subscribed addresses (town, street, house number). That's intended
> for a self-hosted stack: don't point `Telemetry:OtlpEndpoint` at a shared or third-party backend without revisiting
> this.

Telemetry off costs effectively nothing: with no listener, `StartActivity` returns `null` and every tag call is a
null check.
