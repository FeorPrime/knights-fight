#!/usr/bin/env bash
set -euo pipefail
umask 077

backup_target=${1:?Usage: bash backup.sh user@backup-host:/absolute/path/}
exec 9>/run/lock/knightfight-backup.lock
flock -n 9

game=(docker compose --env-file /srv/knightfight/deploy.env -f /srv/knightfight/compose.yaml)
harbor=(docker compose --project-directory /srv/harbor/install -f /srv/harbor/install/docker-compose.yml)
backup_dir=$(mktemp -d /srv/knightfight/backup.XXXXXXXX)
game_stopped=false
harbor_stopped=false

cleanup() {
    local status=$?
    trap - EXIT
    if "$harbor_stopped"; then "${harbor[@]}" start || status=1; fi
    if "$game_stopped"; then "${game[@]}" start || status=1; fi
    printf 'Backup staging directory: %s\n' "$backup_dir"
    exit "$status"
}
trap cleanup EXIT

game_stopped=true
"${game[@]}" stop
harbor_stopped=true
"${harbor[@]}" stop

archive="$backup_dir/knightfight-$(date -u +%Y%m%dT%H%M%SZ).tar.gz"
tar --numeric-owner --selinux --xattrs -czf "$archive" -C / \
    srv/harbor srv/knightfight/postgres srv/knightfight/compose.yaml \
    srv/knightfight/deploy.env etc/nginx/conf.d/knightfight.conf etc/letsencrypt

"${harbor[@]}" start
harbor_stopped=false
"${game[@]}" start
game_stopped=false

rsync -e 'ssh -o BatchMode=yes' -- "$archive" "$backup_target"
rm -- "$archive"
rmdir -- "$backup_dir"
