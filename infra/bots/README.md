# KnightFight bot deployment

| Bot | Strategy | Match mode |
| --- | --- | --- |
| Goose | Adaptive | Ranked |
| Donkey | Duel (seeks attack positions) | Ranked |
| Evolution | Decision tree | Ranked |
| Dragon | Duel | Unranked duel host, disabled by default |

Run these commands from the repository root. The Linux installer requires
Python 3, Docker Compose, and systemd. It generates secrets for missing configs
under the ignored `bots/` directory and reuses existing configs on subsequent runs.
The ranked runners register missing challengers on startup. If a challenger is
already registered, put its original config under `bots/` before running the installer.
The named volume preserves Evolution's learning at `/weights/evolution.sqlite3`.

The templates target `https://knights-fight.ru/api` and UDP port 5050, using the
UDP host advertised by the API. For a different server, update the API URL and
UDP settings in the local configs. Stop any existing runner for the same challenger
before starting this stack.

Compose pulls `registry.knights-fight.ru/knights-fight/bot:latest` when you start
the stack. Log in to Harbor first using the instructions below. To use a local
build, set `BOT_IMAGE` and pass `--pull never`.

```bash
docker build -t kf.bot:latest -f kf.bot/Dockerfile .
BOT_IMAGE=kf.bot:latest docker compose --env-file infra/bots/compose.vars -f infra/bots/compose.yaml up -d --pull never
```

Once Dragon is ready and registered, start it explicitly. It opens one unranked
duel, waits for a challenger, and exits after playing the match. The duel command
currently requires an existing challenger account.

```bash
docker compose --env-file infra/bots/compose.vars -f infra/bots/compose.yaml --profile dragon up -d dragon
```

## Automatic updates from Harbor

The Harbor publish workflow updates `bot:latest` on matching pushes to `master`
and on version tags.
On the Linux Docker host, use a stable checkout path and log in to Harbor with
a pull-only robot. The timer runs as root and uses the same Docker credentials
as the commands below. Wait for the publish workflow to finish before the first pull.

```bash
sudo docker login registry.knights-fight.ru
sudo bash infra/bots/install.sh
```

The timer checks hourly and recreates running ranked bots when the image changes.
A restart may interrupt a match. Stopped bots and Dragon stay outside the update.
Use `sudo journalctl -u knightfight-bots-update.service` to see update results.
