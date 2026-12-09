#!/usr/bin/env bash
set -euo pipefail
umask 077

manifest=$(realpath -- "${1:?Usage: bash update.sh /path/to/published-images.txt}")
cd /srv/knightfight
exec 9>/run/lock/knightfight-deploy.lock
flock -n 9

if [[ -e releases/pending ]]; then
    printf 'Resolve the pending deployment recorded in releases/pending before retrying.\n' >&2
    exit 1
fi

read_image() {
    awk -v key="$1" '
        index($0, key "=") == 1 {
            value = substr($0, length(key) + 2)
            sub(/\r$/, "", value)
            count++
        }
        END {
            if (count != 1) exit 1
            print value
        }
    ' "$2"
}

api=$(read_image APP_IMAGE "$manifest")
web=$(read_image WEB_IMAGE "$manifest")
registry='registry\.knights-fight\.ru/knights-fight'
if [[ ! "$api" =~ ^$registry/api@sha256:[0-9a-f]{64}$ ||
      ! "$web" =~ ^$registry/web@sha256:[0-9a-f]{64}$ ]]; then
    echo 'Expected API and web digests from KnightFight Harbor.' >&2
    exit 1
fi

services=()
old_api=$(read_image APP_IMAGE deploy.env)
old_web=$(read_image WEB_IMAGE deploy.env)
[[ "$api" == "$old_api" ]] || services+=(api)
[[ "$web" == "$old_web" ]] || services+=(web)
if (("${#services[@]}" == 0)); then
    echo 'Both image references already match deploy.env.'
    exit 0
fi

unset APP_IMAGE WEB_IMAGE
install -d -m 0700 releases
release=$(mktemp -d releases/update-XXXXXXXX)
install -m 0600 deploy.env "$release/previous.env"
awk '!/^(APP_IMAGE|WEB_IMAGE)=/' deploy.env > "$release/candidate.env"
printf 'APP_IMAGE=%s\nWEB_IMAGE=%s\n' "$api" "$web" >> "$release/candidate.env"

previous=(docker compose --env-file "$release/previous.env" -f compose.yaml)
candidate=(docker compose --env-file "$release/candidate.env" -f compose.yaml)
"${candidate[@]}" config --quiet
"${candidate[@]}" pull "${services[@]}"
printf '%s\n' "$release" > releases/pending

if [[ "$api" != "$old_api" ]]; then
    "${previous[@]}" stop api
    if ! bash /srv/knightfight/backup.sh kf-backup@kf-backup-server /backups/knightfight |
        tee "$release/backup.log"; then
        "${previous[@]}" start api
        rm -- releases/pending
        exit 1
    fi
fi

wait_for_http() {
    local url=$1 attempt
    for attempt in {1..18}; do
        if curl -fsS --max-time 5 "$url" >/dev/null; then
            return 0
        fi
        sleep 5
    done
    return 1
}

verify() {
    if [[ "$api" != "$old_api" ]]; then
        wait_for_http 'http://127.0.0.1:18081/api/leaderboard?limit=1' || return 1
        sleep 10
        curl -fsS --max-time 5 'http://127.0.0.1:18081/api/leaderboard?limit=1' >/dev/null || return 1
    fi
    if [[ "$web" != "$old_web" ]]; then
        wait_for_http 'http://127.0.0.1:18082/'
    fi
}

if "${candidate[@]}" up -d --no-deps --no-build --wait --wait-timeout 90 "${services[@]}" && verify; then
    install -m 0600 "$release/candidate.env" deploy.env.next
    mv -f -- deploy.env.next deploy.env
    rm -- releases/pending
    printf 'Deployment verified. Release record: %s\n' "$release"
    exit 0
fi

if [[ "$api" != "$old_api" ]]; then
    "${candidate[@]}" stop api
    printf 'Candidate failed. Review %s/backup.log and recover the database before restarting the API.\n' "$release" >&2
fi
if [[ "$web" != "$old_web" ]]; then
    "${previous[@]}" up -d --no-deps --no-build --wait --wait-timeout 90 web
    wait_for_http 'http://127.0.0.1:18082/'
fi
if [[ "$api" == "$old_api" ]]; then
    rm -- releases/pending
fi
exit 1
