#!/usr/bin/env bash
set -euo pipefail

if (( EUID != 0 )); then
    echo 'Run this installer with sudo on the Docker host.' >&2
    exit 1
fi

cd -- "$(dirname -- "${BASH_SOURCE[0]}")"
umask 077
mkdir -p ../../bots

for bot in goose donkey evolution dragon; do
    config="../../bots/$bot.json"
    if [[ -e "$config" ]]; then
        if ! python3 -c 'import json, sys; secret = json.load(open(sys.argv[1])).get("secret"); sys.exit(not isinstance(secret, str) or not secret.strip())' "$config"; then
            echo "Missing secret in $config. Restore the existing credential, or remove the empty config if the bot has never registered." >&2
            exit 1
        fi
        continue
    fi

    python3 - "configs/$bot.json" "$config" <<'PYTHON'
import json
import secrets
import sys

with open(sys.argv[1], encoding="utf-8") as template:
    config = json.load(template)
config["secret"] = secrets.token_hex(32)
with open(sys.argv[2], "x", encoding="utf-8") as destination:
    json.dump(config, destination, indent=2)
    destination.write("\n")
PYTHON
done

docker compose --env-file compose.vars -f compose.yaml up -d goose donkey evolution
bash install-update-timer.sh
