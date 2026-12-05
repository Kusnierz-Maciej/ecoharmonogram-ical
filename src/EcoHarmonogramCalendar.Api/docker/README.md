# Running with Docker Compose

Release images are published to GitHub Container Registry for `linux/amd64` and `linux/arm64`:
`ghcr.io/kusnierz-maciej/ecoharmonogram-ical:<tag>` (e.g. `v1.8.0`) and `:latest`.

## Setup

1. Copy this folder's [`docker-compose.prod.yml`](docker-compose.prod.yml) to a folder on the host as `compose.yaml`,
   and [`example.env`](example.env) next to it as `.env`.
2. Set your API key(s) in `.env`, or remove the `Security__ApiKeys__0` line to run without keys.
   `.env` holds only secrets. Every other setting is listed in the compose file with its default (built into the
   image), commented out: uncomment to change. Reference: [`docs/CONFIGURATION.md`](../../../docs/CONFIGURATION.md).
3. Start it:

   ```sh
   docker compose up -d
   ```

The service listens on port 8080 in the container (`9010` on the host in the example compose file). Put a reverse
proxy in front of it for TLS; for CDN caching rules see the root [README](../../../README.md).

> **Upgrading from v1.2.0 or older:** settings no longer come from a mounted `appsettings.Production.json`. Move any
> overrides you had there into the compose file's `environment:` (secrets into `.env`), then the file can go.

## Upgrade

Change the image tag in `compose.yaml` (or keep `latest`), then:

```sh
docker compose pull && docker compose up -d
```

## Logs and health

```sh
docker logs ecoharmonogram-calendar -f
docker inspect --format '{{.State.Health.Status}}' ecoharmonogram-calendar   # healthy / unhealthy (from /alive)
curl http://localhost:9010/health                                             # also checks ecoharmonogram.pl
```

Logs are single-line; the `apiKey` shows as its client id. OpenTelemetry export is off by default; see
[`docs/OPENTELEMETRY.md`](../../../docs/OPENTELEMETRY.md) to send traces and logs to an OTLP collector.
