# ecoharmonogram-ical
Exposes EcoHarmonogram's schedule as iCal you can subscribe to.

## Calendar URL

```
GET /calendar?townName=…&streetName=…&houseNumber=…[&district=…][&side=…][&exclude=…][&name=…][&apiKey=…]
```

| Parameter | Required | Meaning |
|---|---|---|
| `townName`, `streetName`, `houseNumber` | yes | the address, as on ecoharmonogram.pl (a town name without Polish characters works when it's unique) |
| `district` | only when the answer asks for it | the gmina, for towns sharing a name (578 do, e.g. Dąbrowa): `district=srem` |
| `side` | only when the answer asks for it | the property type when an address has several with different schedules (the whole name: `firmy`, `bloki`, `nieruchomosci_zamieszkale`). Ignored when there is nothing to choose |
| `exclude` | no | comma-separated whole waste-type names to leave out: `exclude=termin_platnosci,bio,odpady_zmieszane` |
| `name` | no | the calendar's display name instead of the default `Harmonogram odpadów – {street} {number}, {town}` (street and town as ecoharmonogram.pl spells them, whatever the URL's spelling), up to 100 characters by default (`Calendar__MaxNameLength`, see [Configuration](docs/CONFIGURATION.md)), no line breaks: tells apart calendars for one address with different `exclude=` |
| `apiKey` | when keys are configured | see [Configuration](docs/CONFIGURATION.md) |

In `district`, `side` and `exclude` names are compared whole, ignoring case, Polish characters, spaces and punctuation
(`termin platnosci` = `TERMIN_PŁATNOŚCI`); a part of a name never matches. A `400` answer
says what's missing or ambiguous and lists the values to choose from.

## URL builder page

Open the service's root (`/`) in a browser: a small page (Polish) that builds the calendar URL step by step, every
choice filled from ecoharmonogram.pl, so nothing is typed blind: API key → town → street and house number →
property type (only when needed) → waste types to leave out, each with its next date → optional name, then the URL
with copy, `webcal://` and Google Calendar links. **Pasting an existing calendar URL** fills the builder from it, to
change one setting (step 0 takes a key or a whole URL in one field); when its `apiKey` isn't accepted, the page asks
for a valid key first, then carries on. A new key on a filled form replaces only the key; a wrong one greys the form
out until a working key is in.
The page uses stock Bootstrap 5.3 (CSS and JS bundle, served by the app from `wwwroot/lib`, no third-party
requests), following the system's light or dark mode. `wwwroot/lib` is not in git: LibMan
([`libman.json`](src/EcoHarmonogramCalendar.Api/libman.json)) downloads it from jsDelivr on build, so the first build
needs network access, like the NuGet restore.

The page needs no key; its lookups do (`X-Api-Key` header or `?apiKey=`; the calendar takes the query parameter only).
With no keys configured (`Security:ApiKeys` empty) nothing needs a key: the page then doesn't ask for one and builds
URLs without `apiKey=`. A key pasted anyway (alone or in a calendar URL) is kept in the URL, so it still works if keys
are configured later.
They resolve addresses with the calendar's own rules, and are cached like the calendar:

| Endpoint | Answer |
|---|---|
| `GET /lookup/check` | `204` when the key is accepted, `401` otherwise (no ecoharmonogram.pl call) |
| `GET /lookup/towns?q=…` | towns containing `q` (at least 3 characters), exact names first, max 30; `shared` + `districtKey` when a name exists more than once |
| `GET /lookup/streets?townName=…[&district=…]` | the town's street names |
| `GET /lookup/address?townName=…&streetName=…&houseNumber=…[&district=…][&side=…][&exclude=…]` | `status: ok` with the waste types (`key` for `exclude=`, `nextDate`, `excluded` per the given `exclude`, `unknownExcludes`), or `status: sideRequired` with the property types to choose from |

Failures are `400` problems with the calendar's own message.

Caching for a CDN such as Cloudflare: the page carries no caching header of its own; how long a CDN keeps it is set
there (e.g. a Cloudflare Cache Rule for `/` and `/index.html` with an edge TTL; purge it after a deploy to show a new
page at once). Every `/lookup/*` answer (401s and errors too) is `Cache-Control: private, no-store` and must never be
cached: the key comes in a header, which a CDN's cache key ignores, so keep `/lookup/*` out of any caching rule.

## Docs

- [Configuration](docs/CONFIGURATION.md): every setting with its default, rate limit, health checks
- [Logging and OpenTelemetry](docs/OPENTELEMETRY.md): what is logged, traces, tags, the Aspire dashboard locally
- [Building the image](src/EcoHarmonogramCalendar.Api/README.md) and [running it with Docker Compose](src/EcoHarmonogramCalendar.Api/docker/README.md)
- [ecoharmonogram.pl API notes](docs/API-NOTES.md): what the `api.php` API we call really does, and the contracts
  the live tests guard
- [The mobile app's API](docs/APP-API.md): the newer API the current app uses (not used here yet)
- Sandbox and live tests: [CLAUDE.md](CLAUDE.md) (`src/EcoHarmonogram.Sandbox` dumps real traffic for diagnosis)
- [API work plan](docs/API-WORK-PLAN.md): progress, decisions and the future move to the app's API
