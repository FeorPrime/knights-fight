#!/usr/bin/env bash
set -euo pipefail
umask 077

backup_host=${1:?Usage: bash backup.sh user@backup-host /absolute/backup/path}
backup_path=${2:?Supply the absolute backup directory}
if [[ ! "$backup_host" =~ ^[a-zA-Z0-9_.-]+@[a-zA-Z0-9_.-]+$ ||
      ! "$backup_path" =~ ^/[a-zA-Z0-9_./-]+$ ]]; then
    echo 'Expected user@host and an absolute directory without spaces' >&2
    exit 2
fi

exec 9>/run/lock/knightfight-backup.lock
flock -n 9

game=(docker compose --env-file /srv/knightfight/deploy.env -f /srv/knightfight/compose.yaml)
backup_dir=$(mktemp -d /srv/knightfight/backup.XXXXXXXX)
trap 'printf "Backup staging directory: %s\n" "$backup_dir" >&2' EXIT
cd "$backup_dir"
snapshot="kf-db-$(date -u +%Y%m%dT%H%M%SZ)-${backup_dir##*.}.dump"

"${game[@]}" exec -T db pg_dump -U kf_user -d kf_db -Fc > "$snapshot"
"${game[@]}" exec -T db pg_restore --list < "$snapshot" >/dev/null
sha256sum "$snapshot" > "$snapshot.sha256"
rsync -e 'ssh -o BatchMode=yes' -- "$snapshot" "$snapshot.sha256" "$backup_host:$backup_path/"
ssh -o BatchMode=yes -- "$backup_host" "cd '$backup_path' && sha256sum -c '$snapshot.sha256'"
rm -- "$snapshot" "$snapshot.sha256"
cd /
rmdir -- "$backup_dir"
trap - EXIT
printf 'Verified backup: %s:%s/%s\n' "$backup_host" "${backup_path%/}" "$snapshot"
