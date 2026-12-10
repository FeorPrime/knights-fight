#!/usr/bin/env bash
set -euo pipefail
umask 077

request=${1:?Usage: bash update.sh /path/to/published-images.txt or --rollback --restore-db}
if [[ "$request" != --rollback ]]; then
    request=$(realpath -- "$request")
fi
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

rollback=false
restore_log=
manifest=$request
if [[ "$request" == --rollback ]]; then
    rollback=true
    if [[ ! -s releases/current ]]; then
        echo 'No previous release recorded by this updater.' >&2
        exit 1
    fi
    last=$(cat releases/current)
    [[ "$last" =~ ^releases/update-[[:alnum:]]+$ ]]
    manifest="$last/previous.env"
    if [[ "$(read_image APP_IMAGE "$manifest")" != "$(read_image APP_IMAGE deploy.env)" ]]; then
        if [[ "${2:-}" != --restore-db ]]; then
            echo 'API rollback restores the previous snapshot and discards later writes. Pass --restore-db to confirm.' >&2
            exit 1
        fi
        restore_log="$last/backup.log"
        if [[ ! -s "$restore_log" ]]; then
            echo 'The previous release has no recorded database snapshot.' >&2
            exit 1
        fi
    fi
fi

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

release_key() {
    printf '%s\n' "$1" "$2" | sha256sum | cut -d ' ' -f 1
}
key=$(release_key "$api" "$web")
if ! "$rollback" && [[ -e "releases/rejected/$key" ]]; then
    echo 'Skipping a release previously rolled back.'
    exit 0
fi

unset APP_IMAGE WEB_IMAGE POSTGRES_PW
install -d -m 0700 releases releases/rejected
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

restore_database() {
    local log=$1 dump scratch preserved
    dump=$(sed -n 's|^Verified backup: .*/||p' "$log") || return 1
    [[ "$dump" =~ ^kf-db-[A-Za-z0-9-]+\.dump$ ]] || return 1
    scratch="kf_restore_${release##*-}_$(date +%s)"
    preserved="kf_preserved_${scratch#kf_restore_}"
    local remote='kf-backup@kf-backup-server:/backups/knightfight'
    mkdir -p "$release/$scratch" || return 1
    rsync -e 'ssh -o BatchMode=yes' -- "$remote/$dump" "$remote/$dump.sha256" \
        "$release/$scratch/" </dev/null || return 1
    (cd "$release/$scratch" && sha256sum -c "$dump.sha256") || return 1
    "${previous[@]}" exec -T db createdb -U kf_user -T template0 "$scratch" </dev/null || return 1
    "${previous[@]}" exec -T db pg_restore -U kf_user -d "$scratch" \
        --exit-on-error --single-transaction < "$release/$scratch/$dump" || return 1
    "${previous[@]}" exec -T db psql -X -v ON_ERROR_STOP=1 -U kf_user -d postgres \
        --single-transaction -c "ALTER DATABASE kf_db RENAME TO \"$preserved\";" \
        -c "ALTER DATABASE \"$scratch\" RENAME TO kf_db;" </dev/null || return 1
    rm -- "$release/$scratch/$dump" "$release/$scratch/$dump.sha256"
    rmdir -- "$release/$scratch"
    printf 'Restored PostgreSQL snapshot. Former database preserved as %s.\n' "$preserved"
}

verify() {
    local config=$1 service id status url attempt ready
    local -a compose=(docker compose --env-file "$config" -f compose.yaml)
    for service in "${services[@]}"; do
        case "$service" in
            api) url='http://127.0.0.1:18081/api/leaderboard?limit=1' ;;
            web) url='http://127.0.0.1:18082/' ;;
        esac
        id=$("${compose[@]}" ps -aq "$service") || return 1
        [[ -n "$id" ]] || return 1
        ready=0
        for attempt in {1..18}; do
            status=$(docker inspect --format '{{.State.Status}} {{.RestartCount}}' "$id") || return 1
            if [[ "$status" != 'running 0' ]]; then
                printf '%s failed startup or restarted (%s).\n' "$service" "$status" >&2
                return 1
            fi
            if curl -fsS --max-time 5 "$url" >/dev/null; then
                ready=$((ready + 1))
                if ((ready == 4)); then break; fi
            else
                ready=0
            fi
            sleep 5
        done
        ((ready == 4)) || return 1
        status=$(docker inspect --format '{{.State.Status}} {{.RestartCount}}' "$id") || return 1
        [[ "$status" == 'running 0' ]] || return 1
    done
}

if [[ -n "$restore_log" ]]; then
    restore_database "$restore_log"
fi

if "${candidate[@]}" up -d --no-deps --no-build --wait --wait-timeout 90 "${services[@]}" &&
    verify "$release/candidate.env"; then
    install -m 0600 "$release/candidate.env" deploy.env.next
    mv -f -- deploy.env.next deploy.env
    printf '%s\n' "$release" > releases/current.next
    mv -f -- releases/current.next releases/current
    if "$rollback"; then
        touch "releases/rejected/$(release_key "$old_api" "$old_web")"
    fi
    rm -- releases/pending
    printf 'Deployment verified. Release record: %s\n' "$release"
    exit 0
fi

echo 'Candidate failed verification. Restoring previous release.' >&2
"${candidate[@]}" logs --no-color --tail 100 "${services[@]}" > "$release/candidate.log" 2>&1 || true
"${candidate[@]}" stop "${services[@]}"
if [[ "$api" != "$old_api" ]]; then
    restore_database "$release/backup.log"
fi
"${previous[@]}" up -d --force-recreate --no-deps --no-build --wait --wait-timeout 90 "${services[@]}"
verify "$release/previous.env"
touch "releases/rejected/$key"
rm -- releases/pending
printf 'Rollback verified. Failed release recorded in %s.\n' "$release" >&2
exit 1
