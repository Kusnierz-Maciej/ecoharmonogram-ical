# EcoHarmonogramCalendar.Web

## Building with Docker

The `Dockerfile` is in `src/EcoHarmonogramCalendar.Web/` but requires the repository root as the build context (it copies from `src/`). All `docker build` commands must be run from the repo root.

```bash
cd <repo-root>
```

Build the image:
```bash
docker build -f src/EcoHarmonogramCalendar.Web/Dockerfile -t ecoharmonogram-calendar:latest .
```

Build and tag with version:
```bash
docker build -f src/EcoHarmonogramCalendar.Web/Dockerfile \
             -t ecoharmonogram-calendar:latest \
             -t ecoharmonogram-calendar:v1.0.0 .
```

Export to file:
```bash
mkdir -p bin
docker save ecoharmonogram-calendar:latest | gzip > ./bin/ecoharmonogram-calendar.tar.gz
```

Tag an existing image:
```bash
docker tag ecoharmonogram-calendar:v1.0.0 ecoharmonogram-calendar:latest
```

## Loading on target machine (Synology NAS)

```bash
docker load < ./bin/ecoharmonogram-calendar.tar.gz
```

## Cleanup

Remove dangling (untagged) images:
```bash
docker image prune -f
```

Remove all unused images:
```bash
docker image prune -a
```

## Running

See `docker/` directory for `docker-compose.prod.yml` and `example.env`.
