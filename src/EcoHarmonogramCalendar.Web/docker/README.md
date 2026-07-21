# EcoHarmonogramCalendar — Docker deployment

## Setup

1. Copy `example.env` to `.env` and fill in your values:
   ```bash
   cp example.env .env
   ```

2. Edit `.env` with your API keys.

3. (Optional) If terminating HTTPS in the container, place your `.pfx` certificate
   in a `certs/` directory and uncomment the relevant lines in `docker-compose.prod.yml`
   and `.env`. Otherwise use a reverse proxy (Nginx, Traefik) for TLS termination.

## Running

```bash
docker compose -f docker-compose.prod.yml --env-file .env up -d
```

## Stopping

```bash
docker compose -f docker-compose.prod.yml down
```

## Updating

```bash
docker load < ../bin/ecoharmonogram-calendar.tar.gz
docker compose -f docker-compose.prod.yml --env-file .env up -d --force-recreate
```

## Logs

```bash
docker logs ecoharmonogram-calendar -f
```
