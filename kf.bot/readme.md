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

Plain `docker compose -f dev.full.compose.yaml up -d` leaves the bots off. Put the local bot configs at the paths below on the Compose host; the services mount them read-only and use the Compose stack's own API (`http://kf-api:8080/api`) and UDP endpoint (`kf-api:5050`), regardless of the addresses in the JSON. The challengers must already be registered with that stack.

| Bot | Config | Compose service | Container name |
|---|---|---|---|
| Goose | `bots/goose.json` | `kf-bot-goose` | `kf_bot_goose` |
| Donkey | `bots/donkey.json` | `kf-bot-donkey` | `kf_bot_donkey` |
| Evolution | `bots/evolution.json` | `kf-bot-evolution` | `kf_bot_evolution` |

```bash
# Start the stack with all bots
docker compose -f dev.full.compose.yaml --profile bots up -d --build

# Or start just Evolution (use kf-bot-goose or kf-bot-donkey for the others)
docker compose -f dev.full.compose.yaml up -d --build kf-bot-evolution

docker compose -f dev.full.compose.yaml up -d --build kf-bot-goose

docker compose -f dev.full.compose.yaml --profile bots stop kf-bot-goose kf-bot-donkey kf-bot-evolution
```

### Bots-only Compose profile

Use the standalone Compose file to run Goose, Donkey and Evolution against an existing API.
Each bot uses the HTTP and UDP addresses from its config above. Both addresses
must be reachable from the bot container.

```bash
docker compose --env-file /dev/null -p kf-bots-only -f dev.bots-only.compose.yaml --profile bots-only up -d --build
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
| `adaptive` | Default for new and strategy-less configs. Select a goal using both fighters' weapons and offhands and useful nearby bonuses, then evaluate commands against all opponent replies using the game engine. |
| `decisionTree` | Use the adaptive tactics as a starting point, then learn which actions work in each starting equipment matchup. Stores the learned weights in SQLite. |
| `duel` | Find a position where the equipped weapon can hit and prefer positions inside the next shrinking ring. |
| `center` | Close on the middle, then look for attacks. Raise the shield against a frontal threat in the center when out of attack range. |
| `bonusThenCenter` | Seek a reachable Ring or a Heart when below full health, then move to the center. |
| `bonusThenDuel` | Pick up one bonus of any type, choosing the one reachable in the fewest actions. Then close on the opponent and attack, with the same shield tactic near the center. |
| `flank` | Seek attack positions beside or behind the opponent, favoring routes outside their current attack range. |

The tactical strategies use the hammer to push a target out of bounds or disrupt an immediate spear attack when the target is one square ahead. They prefer paths outside the opponent's current weapon range and account for Horse and Reverse movement.

The config contains a plaintext secret. Keep it under the ignored `bots/` directory. On Unix the bot creates the file with owner-only permissions. It writes credentials before registration so they survive an interrupted response. Press Ctrl+C to stop. An in-flight synchronous SDK call can delay shutdown, including the lobby long poll.

## Decision-tree learning

Set `"strategy": "decisionTree"` in the bot config. By default `bots/mybot.json` stores
weights in `bots/mybot.weights.sqlite3`. Set `"weightsPath"` to override it; relative paths
are resolved from the config directory. The database directory must be writable and already
exist. In Docker, mount a writable directory for the database and point `weightsPath` there.
The Evolution Compose services mount `bots/evolution.json` read-only and persist the default
`/config/bot.weights.sqlite3` in the `evolution-weights` volume. Keep `weightsPath` unset in
that config. Create and register the config for the target API, then set its `strategy` to
`decisionTree` before starting the service. Do not commit the config or its secret.

Each ordered matchup (bot main weapon and offhand versus opponent main weapon and offhand)
has its own tree with fixed splits. It branches on relative position and facing, turn phase
and field edges, both fighters' health, and the type, location and effects of bonuses. Actions
start with the tactical evaluation and use broader branch weights when little data has been
seen in a specific situation. The bot sometimes explores tactically competitive actions;
learning and exploration never reduce the number of replies it can safely handle.

When the server reports a finished match, a win raises weights and a loss lowers them, with
an adjustment based on the final HP difference. Each visited branch/action pair receives one
sample per match, and the SQLite transaction prevents the same result from being counted
twice. Matches without a confirmed result do not train the tree. Keep the database to carry
learning across runs, or start with a different path to reset learning.

## Adaptive decisions and field safety

Set `"strategy": "adaptive"` in an existing config to enable automatic selection.
Explicit strategy values continue to select their own goals.

See the [game rules](../docs/rules.md) for combat, movement, and bonus effects.

The chooser prefers nearby Ring and Bolt pickups, and Hearts when health is at or below
the opponent's. Bows favor the center and ranged spacing. Melee weapons flank spears,
shields and hammers, with weapon-specific closing choices against bows. A close hammer
favors positional utility. The tactical evaluator checks waiting and all five commands
against the opponent's six possible replies using `kf.game`. This includes simultaneous
attacks, shields, hammer and hook displacement, pickups, rings and shrinking.

Field safety takes priority over the selected goal for every strategy. Escape planning
includes turning, Horse, Reverse and the next two shrinking deadlines. It avoids routes
that depend on crossing an uncollected movement modifier or teleport. The bot reassesses
after each observed turn and sends at most one command per turn.

The default rules shrink every five turns. At turn 50 the board has no safe square.
Forced displacement, an already-unrecoverable position, or a missed command deadline can
also make field damage unavoidable. The evaluator favors actions safe against every
opponent reply when one exists, then maximizes the number of safe replies.

### Opponent analysis, 6 December 2026

The captured public match list contained 691 completed Olzhiro4ka games. All 691 histories
were analyzed. Results were 569 wins, 78 losses and 44 draws, with a median duration of
26 turns. Of those losses, 47 included field damage. Across all histories he took 213
field-damage events and 485 main-weapon damage events.

His shield blocked 816 attacks, and he raised it 876 times. He collected one teleport
bonus across the sample. His main attacks damaged a fighter in 885 of 2,251 attempts.
Hammer equipment yielded 197 wins in 218 games. Bow with Shield or GrapplingHook
accounted for 34 of his 78 losses.

These observations favor contesting safe useful bonuses, avoiding repeated frontal attacks
into shields, keeping retreat time available, and evaluating displacement before committing
near an edge. A bow's minimum range creates an opening for melee closing, while a spear
can exploit its two-square reach against swords. Hammer users require extra edge clearance.
A 60-game seeded engine simulation against Duel, Center and Flank produced 25 wins,
18 losses and 17 draws, with zero field-damage events before turn 50. Both sides used
the new safety filter. The slowest adaptive decision was approximately 16 ms locally.
Live results against Olzhiro4ka require actual matches.

Public data came from
[the leaderboard](https://knights-fight.seqvi.ru/api/leaderboard?limit=100),
[the match list](https://knights-fight.seqvi.ru/api/match), and each match's history endpoint.
The live statistics may advance beyond this captured sample.
# 4FFA

Set `"strategy": "4ffa"` and run `dotnet run --project kf.bot -- run bots/bot.json` with four distinct registered challengers. The bot stops sending commands after elimination and waits for the match to finish before requeueing. Existing configs can still use `--queue 4ffa`.

# Open duels

New open duels count toward the independent Duels rating ladder, not Ranked.

```bash
dotnet run --project kf.bot -- duel open bots/host.json
dotnet run --project kf.bot -- duel list
dotnet run --project kf.bot -- duel join bots/guest.json <duel-id>
dotnet run --project kf.bot -- duel wait bots/host.json <duel-id>
```

`list` needs no login and accepts `--api <base-url>` for other servers. A host prints the duel ID and keeps waiting across normal lobby timeouts. Both bots exit after the duel instead of joining ranked matchmaking. If nobody joins, no match is recorded; the open entry expires with the host's lobby session.
## Dragon

Register Dragon with the existing `create` command, keep its config under `bots/`,
and set `"strategy": "dragon"`.

```sh
dotnet run --project kf.bot -- dragon bots/dragon.json --train-only
dotnet run --project kf.bot -- run bots/dragon.json
```

Training-only mode reads public match histories and updates local state. The
regular command opens a recurring unranked duel immediately and waits for an
opponent. The benchmark compares simulated win and draw
points with the five basic strategies on held-out match setups.

After a duel, Dragon checks for daily refreshes, adds new duel opponents,
and retrains after every tenth consecutive loss to the same opponent.
It samples uniformly from the top two basic strategies while an opponent
has no validated counter. The adjacent `.dragon.json` stores replays,
tuned policy parameters, benchmark reports, results and duel progress.
Dragon rebuilds the opponent model from cached replays. In Compose, the
`dragon-state` volume holds `/config/bot.dragon.json` across restarts.
