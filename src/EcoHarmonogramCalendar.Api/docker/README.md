# Deployment on Synology NAS

The image is not in a registry: it is built on the Mac by the .NET SDK and loaded into the NAS's Docker over SSH.
The NAS project folder is `/volume1/docker/ecoharmonogram-calendar` (Container Manager project
`ecoharmonogram-calendar`), holding `compose.yaml` (this folder's `docker-compose.prod.yml`) and `.env`.

## One-time setup

1. **SSH key login.** In DSM: Control Panel → User & Group → Advanced → *Enable user home service* (key login needs
   the home folder). On the Mac:

   ```sh
   ssh-keygen -t ed25519 -f ~/.ssh/nas_ed25519 -C "mac -> MyNAS"
   ```

   `~/.ssh/config`:

   ```
   Host nas
     HostName 192.168.0.10
     Port 22
     User admin
     IdentityFile ~/.ssh/nas_ed25519
     IdentitiesOnly yes
     AddKeysToAgent yes
     UseKeychain yes
   ```

   ```sh
   ssh-copy-id -i ~/.ssh/nas_ed25519.pub nas
   ssh nas 'echo ok'      # no password prompt
   ```

   If it still asks for the password, on the NAS: `chmod 755 ~ && chmod 700 ~/.ssh && chmod 600 ~/.ssh/authorized_keys`.

2. **Project folder.** Copy `docker-compose.prod.yml` to `/volume1/docker/ecoharmonogram-calendar/compose.yaml`,
   and `example.env` to `.env` there (plus `.env.example`), then set your API key(s) in `.env`.
   `.env` holds only secrets. Every other setting is listed in the compose file with its default (built into the
   image), commented out — uncomment to change. Reference: [`docs/CONFIGURATION.md`](../../../docs/CONFIGURATION.md).
   Create the project once in Container Manager (Project → Create → that folder).

> **Upgrading from v1.2.0 or older:** settings no longer come from a mounted `appsettings.Production.json`. Move any
> overrides you had there into the compose file's `environment:` (secrets into `.env`), then the file can go.

## Deploy a version

From the repo root, after bumping and tagging the version (see `CLAUDE.md`):

```sh
tools/deploy.sh
```

It builds the image with the .NET SDK straight to `bin/ecoharmonogram-calendar-v<version>.tar` (no Docker needed on
the Mac), copies it to the NAS's `/tmp` over plain `ssh` (the NAS has no SFTP, so no `scp`; `/tmp` there is tmpfs,
i.e. RAM), then on the NAS — asking for the `sudo` password once — runs `docker load` and deletes the tar.

Next it asks you to recreate the container in Container Manager — **Stop** the project, **delete** the
`ecoharmonogram-calendar` container (Build does nothing while the old container exists), then **Action → Build** —
and waits (up to 10 min) until the container runs on the new image; the script then carries on by itself. Recreating from
Container Manager keeps its UI accurate; a command-line recreate leaves a stale `<id>_ecoharmonogram-calendar` entry
("Container undefined does not exist") that only a Container Manager restart clears. To let the script recreate the
container itself instead: `MANUAL_RECREATE=false tools/deploy.sh` (or change the default at the top of the script).

Finally it removes the replaced image, waits for the healthcheck and calls `/health`. It warns when the working tree
is dirty or HEAD has no tag.

Why not Container Manager's *Image → Add from file*: it silently does nothing with these archives (tried
2026-11-30 with the SDK archive, a `docker save` from Docker 29 and a classic-layout conversion), while
`docker load` on the command line loads all of them.

Why not `_scripts/update-compose.sh`: it runs `docker compose pull` first, and the image exists only locally
(`pull_policy: never` in the compose file; not verified that Compose 2.20 skips the pull for it).

## Manual steps (what the script does)

```sh
# Mac
dotnet publish src/EcoHarmonogramCalendar.Api/EcoHarmonogramCalendar.Api.csproj -c Release -r linux-x64 \
  --no-self-contained /t:PublishContainer -p:ContainerArchiveOutputPath=bin/ecoharmonogram-calendar.tar
ssh nas 'cat > /tmp/ecoharmonogram-calendar.tar' < bin/ecoharmonogram-calendar.tar

# NAS
sudo docker load -i /tmp/ecoharmonogram-calendar.tar && rm /tmp/ecoharmonogram-calendar.tar
```

Then recreate the container: in Container Manager stop the project, delete the `ecoharmonogram-calendar` container,
then Project → Action → Build (keeps its UI accurate; Build does nothing while the old container exists), or on the
NAS:

```sh
cd /volume1/docker/ecoharmonogram-calendar && sudo docker compose -p ecoharmonogram-calendar up -d
```

## Logs and health

```bash
sudo docker logs ecoharmonogram-calendar -f
sudo docker inspect --format '{{.State.Health.Status}}' ecoharmonogram-calendar   # healthy / unhealthy (from /alive)
curl http://192.168.0.10:9010/health                                             # also checks ecoharmonogram.pl
```

Logs are single-line; the `apiKey` shows as its client id. OpenTelemetry export (Grafana stack) is off by default
in the image; the NAS compose file turns it on — see [`docs/OPENTELEMETRY.md`](../../../docs/OPENTELEMETRY.md).
