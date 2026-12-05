# EcoHarmonogramCalendar.Api

## Building the image

The image is built directly by the .NET SDK (`Microsoft.NET.Build.Containers`): no Dockerfile, and no Docker needed
to build. Container settings (base image, repository, tags `v<Version>` and `latest`, architectures `linux-x64` and
`linux-arm64`) live in the `.csproj`. Release images are built by the
[Release workflow](../../.github/workflows/release.yml) and pushed to GHCR; to run one, see
[`docker/README.md`](docker/README.md).

To build an image locally, for one architecture, as a tar:

```bash
cd src
dotnet publish EcoHarmonogramCalendar.Api/EcoHarmonogramCalendar.Api.csproj \
  -c Release -r linux-x64 --no-self-contained /t:PublishContainer \
  -p:ContainerArchiveOutputPath=../bin/ecoharmonogram-calendar.tar
```

`docker load -i bin/ecoharmonogram-calendar.tar` loads it. Without `ContainerArchiveOutputPath` the image goes into
the local Docker daemon instead (needs Docker or Colima).
