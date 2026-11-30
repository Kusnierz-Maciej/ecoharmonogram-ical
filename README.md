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

## Docs

- [Configuration](docs/CONFIGURATION.md): every setting with its default, rate limit, health checks
- [Logging and OpenTelemetry](docs/OPENTELEMETRY.md): what is logged, traces, tags, the Aspire dashboard locally
- [Building the image](src/EcoHarmonogramCalendar.Api/README.md) and [deploying on the NAS](src/EcoHarmonogramCalendar.Api/docker/README.md)
- [ecoharmonogram.pl API notes](docs/API-NOTES.md): what the `api.php` API we call really does, and the contracts
  the live tests guard
- [The mobile app's API](docs/APP-API.md): the newer API the current app uses (not used here yet)
- Sandbox and live tests: [CLAUDE.md](CLAUDE.md) (`src/EcoHarmonogram.Sandbox` dumps real traffic for diagnosis)
- [API work plan](docs/API-WORK-PLAN.md): progress, decisions and the future move to the app's API
