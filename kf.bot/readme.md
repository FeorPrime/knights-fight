# KnightFight bot

The bot registers a challenger, saves its credentials, and repeatedly joins and plays matches using the C# SDK wrapper.

## Docker

Run these commands from the repository root. The Linux image builds and includes `libkf_sdk_c.so` and its runtime dependencies, so you don't need to build the SDK on the host. Use `run`, not `create`, for an already-registered bot: mount its existing JSON read-only rather than baking credentials into the image.

The container sends bot stdout and stderr to `/dev/null`, so `docker logs` won't show bot output. Use `docker ps -a` to check container status.

```bash
docker build -t kf.bot:latest -f kf.bot/Dockerfile .
docker run -d --name kf_bot_mybot --restart unless-stopped \
  --mount "type=bind,source=$(pwd)/bots/mybot.json,target=/config/bot.json,readonly" \
  kf.bot:latest run /config/bot.json
```

Replace `mybot.json` and `kf_bot_mybot` with your config filename and a unique container name. The config's API URL and UDP host/port must be reachable **from the container** (`localhost` refers to the container itself). If needed, append `--api`, `--udp-host`, or `--udp-port` to the `run` command to override the config without editing it. Stop an existing instance of the same challenger before starting a container for it.

### Optional Compose bots

Plain `docker compose up -d` leaves both bots off. Put the existing production configs at the paths below on the Compose host; the services mount them read-only and use the Compose stack's own API (`http://kf-api:8080/api`) and UDP endpoint (`kf-api:5050`), regardless of the addresses in the JSON. The challengers must already be registered with that stack.

| Bot | Config | Compose service | Container name |
|---|---|---|---|
| Goose | `bots/goose.json` | `kf-bot-goose` | `kf_bot_goose` |
| Donkey | `bots/donkey.json` | `kf-bot-donkey` | `kf_bot_donkey` |

```bash
# Start the stack with both bots
docker compose --profile bots up -d --build

# Or start just Goose (use kf-bot-donkey for Donkey)
docker compose up -d --build kf-bot-goose

docker compose --profile bots stop kf-bot-goose kf-bot-donkey
```

### Bots-only Compose profile

Use the standalone Compose file to run Goose and Donkey against an existing API.
Each bot uses the HTTP and UDP addresses from its config above. Both addresses
must be reachable from the bot container.

```bash
docker compose --env-file /dev/null -p kf-bots-only -f bots-only.compose.yaml --profile bots-only up -d --build
```

## Run locally

Running outside Docker requires .NET 10 and the native SDK shared library.

```bash
cmake -S kf.sdk -B kf.sdk/build
cmake --build kf.sdk/build --target kf_sdk_c -j
dotnet test kf.bot.Tests
```

The wrapper finds the library in the repository build directory. For a standalone publish, put the library beside the executable or set `KF_SDK_LIBRARY` to the full path of the library. Its filename is `libkf_sdk_c.dylib` on macOS, `libkf_sdk_c.so` on Linux, and `kf_sdk_c.dll` on Windows.

```bash
dotnet run --project kf.bot -- create bots/bot.json BotName \
  --api https://arena.example.com/api --udp-host game.example.com --udp-port 5050
dotnet run --project kf.bot -- run bots/bot.json
```

Both commands accept `--api`, `--udp-host`, and `--udp-port`. Login returns `udp_host`, and the bot uses that advertised host when `udpHost` is absent. A configured `udpHost` remains an explicit override. For a local development API, use `--udp-port 5051`. Overrides on `run` apply for that invocation.

Set the config's `strategy` field to one of these values.

| Value | Behavior |
|---|---|
| `duel` | Default. Find a position where the equipped weapon can hit and prefer positions inside the next shrinking ring. |
| `center` | Close on the middle, then look for attacks. Raise the shield against a frontal threat in the center when out of attack range. |
| `bonusThenCenter` | Seek a reachable Ring or a Heart when below full health, then move to the center. |
| `bonusThenDuel` | Pick up one bonus of any type, choosing the one reachable in the fewest actions. Then close on the opponent and attack, with the same shield tactic near the center. |
| `flank` | Seek attack positions beside or behind the opponent, favoring routes outside their current attack range. |

The tactical strategies use the hammer to push a target out of bounds or disrupt an immediate spear attack when the target is one square ahead. They prefer paths outside the opponent's current weapon range and account for Horse and Reverse movement.

The config contains a plaintext secret. Keep it under the ignored `bots/` directory. On Unix the bot creates the file with owner-only permissions. It writes credentials before registration so they survive an interrupted response. Press Ctrl+C to stop. An in-flight synchronous SDK call can delay shutdown, including the lobby long poll.
