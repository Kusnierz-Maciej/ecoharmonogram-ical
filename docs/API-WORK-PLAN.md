# API documentation, live tests and sandbox — work plan

Status: **planned** (2026-11-30). Starts on branch `docs/api-reference`, cut from `main` **after** the
observability work (logging, telemetry, cache settings, rate limit, health checks; target v1.3.0) is merged.

Follows the shared guidelines in `~/GitPersonal/unofficial-mcp-framework` (08 sandbox, 09 testing, 16 API
migration); listonic-mcp and apcoa-flow-mcp are the reference implementations.

## Phase 0 — groundwork

- [ ] `AddEcoHarmonogramApiClient(Action<HttpClient>)` → `Action<IHttpClientBuilder>` hook, so the sandbox can attach
      a handler innermost (framework §3.4).
- [ ] Rate limiter lives in `EcoHarmonogramApiClient`, shared by API, sandbox and live tests.
- [ ] `src/EcoHarmonogram.Sandbox` console project: `DumpingHttpHandler` → `out/<UTC>/NNNN_GET_<action>.http` (full
      request + response), `run.log`, `meta.txt`; `out/` gitignored; no arguments = list scenarios.
- [ ] Sandbox section in `CLAUDE.md` (as in apcoa/listonic).

## Phase 1 — discover every endpoint

- [ ] List every `action=` the service knows: ecoharmonogram.pl web JS, the mobile app (web build / APK strings),
      the Bruno and `.http` collections.
- [ ] Sandbox `probe-actions`: read-only GET per candidate action; unknown actions; missing parameters; GET vs POST
      with form body (the Bruno collection hints at `form-urlencoded`).
- [ ] Record findings as dated `FOUND (YYYY-MM-DD)` lines in the scenario headers.

## Phase 2 — document every endpoint (`docs/API-NOTES.md`)

- [ ] Per action: parameters (required/optional), response shape with an example, encodings (date formats —
      `Handler` relies on `DateOnly.Parse` / `DateTime.Parse(ChangeDate)`; numbers, booleans, Polish characters,
      case sensitivity), error behaviour (status codes, errors returned as 200).
- [ ] Odd cases: duplicate town names, street groups (`StreetGroups` / `StreetGroup`), house-number ranges and
      letter suffixes (`12a`), overlapping schedule periods, empty schedules, the year boundary.
- [ ] Rate-limit / blocking behaviour, if any (probe gently).
- [ ] Endpoints we don't use yet: documented, marked "not used".
- [ ] **"Contracts guarded by live tests"** table: contract | code that relies on it | test.
- [ ] **"Trusted, not tested"** list.

## Phase 3 — sandbox scenarios (each with a `WHAT / WHY / FOUND` header)

- [ ] `dump-towns`, `dump-periods`, `dump-streets`, `dump-schedules`
- [ ] `calendar-flow` — the full flow plus the generated `.ics`
- [ ] `edge-cases` — ambiguous town, street groups, house-number formats, `exclude` names
- [ ] `probe-actions` — from Phase 1
- [ ] `investigate-address` — `SANDBOX_TOWN` / `SANDBOX_STREET` / `SANDBOX_NUMBER`, dumps everything for one address

## Phase 4 — live contract tests (`[Category("LiveApi")]`, `[NotInParallel]`)

- [ ] `LiveApi` helper: `Warn()` (GitHub annotation + step summary + stderr); upfront reachability check so a
      network outage fails fast instead of looking like an API change.
- [ ] Saved, dated list of test addresses across several towns, picked at random (replaces the hard-coded
      Tarnowskie Góry / Rynek 4).
- [ ] One test per contract in the API-NOTES table: response shape per action, date formats, case-insensitive town
      match, exactly one street per house number, the active period covers today, schedule days fall within their
      month, errors returned as 200.
- [ ] Coverage / warning tests: a new waste type (`ScheduleDescription`) → `Warn`; a saved town disappearing → fail.
- [ ] Move `CalendarFlowE2ETests` and `DiscoveryFlowTests` into this structure, drop duplicates.
- [ ] Commands: offline `--treenode-filter '/**[Category!=LiveApi]'`, live `[Category=LiveApi]`.
- [ ] Optional: nightly CI job for the live tests.

## Phase 5 — code and comments

- [ ] XML doc comments on `IEcoHarmonogramApi` and every model, linking to their API-NOTES sections.
- [ ] Models match what the API really returns (nullability, types; unused fields marked).
- [ ] Fix `Handler` assumptions the probes disprove (culture-dependent date parsing, `DateTime.Now` vs Polish time),
      each with a regression unit test.
- [ ] Bruno and `.http` collections cover every documented action.

## Phase 6 — wrap-up

- [ ] README index: `docs/API-NOTES.md`, `docs/OPENTELEMETRY.md`, `docs/CONFIGURATION.md`, sandbox how-to.
- [ ] Version bump (1.4.0) after review.
