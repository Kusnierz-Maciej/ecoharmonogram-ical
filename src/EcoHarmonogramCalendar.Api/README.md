# EcoHarmonogramCalendar.Api

## Building and deploying to Synology NAS

Run all commands from the **repository root**.

### 1. Build the image

Replace `v1.0.0` with the actual version:

```bash
docker build -f src/EcoHarmonogramCalendar.Api/Dockerfile \
             -t ecoharmonogram-calendar:latest \
             -t ecoharmonogram-calendar:v1.0.0 .
```

### 2. Export to file

```bash
mkdir -p bin
docker save ecoharmonogram-calendar:latest | gzip > ./bin/ecoharmonogram-calendar.tar.gz
```

### 3. Copy to Synology

```bash
scp ./bin/ecoharmonogram-calendar.tar.gz user@synology:/path/to/destination/
```

### 4. Remove local image

```bash
docker rmi ecoharmonogram-calendar:latest ecoharmonogram-calendar:v1.0.0
```

---

See `src/EcoHarmonogramCalendar.Api/docker/` for deployment instructions on the Synology.
