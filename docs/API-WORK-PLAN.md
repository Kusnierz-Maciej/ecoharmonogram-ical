# API documentation, live tests and sandbox — work plan

Status: **phases 0–5 done** on branch `docs/api-reference` (cut from `main` after v1.3.0), 2026-11-30; waiting for
review, then the version bump (Phase 6).

## Handoff notes (newest first)

- **2026-12-01, URL builder (branch `feat/url-builder`, for 1.6.0).** Built as planned
  ([below](#future-url-builder-page)). User decisions: the page is **Polish**, served at **`/`**; the street picker is
  **one list per town** (getStreets with a blank name, probed with `probe-street-lists`, guarded by
  `Blank_street_name_lists_the_towns_street_names`), filtered in the browser; the preview is the **next date per
  waste type only**. Added on request: **pasting an existing calendar URL** fills the builder; a key in it that isn't
  accepted opens the key field, and the import continues once a valid key is in. Later the same day (user): the key
  is **step 0 on the page, not a pop-up** ("API key or calendar URL"; the other steps appear once a key is accepted),
  whitespace is stripped from a pasted key, and the street picker matches **contains**, ignoring case, Polish
  characters, spaces and punctuation ("low"/"łow" → Rynek; display filter only, the server still resolves).
  Then (user): step 0 is **one field** taking a key or a whole calendar URL. **Changing the key on a filled form
  replaces only the key**: a working one keeps the form as it is (the URL gets the new key); a wrong one (or a 401
  mid-way) **greys out the form** until a working key is in, then editing carries on. A **new URL** pasted meanwhile
  wins: its key is checked and its values fill the form.
  Then (user): once a key or URL is in, step 0 **collapses to a "Zmień klucz API / adres" button**; with no keys on
  the server it talks only about URLs. The **default calendar name is shown under the name field** (also when a
  custom one is set), worked out by the server (`defaultName`, `CalendarNames`, the calendar's own code). "Skopiowano"
  fades after 3 s. Browser autofill is suppressed on the town/street/number fields (neutral ids, autocomplete off).
  New setting **`UrlBuilder:Enabled`** (default `true`): `false` removes the page and `/lookup/*`, the calendar stays.
  Lookup answers (town and street lists, an address's property types and waste types) get their own cache lifetime:
  **`Cache:Durations` prefix `lookup`, 10 minutes** (user), instead of the 1-day default; calendars keep a day.
  Failures now carry a stable **`reason`** code (the telemetry outcome: `no_active_period`, `town_not_found`, …;
  `QueryResult.NotFound.Reason`) in the lookups' problems; the page shows its own Polish text for it and keeps the
  chosen town visible above the error (found with Warszawa, gm. Wronki: no periods at all).
  Then (user): the hint to name calendars subscribed with different exclusions is **removed** (the default name
  shown under the field stays); the calendar URL is shown in a code block; "Sprawdź adres" no longer makes the page
  jump up (its height is held while steps 4–5 are rebuilt).
  A pasted URL for **another host** than the page's own (host and port) is rejected like an incomplete one: an error
  in step 0, nothing loaded, its key not used (user).
- **2026-12-01, after 1.6.0 (user).** The page may be cached a day (`Cache-Control: public, max-age=86400`) so
  Cloudflare can serve it; the lookups are `private, no-store` on every answer (set via `OnStarting`, so 401s and the
  exception handler's 502s keep it), since their key is a header a CDN cache key ignores. (The named cache settings
  tried in between were dropped: the user prefers the generic prefix list.)
  **1.6.2 (user): the page's header is removed again**; Cloudflare's Cache Rule sets the page's lifetime itself. The
  lookups keep `private, no-store`. For that `/lookup/address` takes
  `exclude` and marks the waste types (read by the server's `NameKey`, no copy of it in JS). The town/period/street
  rules moved from Handler to `AddressResolver`, shared by the calendar and the lookups; Handler's tests unchanged.
  `X-Api-Key` is accepted only on the lookups (endpoint metadata); the calendar stays query-only.
  User, same day: **with no keys configured, no key anywhere**: the endpoints were already open then (the filter's
  rule, now pinned for every endpoint by `Without_configured_keys_every_endpoint_answers_without_a_key`); the page
  detects it (`/lookup/check` without a key → 204), shows no key field or key notes, ignores a pasted `apiKey` and
  leaves `apiKey=` out of the URL.
- **2026-11-30, 1.4.1 (after deploying 1.4.0).** Accent stripping did nothing in production: the plain Alpine
  image runs globalization-invariant (no ICU), so `exclude=platnosci`, `district=srem`, "Tarnowskie Gory" failed;
  its missing tzdata also made "today" fall back to UTC+1. Fix: base image `aspnet:10.0-alpine-extra` (ICU + tzdata,
  +16 MB compressed, verified in the built image); folding stays the framework's (Unicode decomposition) plus ł → l.
  User decisions: whole-name matching only (no "contains") for `exclude` and `side`; names normalised to lower-case
  ASCII with `_`. Next idea: the URL builder page ([below](#future-url-builder-page)).
- **2026-11-30, nightly CI.** `verify-api-contract.yml` at 03:40 Europe/Warsaw tests the latest `v*` tag (user: the
  released version, not main). It starts doing real work with v1.4.0 (v1.3.0 has no live tests: skipped with a
  notice) and only once the workflow is on main (GitHub runs schedules from the default branch).
- **2026-11-30, follow-up (user's requests).** Built `district=` (must match; still several towns → error),
  `side=` (needed only when an address's entries have different schedules: up to 4 are compared, identical ones
  resolve to the first), and `exclude=` by `NameKey` with contains matching. Found and fixed live: an unknown street
  name returns the whole town (`type` 1, comma-separated ids) → was a 502 in big towns and "multiple streets" in
  villages; now "No street found". README documents the calendar URL. Nightly CI: set up afterwards (below).
- **2026-11-30, phases 2–5 done.** Decisions (user, 2026-11-30): **stay on api.php** (frozen legacy surface the
  open-source integrations depend on); the app's API is documented in `docs/APP-API.md` and the topic is **closed**
  until a separate migration branch ([below](#future-moving-to-the-app-api)), guarded by two canary tests. Found
  and fixed along the way: Refit 13 wraps network failures in `ApiRequestException`, which used to give a 500
  instead of the intended 502. Proposals then: `district`, `side`, comma-safe `exclude` (built in the follow-up).
- **2026-11-30, phases 0–1 done.** See "Phase 1 results".


Follows the shared guidelines in `~/GitPersonal/unofficial-mcp-framework` (08 sandbox, 09 testing, 16 API
migration); listonic-mcp and apcoa-flow-mcp are the reference implementations.

## Phase 0 — groundwork

- [x] `AddEcoHarmonogramApiClient(Action<HttpClient>)` → `Action<IHttpClientBuilder>` hook, so the sandbox can attach
      a handler innermost (framework §3.4).
- [x] Rate limiter lives in `EcoHarmonogramApiClient`, shared by API, sandbox and live tests.
- [x] `src/EcoHarmonogram.Sandbox` console project: `DumpingHttpHandler` → `out/<UTC>/NNNN_GET_<action>.http` (full
      request + response), `run.log`, `meta.txt`; `out/` gitignored; no arguments = list scenarios.
- [x] Sandbox section in `CLAUDE.md` (as in apcoa/listonic).

## Phase 1 — discover every endpoint

- [x] List every `action=` the service knows: ecoharmonogram.pl web JS, the mobile app (web build / APK strings),
      the Bruno and `.http` collections.
- [x] Sandbox `probe-actions`: read-only GET per candidate action; unknown actions; missing parameters; GET vs POST
      with form body (the Bruno collection hints at `form-urlencoded`).
- [x] Record findings as dated `FOUND (YYYY-MM-DD)` lines in the scenario headers.

### Phase 1 results (2026-11-30)

- **Sources read** [static]: open-source clients on GitHub (Home Assistant waste_collection_schedule
  `EcoHarmonogramPL.py`, kzuraw/ecoharmonogram-ics, meloos/ecoharmonogram-api, wChoros/ecoharmonogram-ics,
  lubieniebieski/kiedysmieci, ArturZurawski/cmg_waste_collection); the widget front end `pluginv1.dtsolution.pl`
  (Angular bundle); **the Android app** `pl.codever.ecoharmonogram` 1.1.144 (APK from the user, decompiled with
  jadx, kept in the session scratchpad, not in git). Not available: a web build of the app
  (`mobileapp.ecoharmonogram.pl` is only a URL its webview intercepts) and ecoharmonogram.pl's own site (redirects
  to dtsolution.pl; `/api/` → 403).
- **The app no longer uses `api.php`** [static, probed]: it calls `https://apie.ecoharmonogram.pl/ecoapp/v1/app/v1`
  (`/towns`, `/schedulePeriods`, `/streets`, `/schedule`, `/tryGetSchedule`, plus news, functions, weather,
  regulations, notifications, analytics and account/card endpoints). It serves the same data, with a
  `{success, status, data}` envelope, JSON content type, no BOM, and real 400 validation errors; it needs only a
  `clientId`. Details: the `FOUND` header of `ProbeApieScenario` (`probe-apie`). `api.php` still works, so it is
  the legacy API the open-source clients and we use; it may be switched off one day (cf. APCOA, guideline 16).
- **`api.php` actions** [probed]: `getTowns`, `getSchedulePeriods`, `getStreets`, `getSchedules` (used) and
  `getTownsForCommunity` (not used). 26 other plausible names answer like an unknown action, so the list can't be
  extended by guessing: an unknown action is indistinguishable from a failure (both an empty body).
- **Other hosts, not used** [static]: `apie.ecoharmonogram.pl/v1/functions/v1` (app functions), `pluginecoapi.ecoharmonogram.pl/v1/` (the widget: `townsForCommunity`,
  `streetsForTown`, `schedulePeriodsWithDataForCommunity`, `streets`, `schedules`; multipart POST,
  `{success, data}` envelope), `api.ecoharmonogram.pl/v1/plugin/v1/` (same names), `api.ecoharmonogram.pl/v1/gozads/v1`
  (`/session`: e-declarations) and `apiharmonia-d.dtsolution.pl/usermobile/auth/v1/` (complaints, needs auth).
- **Behaviour**: see the `FOUND` header of `ProbeActionsScenario`. Impact on our code, for Phase 2/5: an empty
  (BOM-only) body is the API's only error signal; `Street.Id` is a comma-separated list when the name or number is
  blank; `getTowns` is a fuzzy (substring, diacritics-insensitive) match; `4a`-style numbers can return a second
  catch-all street ("Bloki").

## Phase 2 — document every endpoint (`docs/API-NOTES.md`)

- [x] Per action: parameters (required/optional), response shape with an example, encodings, error behaviour.
- [x] Odd cases: duplicate town names, street groups, property types (`sides`), letter suffixes (`4a`),
      overlapping periods, empty schedules, the year boundary, invalid days.
- [x] Rate-limit / blocking behaviour: none seen at 2 requests/s; not probed further on purpose.
- [x] Endpoints we don't use yet: `getTownsForCommunity`, other hosts; the app's API in `docs/APP-API.md`.
- [x] **"Contracts guarded by live tests"** table.
- [x] **"Trusted, not tested"** list.

## Phase 3 — sandbox scenarios (each with a `WHAT / WHY / FOUND` header)

- [x] ~~`dump-towns`, `dump-periods`, `dump-streets`, `dump-schedules`~~ → one `investigate-address` (the same four
      steps for one address, raw payloads in the dumps). Decided 2026-11-30: four near-identical scenarios add nothing.
- [x] ~~`calendar-flow`~~ → the live test `Calendar_flow_yields_dated_entries_for_a_saved_address`; the `.ics` is
      built from the same entries and covered by the API's offline tests. The sandbox references only the client.
- [x] `edge-cases` — ambiguous / diacritics towns, duplicate names, street ids, `4a`, empty-body errors, waste types.
- [x] `probe-actions` — from Phase 1; plus `probe-apie` (the app's API).
- [x] `investigate-address` — args or `SANDBOX_TOWN` / `SANDBOX_STREET` / `SANDBOX_NUMBER`.
- [x] `find-test-addresses` (new) — finds the saved test addresses for Phase 4.

## Phase 4 — live contract tests (`[Category("LiveApi")]`, `[NotInParallel]`)

- [x] `LiveApi` helper: `Warn()` (GitHub annotation + step summary + stderr); reachability preflight, once per run.
- [x] Saved, dated list of test addresses (11, 10 provinces), picked at random (`TestAddresses`).
- [x] One test per contract in the API-NOTES table (13 in `LiveApiContractTests`).
- [x] Coverage tests: a new waste type → `Warn`; a saved address no longer resolving → fail.
- [x] `CalendarFlowE2ETests` and `DiscoveryFlowTests` replaced (flow test + random saved addresses).
- [x] Commands: offline `--treenode-filter '/**[Category!=LiveApi]'`, live `[Category=LiveApi]` (CLAUDE.md).
- [x] Nightly CI job for the live tests: `.github/workflows/verify-api-contract.yml` (like apcoa's), on the latest
      `v*` tag; issue on failure, closed when passing again.
- [x] (added) App-API canary: `AppApiCanaryTests` (2 tests).

## Phase 5 — code and comments

- [x] XML doc comments on `IEcoHarmonogramApi` and the models, pointing to their API-NOTES sections.
- [x] Models match what the API returns: unused fields marked; `ScheduleDescription`'s stray fields deliberately
      unmapped; `Street.Id` stays `int` (single id whenever a street name is sent; documented).
- [x] Handler fixes, each with a regression unit test: exact culture-independent date parsing; today in Polish time
      (`TimeProvider`); town typed without diacritics; ambiguity messages list districts / property types; an invalid
      day is skipped, not fatal.
- [x] (added) Client: `EmptyResponseHandler` names the API's empty-body "error"; the API answers 502 for it, for an
      unreadable 200, and for network failures wrapped by Refit 13 (regression tests in `PipelineTests`).
- [x] Bruno and `.http` collections: current ids, `getTownsForCommunity`, an error example.

## Phase 6 — wrap-up

- [x] README index: `docs/API-NOTES.md`, `docs/APP-API.md`, `docs/OPENTELEMETRY.md`, `docs/CONFIGURATION.md`, sandbox.
- [x] Version bump (1.4.0), tag `v1.4.0` (2026-11-30).

## Future: moving to the app API

Not now: a separate branch, when the user decides (2026-11-30). Start from [APP-API.md](APP-API.md), which has the
hosts, request format, required `clientId`, envelope, error quirks and field names, from the app 1.1.144 and a probe.

1. Re-check the app: download the current APK, `jadx` it, diff its endpoint and model names against APP-API.md
   (guideline 16.4). Re-run `probe-apie`.
2. Probe the api.php edge cases on the app API (fuzzy town names, property types, `4a`, unknown ids) with a new
   `edge-cases`-style scenario.
3. New client from the app API's own names (guideline 16.5: clean slate, no adapters): POST forms, a stable
   `clientId` of ours, envelope unwrapping, an error handler for the double-encoded 400s and the HTML 404 page; no
   `phonedata`/`appdata` (the app sends the user's address with them).
4. Port the live contract tests (same table, new contracts), keep api.php's as a canary for a while.
5. Release notes: same calendar URLs, no visible change.

## Future: URL builder page

User's idea (2026-11-30), **built 2026-12-01** (handoff note above): a very small single-page app, served by the API, that builds the calendar
URL step by step, every choice filled from the backend so nothing is typed blind.

0. **API key gate** (user, 2026-11-30): the page opens with only an API-key box; the rest of the page appears, and
   any lookup can be called, only after the key is accepted.
   - The protection is on the server, not the hidden UI: every lookup endpoint has the existing
     `ApiKeyEndpointFilter`. The static page itself holds nothing secret, so it can be served without a key.
   - Checking the key: a cheap `GET /lookup/check` behind the same filter (204 or 401, no ecoharmonogram.pl call).
     With no keys configured (local dev) it answers 204, as the calendar does.
   - The page sends the key as a header (`X-Api-Key`), so it stays out of URLs, browser history and request logs;
     the filter learns to read the header as well as `apiKey=` (the calendar URL keeps the query parameter: calendar
     apps can't send headers). A 401 on any later call shows the key box again.
   - Kept in memory only (user, 2026-12-01: **not** in `sessionStorage` either; every visit and reload starts without a key), with a "change key" link; never
     `localStorage`. The finished calendar URL contains it anyway, by design.
   - Keys are GUIDs, so guessing is not a practical risk; a 401 says nothing about which keys exist.
1. **Town**: type-ahead from getTowns (fuzzy on the API side); show district and province, so duplicate names are
   picked by district (fills `district=` only when the name is shared).
2. **Street and house number**: street list for the town and active period (the `type` 1 town-wide list gives the
   names); then the number.
3. **Property type**: only when the address has several entries with different schedules (the Handler's rule), the
   `sides` to pick from (fills `side=`).
4. **Waste types**: checkboxes from the schedule's `scheduleDescription` names; unticked ones go to `exclude=` as
   `NameKey`s. A preview of the next collection dates.
5. **The URL**: an optional calendar name (`name=`, default left to the API; worth filling when the same address is
   subscribed with different exclusions), copy button, plus `webcal://` and Google Calendar subscribe links, with the
   key from step 0 as `apiKey=`.

Backend needs: small JSON endpoints wrapping the existing client (`/lookup/check`, `/lookup/towns`,
`/lookup/streets`, `/lookup/address` → sides and waste types), behind the same API key (header or query), the cache and the outbound rate limit (a
type-ahead must not hammer ecoharmonogram.pl: debounce, minimum 3 characters, cached town list). Page: one static
HTML file with plain JS (no build step) in `wwwroot`. Tests: endpoint tests with the mocked API; the lookups reuse
the Handler's matching so the page and the calendar can't disagree.
