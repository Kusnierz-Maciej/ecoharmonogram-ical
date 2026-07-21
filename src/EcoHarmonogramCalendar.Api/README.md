# EcoHarmonogramCalendar.Api

## Building and deploying to Synology NAS

The image is built directly by the .NET SDK (`Microsoft.NET.Build.Containers`) — no Dockerfile. Container settings (base image, repository, tags) live in the `.csproj`.

Run all commands from the `src/` directory:

```bash
cd src
```

### 1. Build the image

Bump `<ContainerImageTags>` in `EcoHarmonogramCalendar.Api.csproj` for a new version, then:

```bash
dotnet publish EcoHarmonogramCalendar.Api/EcoHarmonogramCalendar.Api.csproj \
  -c Release \
  -r linux-x64 \
  --no-self-contained \
  /t:PublishContainer
```

This produces a single-arch `linux/amd64` image tagged `latest` and the version from the csproj.

### 2. Export to file

```bash
mkdir -p ../bin
docker save ecoharmonogram-calendar:latest ecoharmonogram-calendar:v1.0.0 | gzip > ../bin/ecoharmonogram-calendar.tar.gz
```

### 3. Copy to Synology

```bash
scp ../bin/ecoharmonogram-calendar.tar.gz user@synology:/path/to/destination/
```

### 4. Remove local image

```bash
docker rmi ecoharmonogram-calendar:latest ecoharmonogram-calendar:v1.0.0
```

---

See `EcoHarmonogramCalendar.Api/docker/` for deployment instructions on the Synology.
