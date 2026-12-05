# The mobile app's API (`apie.ecoharmonogram.pl`) — not used yet

Everything known on 2026-11-30 about the API the **current** EcoHarmonogram app calls, written down so a future
migration (on its own branch, see [below](#moving-to-the-app-api)) starts from here
instead of a new investigation. We still use the legacy `api.php` ([API-NOTES.md](API-NOTES.md)); this topic is
closed until then, guarded only by two canary tests (`AppApiCanaryTests`).

## Sources

- **[static] The Android app's code**: `pl.codever.ecoharmonogram` **1.1.144**, the APK bundle from an APK mirror
  (`Eco-Harmonogram_1.1.144_apkcube.apks`, downloaded by the user on 2026-11-30), decompiled with jadx. Native Kotlin
  Multiplatform (Compose, Ktor); the API code is in the library `pl.ecoharmonogram.dtsmobilelibrary`: `RestApiKtl`
  (endpoints), `HecoHttpClient` (requests), `AppDataProvider.addDefaultParams` (parameters on every call),
  `api/model/*` (payloads). The APK and decompiled sources stayed in a scratchpad, not in git: re-download and run
  `jadx -d <out> base.apk` (or the dex files) to look again.
- **[probed] 10 read-only requests**, 2026-11-30: `dotnet run --project src/EcoHarmonogram.Sandbox -- probe-apie`
  (`ProbeApieScenario`, its `FOUND` header has the details).
- The app's version history, when it switched hosts, and whether old app versions still call api.php: unknown.

## Hosts

| Base URL | What |
|---|---|
| `https://apie.ecoharmonogram.pl/ecoapp/v1/app/v1` | **the schedule API** (`_officialApiUrl`): towns, periods, streets, schedules, news, weather… |
| `https://apie.ecoharmonogram.pl/v1/functions/v1` | app "functions" (municipal services list, `_functionsApiUrl`) |
| `https://apicitycard.ecoharmonogram.pl/usermobile/open/v1` and `…/auth/v1` | accounts and the city card (login, register, cards, partner offers) |
| `https://ecoharmonogram.pl/api/v1/maps/v1/?communityId=…&aid=…&maptype=mobileApp` | a map web view |
| `https://regulations.ecoharmonogram.pl/…`, `https://ecoapp.ecoharmonogram.pl/aqi/` | terms and air quality, web views |
| `https://mobileapp.ecoharmonogram.pl` | not a server: a URL the app's web views intercept (permission bridge) |

The app rewrites `https://` to `http://` on Android 7 (`disableHttpsForNugatVersion`); irrelevant for us.

## Requests

- **Every call is `POST`, `application/x-www-form-urlencoded`** (`HecoHttpClient.postData`), headers
  `X-Requested-With: XMLHttpRequest`, `Accept: application/json`, `Accept-Encoding: gzip`, and `Authorization:
  Bearer <jwt>` only when signed in (account features). [probed] A GET with a query string answers the same.
- **Default parameters on every call** (`AppDataProvider.addDefaultParams`):

| Parameter | App's value | Required [probed] |
|---|---|---|
| `clientId` | a random UUID kept per install | **yes**: missing → 400 `clientId must not be empty`. Any value works. |
| `communityId` | the chosen municipality, or empty | no (empty works) |
| `lng` | `pl`/`en`/`uk`/`ru` (the app maps `ua` → `uk`) | no |
| `customApp` | the branded app's name, or empty | no |
| `systemId` | platform id, may be empty | no |
| `phonedata` | JSON: `systemDescription`, `osName`, `osFamily`, `osVersion…`, `deviceModel`, `deviceManufacturer`, `appBuildNumber`, `systemId` | no |
| `appdata` | JSON: `clientId`, `townName`, `streetName`, `streetNumber`, `systemId`, phone model | no — note the app sends the user's address with every call; a client of ours shouldn't |

## Responses

- `Content-Type: application/json`, **no BOM**, envelope **`{"success": bool, "status": "success"|"error", "data": …}`**.
- **Real errors**: a missing required parameter → **400** with per-field messages, e.g.
  `{"success":false,"status":"error","data":{"streetName":{"streetName":"streetName must not be empty"}}}`.
  **But the 400 body holds the error object twice, back to back** (`{…}{…}`): not valid JSON as a whole; parse the
  first object.
- A malformed id is not an error: `townId=abc` → 200 `data: []`.
- An unknown path → **200 `text/html`**, a PHP page "Fatal error: Uncaught Slim\Exception\HttpNotFoundException …"
  (Slim framework, with the server's file path). Treat any non-JSON body as an error.

## Schedule endpoints (`…/ecoapp/v1/app/v1`)

All POST with the default parameters. `data` shapes are from the app's serializers and the probe.

| Path | Parameters | `data` |
|---|---|---|
| `/towns` | `townName` | array of towns: `id`, `searchName` (lower case, no diacritics), `community_id`, `name`, `district`, `province`, `poviatName`, `customName`, `icon`, `isStrNmrReq` |
| `/schedulePeriods` | `townId` | array: `id`, `startDate`, `endDate`, `changeDate` (same formats as api.php) |
| `/streets` | `townId`, `schedulePeriodId`, `streetName`, `number`, `groupId` (app default `1`), `choosedStreetIds` | `{streets, type, search, groups?}`; streets: `id`, `stampId`, `name`, `region`, `numbers`, `numberFrom`, `numberTo`, `sides`, `evenOdd`, `g1`–`g7`, `townName`. `groups` absent when there is one match |
| `/schedule` | `townId`, `schedulePeriodId`, `streetName`, `streetId`, `number`, `choosedStreetIds`, optional `clientstamps[]` | `{id, name, schedulegroup_id, scheduleperiod_id, stamp, schstamp, schedules[], scheduleDescription[], schedulePeriod{}, groupname, footer, hubtopics, clientstamp}` |
| `/tryGetSchedule` | as `/schedule` plus `clientstamp` | same; the app uses it to refresh a saved address (`clientstamp` identifies it) |
| `/checkUpdates` | `lastUpdate`, `clientstamps[]` | which saved schedules changed |

- `schedules[]`: `id`, `month`, `days` (`"12;26"`), `year`, `scheduleDescription_id` (**underscore**, unlike
  api.php), `subschedule_id`; the app's model also has `dateAsLong`.
- `scheduleDescription[]`: `id`, `name`, `description`, `typeId`, `color`, `notificationType`, `notificationText`,
  `notificationDaysBefore`, `scheduleperiod_id`, `isHtml`, `sortOrder`, `visInCompl`, `visInPlugin`, `masterId`,
  `slaveId`, `doNotShowDates`, `customTextWhenNoDates` — without api.php's meaningless `month/days/year` copies.
- No `street` or `town` object (api.php has both). `hubtopics.address` lists push-notification topics built from the
  address and the `clientId` (`cmid216-street-<street>-` …, Polish letters as `_`); `clientstamp` is a JSON string of the address.
- [probed] For a Tarnowskie Góry address the data was identical to api.php: town 4549, period 11918, the same
  street id and the same 50 schedule rows (same row ids).
- The app's street step: when the answer's `type` isn't `1` and the user didn't pick a group, it takes `streets[0]`
  and clears its id (`copyAndClearId`), then lets `/schedule` resolve by name and number. Worth reading again before
  porting the street-choice logic.

## Other endpoints (not schedule-related)

| Path | Parameters | What |
|---|---|---|
| `/functions` | — | the municipality's service tiles |
| `/news`, `/new`, `/newscategories` | `/new`: `id` | municipal news |
| `/regulations`, `/updateRegulationConfirmation`, `/clientData` | `ident`, `accepted` | terms acceptance per client |
| `/appStatus` | `lastCheckTimestamp` | news / "regidents" flags |
| `/checkNotifications`, `/registerHubNotifications` | `date`, `tags`; `firebaseDevToken`, `hubtopics` | push notifications (**write**: don't call) |
| `/weather`, `/tips` | — | weather, eco tips |
| `/saveAnalitics` | `logs` | usage analytics (**write**: don't call) |
| `/functionsDataAll`, `/functionsDataContent` | `id` | on the functions host |
| `/login`, `/register`, `/me`, `/refreshAccessToken`, `/restorePassword` | | accounts (apicitycard host) |
| `/userCards`, `/addUserCardPin`, `/updateCardPin`, `/removeUserCard`, `/packages`, `/partnerCategoryList`, `/pointsWithGalleries`, `/userMessages` | | city card (apicitycard host) |

## Differences from api.php that a migration must handle

1. POST with `clientId` (any stable value of ours), envelope `{success, status, data}`, unwrap `data`.
2. Real 400s with field messages, double-encoded body; unknown path = 200 HTML; malformed id = empty list.
3. Field names: `community_id`, `scheduleDescription_id`, `scheduleperiod_id`; extra fields; no `street`/`town` in
   the schedule; towns have no `schedulePeriodId`; streets have `stampId`, `evenOdd`, `g6`, `g7`.
4. JSON content type and no BOM: `EmptyResponseHandler` isn't needed; an error handler for the envelope is.
5. Matching (fuzzy town names, property types in `sides`, `type` 1/2/3) looked the same in the one probe; confirm
   with the edge cases in API-NOTES before relying on it.

## Moving to the app API

Not planned yet: a separate branch, when it's needed (decided 2026-11-30; why we stay on api.php:
[API-NOTES.md](API-NOTES.md#why-apiphp)).

1. Re-check the app: download the current APK, `jadx` it, diff its endpoint and model names against this file.
   Re-run `probe-apie`.
2. Probe api.php's edge cases on the app API (fuzzy town names, property types, letter-suffixed numbers, unknown
   ids) with a new `edge-cases`-style scenario.
3. A new client named after the app API's own names (a clean slate, no adapters): POST forms, a stable `clientId`
   of ours, envelope unwrapping, an error handler for the double-encoded 400s and the HTML 404 page; no
   `phonedata`/`appdata` (the app sends the user's address with them).
4. Port the live contract tests (same table, new contracts); keep api.php's as a canary for a while.
5. Release notes: same calendar URLs, no visible change.

## Guarded by

`AppApiCanaryTests` (category `LiveApi`): `/towns` finds the same town as api.php, and `/schedule` serves the same
rows as api.php (a difference is a warning: it would mean api.php is falling behind).
