#!/usr/bin/env bash
# Build the image with the .NET SDK and deploy it to the Synology NAS over SSH. No Docker needed on the Mac.
#
#   tools/deploy.sh                 # build + deploy the version in the csproj
#   DEPLOY_HOST=other tools/deploy.sh
#
# Steps:
#   1. dotnet publish /t:PublishContainer straight to a tar (ContainerArchiveOutputPath; image tags v<version> + latest)
#   2. copy it to the NAS's /tmp over plain ssh (the NAS has no SFTP, so no scp; /tmp there is tmpfs = RAM)
#   3. on the NAS (asks for the sudo password once): docker load, delete the tar, then either waits for you to
#      Build the project in Container Manager (MANUAL_RECREATE=true, default) or runs `docker compose up -d` in
#      /volume1/docker/<project> (recreates the container on the new image), remove the replaced image,
#      wait for the healthcheck
#   4. check /health from here
#
# Needs: the .NET SDK, and on the NAS the project folder /volume1/docker/ecoharmonogram-calendar with compose.yaml
# + .env (Container Manager project "ecoharmonogram-calendar").
#
# One-time SSH setup (the script logs in as `nas` with a key; sudo still asks for the password once per run):
#   1. DSM → Control Panel → User & Group → Advanced → "Enable user home service"
#      (key login needs ~/.ssh in the user's home; without it: "Could not chdir to home directory").
#   2. A dedicated key on the Mac (not the GitHub one):
#        ssh-keygen -t ed25519 -f ~/.ssh/nas_ed25519 -C "mac -> MyNAS"
#   3. ~/.ssh/config on the Mac:
#        Host nas
#          HostName 192.168.0.10
#          Port 22
#          User admin
#          IdentityFile ~/.ssh/nas_ed25519
#          IdentitiesOnly yes
#          AddKeysToAgent yes
#          UseKeychain yes
#   4. Install the key and check:
#        ssh-copy-id -i ~/.ssh/nas_ed25519.pub nas
#        ssh nas 'echo ok'                       # must not ask for a password
#      Still asks? On the NAS: chmod 755 ~ && chmod 700 ~/.ssh && chmod 600 ~/.ssh/authorized_keys
#   Notes: the NAS has no SFTP, so plain `scp` fails ("subsystem request failed") — this script uses `ssh … cat`.
#   Docker isn't on PATH in non-interactive ssh sessions, hence /usr/local/bin/docker below.
#   Another host: DEPLOY_HOST=<alias> tools/deploy.sh.
# More: src/EcoHarmonogramCalendar.Api/docker/README.md.
set -euo pipefail

HOST=${DEPLOY_HOST:-nas}
PROJECT=ecoharmonogram-calendar
NAS_DIR=/volume1/docker/$PROJECT
HEALTH_URL=${HEALTH_URL:-http://192.168.0.10:9010/health}
# true: after loading the image, the script asks you to recreate the container in Container Manager
# (stop the project, delete the container — Build does nothing while it exists — then Action → Build)
# and waits until it runs on the new image.
# Container Manager then keeps an accurate view; a command-line recreate (`docker compose up -d`) leaves a
# stale "<id>_ecoharmonogram-calendar" entry in its UI that only a Container Manager restart clears.
# false: the script recreates the container itself with `docker compose up -d`. Override per run:
# MANUAL_RECREATE=false tools/deploy.sh
MANUAL_RECREATE=${MANUAL_RECREATE:-true}
MANUAL_TIMEOUT_MIN=10

ROOT=$(cd "$(dirname "$0")/.." && pwd)
CSPROJ=$ROOT/src/EcoHarmonogramCalendar.Api/EcoHarmonogramCalendar.Api.csproj
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$CSPROJ")
[[ -n $VERSION ]] || { echo "no <Version> in $CSPROJ" >&2; exit 1; }
ARCHIVE=$ROOT/bin/$PROJECT-v$VERSION.tar
REMOTE_TAR=/tmp/$PROJECT-v$VERSION.tar

step() { printf '\n== %s\n' "$*"; }

if [[ -n $(git -C "$ROOT" status --porcelain) ]]; then
  echo "WARNING: uncommitted changes — the image will contain them." >&2
fi
if ! git -C "$ROOT" describe --exact-match --tags HEAD >/dev/null 2>&1; then
  echo "WARNING: HEAD ($(git -C "$ROOT" rev-parse --short HEAD)) has no tag; deploying v$VERSION from an untagged commit." >&2
fi

step "1/4 build image v$VERSION"
mkdir -p "$ROOT/bin"
rm -f "$ARCHIVE"
dotnet publish "$CSPROJ" -c Release -r linux-x64 --no-self-contained /t:PublishContainer \
  -p:ContainerArchiveOutputPath="$ARCHIVE" -v quiet -nologo
ls -lh "$ARCHIVE" | awk '{print $5, $9}'

step "2/4 copy to $HOST:$REMOTE_TAR"
need_kb=$(( $(wc -c < "$ARCHIVE") / 1024 + 10240 ))
free_kb=$(ssh "$HOST" "df -Pk /tmp | awk 'NR==2 {print \$4}'")
(( free_kb > need_kb )) || { echo "not enough space in $HOST:/tmp (${free_kb} KB free, ${need_kb} KB needed)" >&2; exit 1; }
# If anything below fails, don't leave the tar in the NAS's RAM.
trap 'ssh "$HOST" "rm -f $REMOTE_TAR" >/dev/null 2>&1 || true' EXIT
ssh "$HOST" "cat > $REMOTE_TAR" < "$ARCHIVE"

step "3/4 load and recreate on $HOST (sudo password)"
# One remote script; sudo asks once and caches. Docker isn't on PATH in non-interactive ssh, hence the full path.
ssh -t "$HOST" "bash -c '
  set -u
  D=/usr/local/bin/docker
  cd $NAS_DIR || exit 1
  old=\$(sudo \$D image inspect -f {{.Id}} $PROJECT:latest 2>/dev/null || true)
  sudo \$D load -i $REMOTE_TAR; rc=\$?
  rm -f $REMOTE_TAR
  [ \$rc -eq 0 ] || { echo \"docker load failed\"; exit \$rc; }
  new=\$(sudo \$D image inspect -f {{.Id}} $PROJECT:latest)
  if [ $MANUAL_RECREATE = true ]; then
    # Wait until the container runs on the newly loaded image (Container Manager recreates it).
    on_new() { [ \"\$(sudo \$D inspect -f {{.Image}} $PROJECT 2>/dev/null)\" = \"\$new\" ] &&
               [ \"\$(sudo \$D inspect -f {{.State.Running}} $PROJECT 2>/dev/null)\" = true ]; }
    if on_new; then
      echo \"container already runs this image, nothing to recreate\"
    else
      echo
      echo \">>> Now in Container Manager (Build does nothing while the old container exists):\"
      echo \">>>   1. Project → $PROJECT → Stop\"
      echo \">>>   2. Container → $PROJECT → Action → Delete\"
      echo \">>>   3. Project → $PROJECT → Action → Build\"
      echo \">>> Waiting up to $MANUAL_TIMEOUT_MIN min for the container to run on the new image...\"
      end=\$(( \$(date +%s) + $MANUAL_TIMEOUT_MIN * 60 ))
      until on_new; do
        [ \$(date +%s) -lt \$end ] || { echo; echo \"timed out: container is not running on the new image\"; exit 1; }
        printf .; sleep 3
      done
      echo \" recreated on the new image\"
    fi
  else
    sudo \$D compose -p $PROJECT up -d || exit 1
  fi
  if [ -n \"\$old\" ] && [ \"\$old\" != \"\$new\" ]; then
    sudo \$D rmi \$old >/dev/null 2>&1 && echo \"removed old image \${old:7:12}\"
  fi
  printf \"waiting for healthcheck\"
  for i in \$(seq 1 30); do
    s=\$(sudo \$D inspect -f {{.State.Health.Status}} $PROJECT 2>/dev/null)
    [ \"\$s\" = healthy ] && break
    printf .; sleep 2
  done
  echo \" \$s\"
  sudo \$D logs $PROJECT 2>&1 | grep \" starting\" | tail -n 1
  sudo \$D ps --filter name=$PROJECT --format \"{{.Names}}  {{.Image}}  {{.Status}}\"
  [ \"\$s\" = healthy ]
'"

step "4/4 $HEALTH_URL"
curl -fsS --max-time 15 "$HEALTH_URL"; echo
echo "deployed v$VERSION"
