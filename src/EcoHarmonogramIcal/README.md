# EcoHarmonogramIcal

## Building the image

The image is built directly by the .NET SDK (`Microsoft.NET.Build.Containers`): no Dockerfile, and no Docker needed
to build. Container settings (base image, repository, tags `v<Version>` and `latest`, architectures `linux-x64` and
`linux-arm64`) live in the `.csproj`. Release images are built by the
[Release workflow](../../.github/workflows/release.yml) and pushed to GHCR; to run one, see
[`docker/README.md`](docker/README.md).

To build an image locally, for one architecture, as a tar:

```bash
cd src
dotnet publish EcoHarmonogramIcal/EcoHarmonogramIcal.csproj \
  -c Release -r linux-x64 --no-self-contained /t:PublishContainer \
  -p:ContainerArchiveOutputPath=../bin/ecoharmonogram-ical.tar
```

`docker load -i bin/ecoharmonogram-ical.tar` loads it. Without `ContainerArchiveOutputPath` the image goes into
the local Docker daemon instead (needs Docker or Colima).

## URL builder page

`wwwroot/index.html`: one file, plain JS, no build step (behaviour: [Calendar URL](../../docs/CALENDAR-URL.md#url-builder-page)).
It uses stock Bootstrap 5.3 (CSS and JS bundle, served by the app from `wwwroot/lib`, no third-party requests),
following the system's light or dark mode. `wwwroot/lib` is not in git: LibMan ([`libman.json`](libman.json))
downloads it from jsDelivr on build, so the first build needs network access, like the NuGet restore.
