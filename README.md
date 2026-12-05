# ecoharmonogram-ical

Your waste collection schedule from [EcoHarmonogram](https://www.ecoharmonogram.pl) (used by many Polish
municipalities) as a calendar subscription. Enter your address once, subscribe in Google Calendar, Apple Calendar,
Outlook or any other calendar app, and every pickup date shows up and stays up to date. Self-hosted, as a Docker
container.

> **Unofficial.** Not affiliated with EcoHarmonogram or its vendor, DT Solution. It reads the same public,
> undocumented data the EcoHarmonogram website and app use, which may change without notice. A nightly check against
> the live service catches such changes early.

![Release](https://img.shields.io/github/v/release/Kusnierz-Maciej/ecoharmonogram-ical)
![API compatibility](https://img.shields.io/github/actions/workflow/status/Kusnierz-Maciej/ecoharmonogram-ical/verify-api-contract.yml?label=ecoharmonogram.pl%20api%20compatibility)
![Last check](https://img.shields.io/badge/dynamic/json?url=https%3A%2F%2Fapi.github.com%2Frepos%2FKusnierz-Maciej%2Fecoharmonogram-ical%2Factions%2Fworkflows%2Fverify-api-contract.yml%2Fruns%3Fstatus%3Dcompleted%26per_page%3D1&query=%24.workflow_runs%5B0%5D.run_started_at&label=last%20check&cacheSeconds=300)

## What it can do

- **A calendar for any address** EcoHarmonogram covers: every collection (mixed waste, plastics, paper, glass, bio,
  bulky waste…) as an event, refreshed automatically.
- **A page that builds your calendar link** (in Polish): pick the town, street and house number from lists, see the
  next date of each waste type, then copy the link or add it to Google or Apple Calendar in one click. Paste an
  existing link to change it.
- **Leave out what you don't need** (e.g. payment reminders or bio waste) and **name the calendar**, to tell several
  addresses apart.
- **Tricky addresses handled**: towns sharing a name, and addresses with separate schedules for houses, blocks of
  flats or businesses. When something is ambiguous, it tells you what to choose.
- **Optional API keys**, so a service open to the internet is used only by people you give a key to.
- **Gentle on EcoHarmonogram**: answers are cached and calls to it are rate-limited.

## Running it

Images for `linux/amd64` and `linux/arm64`: `ghcr.io/kusnierz-maciej/ecoharmonogram-ical` (`latest` or a version tag
such as `v1.8.0`).

Use Docker Compose: [Running with Docker Compose](src/EcoHarmonogramIcal/docker/README.md) has a ready compose file
and `.env` template, with every setting listed. To just try it:

```sh
docker run -d --name ecoharmonogram-ical -p 9010:8080 ghcr.io/kusnierz-maciej/ecoharmonogram-ical:latest
```

Open http://localhost:9010/, build your calendar link and subscribe to it in your calendar app.

Calendar apps refresh subscriptions on their own schedule (Google Calendar every several hours, sometimes once a
day), and the service keeps each calendar for a day: a schedule change can take a day or two to show up.

## Hosting

Any Docker host works: a home server, a NAS, a Raspberry Pi, a small VPS. No database or volumes, little memory; it
only needs outbound access to ecoharmonogram.pl.

Your calendar app must reach the service to refresh. Google Calendar fetches from Google's servers, so for it the
service has to be reachable from the internet; apps that fetch from your own device (e.g. Apple Calendar) work on
your home network too. If you expose it to the internet:

- put it behind a reverse proxy with HTTPS (Caddy, Traefik, Nginx Proxy Manager, Cloudflare Tunnel…),
- set at least one API key: without keys anyone who finds the address can use it.

## Documentation

- [Running with Docker Compose](src/EcoHarmonogramIcal/docker/README.md): setup, upgrades, logs and health checks,
  reverse proxy and CDN caching
- [Calendar URL](docs/CALENDAR-URL.md): the calendar link's parameters, for building it by hand
- [Configuration](docs/CONFIGURATION.md): every setting with its default
- [Logging and OpenTelemetry](docs/OPENTELEMETRY.md): what is logged, sending traces and logs to a collector
- [Development](docs/DEVELOPMENT.md): building, tests, the ecoharmonogram.pl API and diagnostics

## License

[GNU Affero General Public License v3.0](LICENSE). If you run a modified version as a network service, its users are
entitled to its source.
