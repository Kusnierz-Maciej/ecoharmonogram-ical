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

The service listens on port 8080 in the container (`9010` on the host in the example compose file). Open
http://localhost:9010/ to build a calendar link.

## Reverse proxy and CDN

Exposed to the internet, put the service behind a reverse proxy that terminates TLS, and set at least one API key.

Caching for a CDN such as Cloudflare: the URL builder page carries no caching header of its own; how long a CDN keeps
it is set there (e.g. a Cloudflare Cache Rule for `/` and `/index.html` with an edge TTL; purge it after an upgrade to
show a new page at once). Every `/lookup/*` answer (401s and errors too) is `Cache-Control: private, no-store` and
must never be cached: the key comes in a header, which a CDN's cache key ignores, so keep `/lookup/*` out of any
caching rule.

## Upgrade

Change the image tag in `compose.yaml` (or keep `latest`), then:

```sh
docker compose pull && docker compose up -d
```

## Logs and health

```sh
docker logs ecoharmonogram-ical -f
docker inspect --format '{{.State.Health.Status}}' ecoharmonogram-ical   # healthy / unhealthy (from /alive)
curl http://localhost:9010/health                                             # also checks ecoharmonogram.pl
```

Logs are single-line; the `apiKey` shows as its client id. OpenTelemetry export is off by default; see
[`docs/OPENTELEMETRY.md`](../../../docs/OPENTELEMETRY.md) to send traces and logs to an OTLP collector.
