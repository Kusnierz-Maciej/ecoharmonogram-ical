# EcoHarmonogramCalendar.Api

## Building and deploying to Synology NAS

The image is built directly by the .NET SDK (`Microsoft.NET.Build.Containers`) — no Dockerfile, and no Docker
needed on the Mac. Container settings (base image, repository, tags `v<Version>` and `latest`) live in the `.csproj`.

Deploy with one command from the repo root:

```bash
tools/deploy.sh
```

It builds the image to `bin/ecoharmonogram-calendar-v<version>.tar`, loads it into the NAS's Docker over SSH and
recreates the container. One-time setup (SSH key, project folder) and the manual steps are in
[`docker/README.md`](docker/README.md).

To build the image only:

```bash
cd src
dotnet publish EcoHarmonogramCalendar.Api/EcoHarmonogramCalendar.Api.csproj \
  -c Release -r linux-x64 --no-self-contained /t:PublishContainer \
  -p:ContainerArchiveOutputPath=../bin/ecoharmonogram-calendar.tar
```

Without `ContainerArchiveOutputPath` the image goes into the local Docker daemon instead (needs Docker/Colima).
