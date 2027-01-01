# ecoharmonogram.pl API notes (`api.php`)

What the service we call actually does, as probed. Unofficial and undocumented: the vendor (DT Solution) publishes
nothing. Every fact here is **[probed]** (one request by hand, with the sandbox) with its date; behaviour we only read
about in other people's code is marked **[static]**.

- Probed 2026-11-30 with `src/EcoHarmonogram.Sandbox` (`probe-actions`, `edge-cases`, `investigate-address`,
  `find-test-addresses`). Each scenario's `FOUND` header has the raw observations; the dumps were local.
- The mobile app's newer API (`apie.ecoharmonogram.pl`), which we don't use, is in [APP-API.md](APP-API.md).
- **[static] sources**: open-source clients on GitHub (Home Assistant waste_collection_schedule
  `EcoHarmonogramPL.py`, kzuraw/ecoharmonogram-ics, meloos/ecoharmonogram-api, wChoros/ecoharmonogram-ics,
  lubieniebieski/kiedysmieci, ArturZurawski/cmg_waste_collection), the town-hall widget's front end
  (`pluginv1.dtsolution.pl`, an Angular bundle) and the Android app ([APP-API.md](APP-API.md#sources)).
  ecoharmonogram.pl's own site redirects to dtsolution.pl, and its `/api/` answers 403.

## Why api.php

Decided 2026-11-30: **stay on `api.php`**. The current app no longer calls it, but it is the frozen legacy surface
the open-source integrations depend on (see [Other hosts](#other-hosts-not-used)), so it is unlikely to change
quietly. The live contract tests guard every behaviour we rely on, and two canary tests watch the app's API. Moving
to the app's API is a separate piece of work, planned in [APP-API.md](APP-API.md#moving-to-the-app-api).

## Contents

- [Why api.php](#why-apiphp) · [Transport](#transport) · [Encodings](#encodings) · [Errors](#errors)
- Actions: [getTowns](#gettowns) · [getSchedulePeriods](#getscheduleperiods) · [getStreets](#getstreets) ·
  [getSchedules](#getschedules) · [getTownsForCommunity (not used)](#gettownsforcommunity-not-used)
- [Odd cases](#odd-cases) · [Rate limits](#rate-limits) · [Response times](#response-times) ·
  [Other hosts](#other-hosts-not-used)
- [Contracts guarded by live tests](#contracts-guarded-by-live-tests) · [Trusted, not tested](#trusted-not-tested)

## Transport

- `https://www.ecoharmonogram.pl/api/api.php?action=<action>&…` (the bare domain works too). No authentication, no
  API key, no cookies. `/api/` itself → 403; the site root redirects to dtsolution.pl.
- **GET with a query string and POST with a form body (`application/x-www-form-urlencoded`) answer byte for byte the
  same.** We use GET. The open-source clients POST, copying the old mobile app.
- Parameters the old app sent with every call — `funcVersion=3`, `appVersion=107`, `systemId=1`, `clientId=<hex>` —
  **change nothing**. Two optional parameters do:
  - `lng=pl|en|uk|ru` (default `pl`): translates texts (`footer`, descriptions where the municipality provided them).
    With `lng=en` the body has a newline after the BOM. Waste-type names stayed Polish.
  - `customApp=<name>` (e.g. `gdansk`, `slupsk`): limits the town list to a municipality's branded app.
- The action name is **case-sensitive** (`gettowns`, `GETTOWNS` → [empty answer](#errors)).
- Response headers: Apache behind the nazwa.pl CDN (`X-CDN-nazwa.pl-location: WAW`), `Cache-Control: no-cache,
  max-age=0`, `Access-Control-Allow-Origin: *`.

## Encodings

- **Every answer is `200 OK`, `Content-Type: text/html; charset=UTF-8`, and the body starts with a UTF-8 BOM**
  (`EF BB BF`), then JSON. System.Text.Json skips the BOM.
- **Numbers are JSON strings** (`"id":"4549"`, `"month":"1"`); we read them as `int` (Refit's System.Text.Json
  defaults allow numbers from strings). Exceptions, real JSON numbers: `towns[].schedulePeriodId` and
  `getStreets.type`.
- **Dates**: `yyyy-MM-dd` (`startDate`, `endDate`); `changeDate` is `yyyy-MM-dd HH:mm:ss` (local Polish time,
  presumably). Parsed exactly and culture-independently (`ApiDates` in the Handler).
- **Days**: `schedules[].days` is a `;`-separated list of days of the month (`"12;26"`), always with at least one day
  in what we saw.
- **Polish characters** are `\u`-escaped in JSON (`"Tarnowskie G\u00f3ry"`); HTML in `footer` and `description`.
- Booleans are `"0"`/`"1"` strings (`isStrNmrReq`, `visInCompl`, `doNotShowDates`).
- `null` appears for optional fields (`search.number`, `search.choosedStreetIds`, and `icon`/`isStrNmrReq` from
  getTownsForCommunity).

## Errors

**api.php never reports an error.** All of these return `200 OK` with a body that is the BOM alone (3 bytes):

| Request | Seen |
|---|---|
| unknown action (26 plausible names tried), differently cased action, empty or missing `action` | empty |
| missing required parameter (each of getSchedulePeriods, getStreets, getSchedules with no parameters) | empty |
| non-numeric id (`townId=abc`) | empty |
| unknown `schedulePeriodId` in getStreets | empty |

Unknown **numeric** ids are not errors either, but give empty lists instead:

| Request | Answer |
|---|---|
| getSchedulePeriods `townId=0` or `999999999` | `{"schedulePeriods":[]}` |
| getSchedules unknown `streetId` | `{"schedules":[],"scheduleDescription":[],"search":{"number":null},"footer":""}` (no `street`, `town`, `schedulePeriod`) |
| getTowns unknown name | `{"towns":[]}` |

So an unknown action can't be told from a failed one, and the set of actions can't be extended by guessing.

**What our code does with it:** `EmptyResponseHandler` (in the client) turns a BOM-only `200` into
`EcoHarmonogramEmptyResponseException` naming the action. Refit wraps it, like any exception from the HTTP pipeline,
in `ApiRequestException`; the API's `UnhandledExceptionHandler` unwraps that and answers **502** "ecoharmonogram.pl
returned an empty response to getStreets (…)". A non-empty `200` that doesn't deserialize answers 502 "returned a
response that could not be read". Empty lists become the Handler's own 400 answers ("No town found…", "No active
schedule period…").

## getTowns

Finds towns by name.

| Parameter | Required | Notes |
|---|---|---|
| `townName` | no | Empty or missing → **all 6,949 towns, 1.3 MB** (2026-11-30). |
| `customApp` | no | Limits to one branded app's towns. |

**Matching is fuzzy** [probed 2026-11-30]: case-insensitive, **diacritics-insensitive** (`tarnowskie gory` finds
Tarnowskie Góry), and a substring/prefix match (`Tarno` → 10 towns: Nowe Tarnowo, Tarnobrzeg, Tarnowa…). The Handler
therefore keeps the exact (case-insensitive) name, and if there is none, accepts **one** match that differs only in
Polish diacritics.

```json
{"towns":[{"id":"4549","communityId":"216","name":"Tarnowskie Góry","district":"Tarnowskie Góry",
  "province":"Śląskie","icon":"https:\/\/ecoharmonogram.pl\/ecopagenew\/logo\/tarnowskiegory.png",
  "isStrNmrReq":"1","schedulePeriodId":1}]}
```

| Field | Meaning | Used |
|---|---|---|
| `id` | town id | yes |
| `communityId` | municipality (gmina) id; one community has several towns | no (logged) |
| `name`, `district`, `province` | `district` is the gmina's name, not the powiat | `name` yes; district/province in the ambiguous-town message |
| `icon` | municipality logo URL | no |
| `isStrNmrReq` | `"1"`: a house number is required (presumably) | no |
| `schedulePeriodId` | **always `1`**, a JSON number: not a period id | no |

Province spelling isn't normalised: 22 distinct values for 16 provinces (e.g. `Warmińsko-Mazurksie` with a typo next
to `Warmińsko-mazurskie`).

## getSchedulePeriods

| Parameter | Required |
|---|---|
| `townId` | yes |

```json
{"schedulePeriods":[{"id":"11918","startDate":"2026-01-01","endDate":"2026-12-31","changeDate":"2026-11-20 15:21:27"}]}
```

- Every town we probed (12, on 2026-11-30) had **exactly one period, the calendar year 2026**. Ids change every year:
  Tarnowskie Góry's 2025 period, 11341 (in the `.http` and Bruno files until 2026-11-30), is gone.
- `changeDate` is when the municipality last edited the schedule. The Handler picks, among periods covering today
  (in Poland), the one with the newest `changeDate`; when none covers today, the nearest one starting within 31 days
  (see "Year boundary" in [Odd cases](#odd-cases)).
- **A listed town can have no period at all** [2026-12-01, `investigate-address Warszawa`]: getTowns finds
  Warszawa (gm. Wronki, the only "Warszawa": the capital isn't on ecoharmonogram.pl), getSchedulePeriods answers an
  empty list. Same answer as below ("No active schedule period", reason `no_active_period` in the URL builder).
- Some towns had no period covering today (Świekatowo, Turków, Radomno on 2026-11-30): the Handler answers "No
  active schedule period".

## getStreets

| Parameter | Required | Notes |
|---|---|---|
| `townId` | yes | |
| `schedulePeriodId` | yes | unknown → [empty answer](#errors) |
| `streetName` | no | matched case- and diacritics-insensitively (`zary`, `ŻARY` for `Żary`) |
| `number` | no | house number as typed (`4`, `4a`) |
| `groupId`, `choosedStreetIds` | no | the old app's street-group selection; `groupId=1` + empty `choosedStreetIds` gave the same streets |

```json
{"streets":[{"id":"32623808","name":"Rynek","region":"","numbers":"","numberFrom":"","numberTo":"",
  "sides":"Bloki","g1":"","g2":"","g3":"","g4":"","g5":"","townName":"Tarnowskie Góry",
  "townDistrict":"Tarnowskie Góry","townProvince":"Śląskie"}],
 "type":3,"search":{"schedulePeriodId":"11964","townId":"4549","number":"4","streetName":"Rynek",
  "choosedStreetIds":null},"groups":{"items":[],"groupId":""}}
```

- **One entry per (street, house-number set, property type).** `numbers` is the house numbers that entry covers
  (empty = the rest of the street); `sides` is the **property type**, the municipality's own words: `Zabudowa
  jednorodzinna` / `Bloki` (Tarnowskie Góry), `nieruchomości zamieszkałe` / `firmy` (Koplin). Different types can
  have different schedules.
- `type` [probed 2026-11-30, meaning inferred]:
  - `1`: the street name was **blank or matched nothing**, and the answer is the **whole town's street list** instead
    (Tarnowskie Góry `Xyzzyqwerty` → 489 entries; Dąbrowa near Śrem, which has no street "Dąbrowa" → its 11 streets).
    The Handler answers "No street found".
  - `2`: the name (and number, if given) matched.
  - `3`: the number matched no entry's list, so the entries without a number list come back (Tarnowskie Góry,
    `Rynek` `4` → only the street's `Bloki` entry; a number with a letter suffix → the plain number's entry and the
    `Bloki` entry; a village's `1` → both property types) [example above: 2026-12-05]. **In a village without named streets the
    street name is ignored** (Koplin with `Xyzzyqwerty` → its two entries).
- **A blank street name and number list the town's streets** [probed 2026-12-01, `probe-street-lists`]: `type` 1,
  one entry per street name, without `numbers` or `sides` (Tarnowskie Góry: 489 names; Ruda Dolna: "bez nazwy
  ulicy" and "Ruda Dolna"). A village without named streets answers `type` 2 with its real entries (Koplin: two
  "Koplin" entries, one per property type). No blank names; every listed name asked back resolves. The URL builder's
  street picker is the distinct names of either answer (`/lookup/streets`).
- **In the town-wide list (`type` 1) `id` can be a comma-separated list** (`"32503035,32503036,…"`, one entry per
  street name). `Street.Id` used to be an `int`, so **a mistyped street name in a big town made the answer unreadable
  (502) until 2026-11-30**; now `Street.IdRaw` reads either form (`Id` = the single id or 0, `Ids` = all).
- `townName`, `townDistrict`, `townProvince` are present when a name was given.
- **The street name matches without case and diacritics** [2026-11-30]: `zary` finds `Żary` (in Odrowąż), and `name`
  comes back in the official spelling. The calendar's default name and `LOCATION` use it (and getTowns' `name`),
  so a URL typed without Polish characters still shows "Żary 1, Odrowąż".
- `groups.items` (`streetName`, `name`, `choosedStreetIds`) and `g1`–`g5`: never non-empty in our probes. Other
  clients use them to pick a sub-schedule ("street groups") [static]. Not used.

How the Handler picks the street (in 2026-11-30's `find-test-addresses` run, 8 of 21 random villages gave two
property types for house number 1):

1. `type` 1 or no entries → "No street found".
2. One entry → it (a `side=` parameter is ignored: there is nothing to choose).
3. Several, and `side=` given → the entry whose whole `sides` name matches it as a `NameKey` (`firmy`, `bloki`,
   `nieruchomosci_zamieszkale`); none or several → an error listing the choices.
4. Several, no `side=` → fetch each entry's schedule (up to 4); **if they're all the same, use the first**; else
   "Multiple streets found … (nieruchomości zamieszkałe; firmy). Add side= with one of: nieruchomosci_zamieszkale,
   firmy." Koplin's two differ by one paper date, so it needs `side`.

## getSchedules

| Parameter | Required | Notes |
|---|---|---|
| `streetId` | yes | a single id |
| `schedulePeriodId` | no (!) | omitted → the same answer (the street belongs to one period) |
| `lng` | no | see [Transport](#transport) |

```json
{"schedules":[{"id":"23607362","month":"1","days":"10","year":"2026","scheduleDescriptionId":"117931"}, …],
 "scheduleDescription":[{"id":"117931","name":"TERMIN PŁATNOŚCI","description":"Opłatę …",
   "typeId":"33","color":"#E30000","notificationType":"1","notificationText":"10. upływa termin …",
   "notificationDaysBefore":"7","visInCompl":"0","customTextWhenNoDates":"","doNotShowDates":"0",
   "month":"12","days":"4;11;18","year":"2026","scheduleDescriptionId":"117926"}, …],
 "street":{"id":"32623808","name":"Rynek","region":"","numbers":"","numberFrom":"","numberTo":"",
   "sides":"Bloki","stamp":"54d37b87d9e4884c51d9f75098ee7351"},
 "town":{"name":"Tarnowskie Góry","district":"Tarnowskie Góry","province":"Śląskie"},
 "schedulePeriod":{"startDate":"2026-01-01","endDate":"2026-12-31","changeDate":"2026-12-02 14:04:36"},
 "name":"PL;ZM_18;T_2;SZ_2;P_2;B_4","id":"12530632","groupname":"3. Bloki",
 "search":{"number":null},"footer":"<p>NIE WYRZUCAJ TAK JAK LECI …"}
```

- `schedules`: one row per (waste type, month); `days` within that month. Rows link to `scheduleDescription` by
  `scheduleDescriptionId`. The calendar is the rows expanded to dates, titled with the description's `name`.
- `scheduleDescription`: the waste types. **`name` is the municipality's free text**: upper or mixed case, even
  typos (`ZUŻYTY SPRZĘT ELEKTYRCZNY…`); `exclude=` matches it exactly, ignoring case. The trailing `month`, `days`,
  `year`, `scheduleDescriptionId` on each description are copied from some unrelated row: **meaningless**, not
  mapped. A "waste type" can also be a payment deadline (`TERMIN PŁATNOŚCI`, `typeId` 33).
- `typeId`: the vendor's category (1 segregated, 5 glass/paper/metal, 7 bulky, 31 mixed, 33 payment, 76/77 bio…),
  not unique per name. Not used.
- `id`/`name`/`groupname`: the schedule group, not the street (`id` 12530632 ≠ street 32623808). `footer`: HTML.
- Waste types seen at the saved test addresses: `LiveApiCoverageTests.KnownWasteTypes` (17 names on 2026-11-30).
- **A name can contain a comma** (`Wielkogabaryty, ZSEiE oraz odzież i tekstylia`, Odrowąż). `exclude=` splits on
  commas, so such a name is written with `_` in place of the comma: `wielkogabaryty_zseie_oraz_odziez_i_tekstylia`.
- `exclude=`, `side=` and `district=` compare **whole names** as `NameKey`s: lower case, accents stripped (ICU
  decomposition, plus ł → l, which Unicode doesn't decompose), every run of other characters → `_`. A part of a name
  never matches (decided 2026-11-30: a partial match could silently drop a collection day). 1.4.0 ran in
  globalization-invariant mode, where accent stripping does nothing; 1.4.1 uses the `-extra` Alpine image (ICU and
  tzdata).

## getTownsForCommunity (not used)

`communityId` → that municipality's towns: `{"towns":[…]}` in the getTowns shape, but `icon` and `isStrNmrReq` are
`null`. Missing `communityId` → empty answer. Found in the Home Assistant client [static], confirmed [probed
2026-11-30]. Could disambiguate duplicate town names together with `communityId` from getTowns.

## Odd cases

- **Duplicate town names**: 578 names occur more than once among 6,949 towns (Dąbrowa ×18, Nowa Wieś ×17,
  Dąbrówka ×12); 3 of them even within one district. `district=` (the gmina, as a `NameKey`: `srem`) picks one; it
  must match even when the name is unique. Without it, or when towns share the district too: an error listing the
  districts.
- **Property types** (`sides`) and **letter suffixes** (`4a`): see [getStreets](#getstreets) and `side=`.
- **Overlapping periods**: never seen; handled by newest `changeDate`.
- **Year boundary**: periods are usually calendar years, and the calendar shows one period. While the old one is
  listed, the feed has no January dates, and can have nothing ahead at all for weeks: on 2026-12-12 the last date for
  Odrowąż / Żary was 10 December, and none of the 11 saved test addresses had a 2027 period yet.
- **The next period replaces the old one before the old one ends** [2026-12-31, `investigate-address`]: at 10:49
  (Polish time) 4 of the 11 saved addresses listed only 2027-01-01..2027-12-31, at 12:45 10 of them; all still had
  2026 the day before. The old data is gone: Tarnowskie Góry's 2026 period id gives an empty answer in getStreets and
  empty lists in getSchedules. So when no period covers today, the Handler uses the nearest one starting within
  31 days (until v1.9.1: "No active schedule period"); collections left in the old period can't be shown.
- **Or the next period comes late** [2027-01-01, `investigate-address Frączki Frączki 1`]: Frączki (gm. Dywity) still
  listed only 2026-01-01..2026-12-31, last changed 2026-12-31 11:49:51, while the other 10 saved addresses resolved.
  The Handler answers "No active schedule period" until the municipality publishes the next one.
- **Half-year periods** exist: Zrecze Małe has 2026-01-01..2026-06-30 and 2026-07-01..2026-12-31 (2026-12-12), so
  the same gap can appear at the end of June.
- **Empty schedules**: an unknown `streetId` gives empty lists (above); no real address gave an empty schedule.
- **Invalid days** (31 February): never seen; the Handler skips such a day with a warning instead of failing.

## Rate limits

No rate-limit headers, and no blocking seen at our client's limit (burst 15, then 2 per second): 76 requests in
~40 s on 2026-11-30. Not probed further on purpose (a small vendor's service). One uncached calendar costs 4 calls.

## Response times

Measured 2026-12-11 from Poland: 91 requests in 50 s (at most 2 per second, one kept-alive connection), the 4-call
chain for each saved test address twice, plus 3 full town lists. No errors.

| Call | n | median | p90 | max | Answer |
|---|---|---|---|---|---|
| `getTowns` (by name) | 22 | 0.02 s | 0.03 s | 0.10 s (first request, TLS handshake) | ~200 B |
| `getSchedulePeriods` | 22 | 0.02 s | 0.02 s | 0.02 s | ~120 B |
| `getStreets` | 22 | 0.02 s | 0.03 s | 0.04 s | ~400 B |
| `getSchedules` | 22 | 0.02 s | 0.03 s | 0.04 s | ~8 KB |
| `getTowns` with an empty name (all ~7,000 towns) | 3 | 0.79 s | 0.97 s | 0.97 s | 1.3 MB, first byte after ~0.74 s |

Not measured from GitHub's runners (further away). Our code never asks for the full town list. What it means for
the client: a slow answer is rare; the failure seen is a **hang**: on 2026-12-11 one nightly `getStreets` was never
answered and held the call for HttpClient's 100 s default. Hence 3 s per attempt (about 150× a normal call, 4× the
full town list) and up to 3 attempts, at most 10 s per call ([CONFIGURATION.md](CONFIGURATION.md#timeouts-and-retries)).

## Other hosts (not used)

| Host | What | Known |
|---|---|---|
| `apie.ecoharmonogram.pl/ecoapp/v1/app/v1` | the current mobile app's API (same data, real errors) | [APP-API.md](APP-API.md) |
| `apie.ecoharmonogram.pl/v1/functions/v1` | the app's extra functions | [static] name only |
| `pluginecoapi.ecoharmonogram.pl/v1/` | the town-hall website widget (`pluginv1.dtsolution.pl`): `townsForCommunity`, `streetsForTown`, `schedulePeriodsWithDataForCommunity`, `streets`, `schedules`; multipart POST, `{success, data}` | [static] widget JS, ArturZurawski/cmg_waste_collection |
| `api.ecoharmonogram.pl/v1/plugin/v1/` | the same widget names | [static] lubieniebieski/kiedysmieci |
| `api.ecoharmonogram.pl/v1/gozads/v1` | e-declarations (`/session`) | [static] widget JS |
| `apiharmonia-d.dtsolution.pl/usermobile/auth/v1/`, `apicitycard.ecoharmonogram.pl` | complaints, city card; need an account | [static] |

Who calls api.php today: the open-source integrations (Home Assistant `waste_collection_schedule`, several
`ecoharmonogram-ics` projects, a Node-RED node), which copy the **old** app's parameters (`appVersion=107`), and
presumably old app installs. The widget and the current app don't.

## Contracts guarded by live tests

`EcoHarmonogramApiClient.Tests/Live`, category `LiveApi` (see [CLAUDE.md](../CLAUDE.md) for the commands). A
failure means the behaviour changed: find out how (sandbox), then change code, these notes and the test on purpose.

| Contract | Code that relies on it | Test |
|---|---|---|
| The service answers | everything | `LiveApiContractTests.Api_is_reachable` (+ preflight in every live class) |
| Answers are 200 `text/html` with a UTF-8 BOM | System.Text.Json reading the body; `EmptyResponseHandler.IsEmpty` | `Answers_are_200_text_html_with_a_utf8_bom` |
| Errors are a 200 with an empty (BOM-only) body | `EmptyResponseHandler` | `Errors_are_an_empty_200_body` |
| The typed client turns that into `EcoHarmonogramEmptyResponseException`, wrapped by Refit in `ApiRequestException` | `UnhandledExceptionHandler` (502 naming the action) | `Typed_client_names_an_empty_answer` |
| Unknown numeric town id → empty period list, not an error | Handler: "No active schedule period" | `Unknown_numeric_town_id_returns_an_empty_period_list` |
| getTowns returns the town by its exact name, with ids, district, province | Handler step 1 (exact match; district/province in the ambiguity message) | `GetTowns_returns_the_town_by_its_exact_name` |
| getTowns matches without case and diacritics | Handler's diacritics-only fallback | `GetTowns_matches_regardless_of_case_and_diacritics` |
| getTowns with an unknown name → empty list | Handler: "No town found" | `GetTowns_unknown_name_returns_an_empty_list_not_an_error` |
| Period dates are `yyyy-MM-dd` / `yyyy-MM-dd HH:mm:ss`; a period covers today (Polish date) or starts within 31 days, unless the last one ended at most 31 days ago (the next is late) | `ApiDates`, `PolishClock`, Handler step 2 | `Schedule_periods_use_iso_dates_and_one_covers_today_or_starts_soon` |
| Street name + house number → exactly one street with a single numeric id | Handler step 3 | `Street_name_and_house_number_resolve_to_exactly_one_street` |
| Town and street typed without diacritics come back spelled officially ("zary" → `Żary`) | the calendar's default name and `LOCATION` | `Names_typed_without_diacritics_come_back_spelled_officially` |
| An unknown street name → `type` 1 with the town-wide list (comma ids readable) | Handler: "No street found"; `Street.IdRaw` | `Unknown_street_name_returns_type_1_with_the_town_wide_list` |
| A blank street name and number list the town's street names (none blank, the saved street among them) | `/lookup/streets` (the URL builder's street picker) | `Blank_street_name_lists_the_towns_street_names` |
| Property types come back as separate entries, each with its own `sides` | `side=`, the schedule comparison | `Property_types_come_back_as_separate_entries_with_their_sides` |
| Towns sharing a name come back together, each with its district | `district=` | `Towns_sharing_a_name_come_back_with_their_districts` |
| Schedule rows reference described types; `days` is `d;d`; days exist in their month and fall within the period | Handler step 4 (`Schedule.Days`, `new DateOnly`) | `Schedule_rows_reference_described_types_and_valid_days_within_the_period` |
| getSchedules echoes the requested period | (sanity: rows belong to the period we chose) | `Schedule_period_given_back_matches_the_one_asked_for` |
| The whole flow yields dated entries, some still ahead (in the period's last three months: reaching into those months) | the calendar endpoint | `Calendar_flow_yields_dated_entries_for_a_saved_address` |
| Every saved test address still resolves (**fails** when one disappears; **warns** when its last period ended at most 31 days ago and the next isn't published, **fails** when most are like that) | the live tests themselves | `LiveApiCoverageTests.Saved_test_addresses_still_resolve` |
| Waste-type names at the saved addresses are known (**warns** on a new one) | `exclude=` | `LiveApiCoverageTests.Waste_types_at_the_saved_addresses_are_known` |
| The app's API still answers like [APP-API.md](APP-API.md) (**fails**), and serves the same schedule as api.php (**warns** if not) | nothing yet: the future migration | `AppApiCanaryTests.*` |

## Trusted, not tested

- **GET ≡ POST**: identical answers on 2026-11-30; we only use GET.
- **`lng`, `customApp`, `getTownsForCommunity`, street groups (`groupId`, `choosedStreetIds`, `groups`)**: not used.
- **getStreets `type` meanings**: inferred from four cases, nothing depends on them.
- **Village street names ignored** (`type` 3 for any name where a town has no named streets): harmless, the
  village's entries are the right ones.
- **Comparing schedules decides whether `side` is needed**: two entries with the same dates and names are treated as
  one; up to 4 entries are compared.
- **`getSchedules` ignoring `schedulePeriodId`**: we always send it.
- **No blocking at 2 requests/s**: we stay at or below it.
- **Year-boundary handover**: the new period appearing by 1 January is up to each municipality. A town left with only
  its expired period is a warning for 31 days (the other live tests pick another address, or are skipped when they
  need that very one), then fails `Saved_test_addresses_still_resolve`.
