#!/usr/bin/env bash
set -euo pipefail

cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
bot_dir=$(pwd -P)
export BOT_IMAGE=registry.knights-fight.ru/knights-fight/bot:latest

if [[ ${1:-} == --update ]]; then
    compose=(docker compose --env-file compose.vars -f compose.yaml)
    running=$("${compose[@]}" ps --status running --services goose donkey evolution)
    [[ -n "$running" ]] || exit 0
    mapfile -t services <<< "$running"
    "${compose[@]}" pull "${services[@]}"
    "${compose[@]}" up -d --no-deps --pull never "${services[@]}"
    exit 0
fi

if (( $# != 0 || EUID != 0 )); then
    echo 'Run this installer with sudo on the Docker host.' >&2
    exit 1
fi

# Escape the checkout path for a quoted systemd ExecStart argument.
script_path="$bot_dir/install-update-timer.sh"
script_path=${script_path//\\/\\\\}
script_path=${script_path//\"/\\\"}
script_path=${script_path//%/%%}
script_path=${script_path//$/$$}

cat > /etc/systemd/system/knightfight-bots-update.service <<EOF
[Unit]
Description=Update the running KnightFight ranked bots from Harbor
Wants=network-online.target
After=network-online.target docker.service

[Service]
Type=oneshot
ExecStart=/bin/bash "$script_path" --update
EOF

cat > /etc/systemd/system/knightfight-bots-update.timer <<'EOF'
[Unit]
Description=Check Harbor for KnightFight bot updates

[Timer]
OnCalendar=hourly
Persistent=true

[Install]
WantedBy=timers.target
EOF

systemctl daemon-reload
systemctl enable --now knightfight-bots-update.timer
systemctl list-timers knightfight-bots-update.timer
