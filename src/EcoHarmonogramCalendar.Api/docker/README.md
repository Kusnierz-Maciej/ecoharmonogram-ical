# Deployment on Synology NAS

### 1. Load the image

```bash
docker load < ./ecoharmonogram-calendar.tar.gz
```

### 2. Configure

Copy `example.env` to `.env` next to the compose file and set your API key(s):

```bash
cp example.env .env
```

`.env` holds only secrets. Every other setting is listed in `docker-compose.prod.yml` with its default (built into
the image), commented out — uncomment to change. Reference: [`docs/CONFIGURATION.md`](../../../docs/CONFIGURATION.md).

> **Upgrading from v1.2.0 or older:** settings no longer come from a mounted `appsettings.Production.json`. Move any
> overrides you had there into the compose file's `environment:` (secrets into `.env`), then the file can go.

### 3. Start

```bash
docker compose -f docker-compose.prod.yml up -d
```

### 4. Logs and health

```bash
docker logs ecoharmonogram-calendar -f
docker inspect --format '{{.State.Health.Status}}' ecoharmonogram-calendar   # healthy / unhealthy (from /alive)
curl http://localhost:9010/health                                             # also checks ecoharmonogram.pl
```

Logs are single-line; the `apiKey` shows as its client id. OpenTelemetry export (Grafana stack) is off by default,
see [`docs/OPENTELEMETRY.md`](../../../docs/OPENTELEMETRY.md).

### 5. Update

```bash
docker load < ./ecoharmonogram-calendar.tar.gz
docker compose -f docker-compose.prod.yml up -d --force-recreate
```
