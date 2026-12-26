#!/usr/bin/env bash
# Sets owner and mode of the bind-mounted folders the containers write to. Run it once before the first `docker compose up`,
# and again after files were created by another user (e.g. git pull as root). Uses sudo only if needed.
#
# Writers running as UID 1000 (compose.yml):
#   assets, temp                  webapi (seed export, seed reports, caches)
#   src/UnshackledWord.Web        web dev server (user "bun")
# Postgres, Garage and the monitoring containers manage their own data folders; these are only created here
# (so they exist before Docker does it), never chowned.
set -euo pipefail

cd "$(dirname "$0")"

readonly OWNER_ID=1000

# Folders owned by the containers themselves, below temp/.
readonly -a SELF_MANAGED=(temp/postgres-data temp/postgres-fresh temp/monitoring)

mkdir -p assets/seed temp/seed-report temp/seed-data temp/webapi-data \
  "${SELF_MANAGED[@]}" temp/monitoring/lgtm temp/monitoring/kuma \
  deploy/garage/volumes/meta deploy/garage/volumes/data

# Everything UID 1000 has to write to, without the self-managed folders.
prune=()
for dir in "${SELF_MANAGED[@]}"; do
  prune+=(-path "$dir" -prune -o)
done

targets=(assets temp src/UnshackledWord.Web)

sudo_cmd=()
if [[ $(id -u) -ne 0 ]]; then
  foreign=$(find "${targets[@]}" "${prune[@]}" ! -uid "$OWNER_ID" -print -quit)
  if [[ $(id -u) -ne $OWNER_ID || -n $foreign ]]; then
    sudo_cmd=(sudo)
  fi
fi

# -h / ! -type l: never follow symlinks out of the repo.
"${sudo_cmd[@]}" find "${targets[@]}" "${prune[@]}" -exec chown -h "$OWNER_ID:$OWNER_ID" {} +
"${sudo_cmd[@]}" find "${targets[@]}" "${prune[@]}" ! -type l -exec chmod u+rwX,g+rwX {} +

echo "Permissions set for: ${targets[*]} (owner $OWNER_ID:$OWNER_ID)"
