# KnightFight

Turn-based tactics game. Two challengers fight on a shrinking 20×20 battlefield over a shared HTTP API.

The repository holds three clients and one server:

| Component | Stack | Role |
|---|---|---|
| `kf.api/` | ASP.NET Core 10, EF Core + Npgsql | HTTP API — challengers, auth, leaderboard, matches, lobby + the UDP game protocol |
| `kf.web_ui/` | React 19, Vite 8, Tailwind 4, Zustand, React Query | Browser client — leaderboard, equipment stats, newcomers, matches, lobby |
| `kf.client/` | C++23, CMake, OpenSSL, cpr | Desktop client with encrypted authentication |
| `kf.bot/` | .NET 10 | Automated challenger — see `kf.bot/readme.md` |
| `kf.sdk/` | C++23, CMake, cpr, OpenSSL | The game protocol as a library — `kf::Client`, the C ABI and the Python, C#, Rust and Go wrappers; see `kf.sdk/docs/` |
| `compose.yaml` | Docker + nginx | Full stack: Postgres, API, web UI, reverse proxy |

---

## Quick start

```bash
# 1. Database — POSTGRES_PW must be set in the shell environment
docker compose -f dev.compose.yaml up -d

# 2. API — HTTP listens on 5000
dotnet run --project kf.api/kf.api.csproj --urls http://localhost:5000

# 3. Web UI — Bun is the package manager and script runner
cd kf.web_ui && bun install && bun run dev     # http://localhost:5173
```

The API applies its EF migrations on startup. See `dev.readme.md` for the full local workflow and `kf.client/readme.md` for the desktop client.

---

## HTTP API

### Implemented endpoints

Registered by reflection from `IApiMethod` implementations; every URL lives in `kf.api/Infrastructure/ApiMap.cs`.

| Method | URL | Purpose | Auth |
|---|---|---|---|
| GET | `api/auth/public-key` | Server RSA-2048 public key — `{"result":"<PEM>"}` | none |
| POST | `api/auth/login` | Authenticate → encrypted JWT + OTP seed and `udp_host` | none (RSA-encrypted body) |
| POST | `api/challenger` | Register a challenger | none (RSA-encrypted body) |
| GET | `api/challenger` | Newest challengers first, paged (`page`, `page_size`) | none |
| GET | `api/challenger/{id}/stats` | Challenger record, opponents, equipment trends, and history (`page`, `period`) | none |
| GET | `api/challenger/stream` | SSE stream of newcomer events | none |
| GET | `api/challenger/{id}/avatar` | A challenger's avatar (PNG) | none |
| POST | `api/challenger/{id}/avatar` | Upload or replace a challenger's avatar | **Bearer JWT** |
| GET | `api/leaderboard` | Elo ladder (`ladder=ranked`, `duels`, or `4ffa`) or Ranked points (`limit`, 1–100; `sort=rating` or `points`; `search`; `period`) | none |
| GET | `api/challenger/{id}/rating` | Daily Elo history (`days`, 1–365, default 30) | none |
| GET | `api/stats/equipment` | Global observed item win rates and counts, with trends when `period` is supplied | none |
| GET | `api/match` | Live and recorded matches | none |
| GET | `api/match/stream` | SSE snapshots of live matches | none |
| GET | `api/match/{id}` | A single live or recorded match | none |
| GET | `api/match/{id}/state` | The current state of one match — the board, the fighters, the bonuses | none |
| GET | `api/match/{id}/stream` | SSE stream of one match: the state first, then every resolved turn | none |
| GET | `api/match/{id}/history` | Recorded turn frames in chronological order | none |
| POST | `api/lobby` | Join the waiting list; holds the request until a match starts, `408` when none does | **Bearer JWT** |
| GET | `api/lobby/status` (alias `api/lobby`) | Lobby status — waiting count, queue, and the live match of every fighter | none |
| GET | `api/duel` | List open unranked duels (ID, challenger, opening time) | none |
| POST | `api/duel` | Open a duel or return the caller's existing open duel | **Bearer JWT** |
| POST | `api/duel/{id}/join` | Accept a specific open duel and start an unranked match | **Bearer JWT** |
| POST | `api/duel/{id}/wait` | Wait as the host; `408` leaves the duel open while the session is active | **Bearer JWT** |
| GET | `api/health` | API readiness. Returns `online` when the database is reachable, or `503` otherwise | none |
| GET | `api/news` | The most recent finished fights — who defeated who (`limit`, 1–100) | none |
| GET | `/api/test/auth` | Bearer-token check endpoint | **Bearer JWT** |
| GET | `/api/test/otp` | Validate a TOTP code | none |

`kf.api.Tests/EndpointContractTests.cs` asserts this route table and the response shapes against a live host.

### Leaderboard scoring

Ranked is the default. Select `ladder=duels` or `ladder=4ffa` on the leaderboard and challenger rating endpoints for independent Elo ratings. New open duels count toward Duels, with a default cap of three rated matches per pair per UTC match-start day. 4FFA averages three pairwise Elo updates using pre-match ratings; tied placements score as draws. Neither ladder changes Ranked ratings or counters.

The API owns the ranking. The default is an **Elo skill ladder**, starting at 1000 with K = 32 and expected score `1 / (1 + 10^((opponentRating - rating) / 400))`. A win scores 1, a draw 0.5 and a loss 0. Both ratings update from the pre-match values, with no intermediate rounding. Displayed ratings round to whole numbers. Bots without rated matches have a null rank and appear after rated bots; other ties use challenger id. Provisional bots remain visible in the ladder, labeled until they complete 20 matches against at least 3 different opponents. Configure these policies under `Rating:InitialRating`, `Rating:KFactor`, `Rating:PlacementMatches` and `Rating:PlacementOpponents`.

Ranked ratings are replayed deterministically from finished, recorded matches with two distinct identified challengers, ordered by UTC match start and match id. Unknown participants, self matches and interrupted matches are excluded. Snapshots are shared between leaderboard and history requests and cached for five seconds. Lifetime counters alone cannot supply ratings, so rated-game counts may be smaller than lifetime records.

`sort=points` preserves **3 points per win, 1 per draw**, then wins and id. Search is applied after ranking, so it retains global ranks. The UI shows lifetime W–D–L, games and win percentage separately from rated-game count, opponent diversity, seven-day Elo change, last ten rated results, and current lobby/match status. An absent lobby session is labeled “Not in lobby”, not “Offline”.

Daily charts are available from a leaderboard row and on each challenger profile, with 7/30/90/365-day selectors and keyboard/touch date selection. `GET api/challenger/{id}/rating?days=30` returns ordered UTC daily ratings, changes and rated-game counts, carrying the previous rating through idle days. The first day's change includes that day's matches, even when the previous day lies outside the requested range. Seven-day movement covers today and the previous six UTC days. Historical results have no completion timestamp, so both ordering and chart buckets explicitly use **match start date**; today's point is partial. The chart refreshes every 30 seconds, and the leaderboard every five seconds. Failed leaderboard refreshes preserve the last successful data and timestamp.

### Equipment statistics

`GET api/stats/equipment` reports each weapon, off-hand item, and collected bonus with its wins, appearances, draws, and observed win-rate percentage. Win rate is `wins / appearances`; draws are included in appearances and reported separately. Bonus appearances include only fighter-matches where the bonus was collected. These are observed associations, not evidence that an item caused a win; use the sample counts when comparing rates.

Use `period=7d`, `30d`, `90d`, or `all` for equipment, challenger stats, and leaderboard. A bounded leaderboard period ranks by points from recorded completed matches. Equipment and challenger trends use UTC match-start buckets; lifetime wins do not stand in for missing dated results.

### Avatars

Every challenger has an avatar, shown on the leaderboard and in the newcomers panel.

- A player may upload a **PNG or JPG** when registering or replacing an avatar via `kf.client`. The image is center-cropped to a square and scaled to **50×50 px**, then stored in the database as a PNG blob (`Challengers.AvatarBlob`).
- The format is decided by the file's magic bytes, never by the request's `Content-Type` header. Images larger than 4096×4096 are rejected before decoding; uploads are capped at 5 MB.
- A player who chooses nothing is assigned a **random one of ten default avatars** when the challenger is created. The defaults live in `kf.api/Assets/avatars/` and are embedded in the API; the row stores the index (`Challengers.DefaultAvatarIndex`).
- Avatars are served by `GET api/challenger/{id}/avatar` and carry an `ETag`.
- Successful login includes `resultValue.udp_host` alongside the encrypted credentials. For Docker deployments, export `KF_UDP_HOST` with the Docker host IP reachable by game clients before running Compose. Compose passes it to the API as `UdpSettings__AdvertisedHost`. When the setting is empty, the API resolves the HTTP request hostname to an IP.
- `POST api/challenger/{id}/avatar` replaces an avatar and needs a **Bearer JWT** whose `sub` claim is the challenger's id — the same JWT `POST api/auth/login` returns.

### Match state and events

A match can be watched: the API publishes the state of one match and every turn it resolves.

- `GET api/match/{id}/state` — the snapshot of one match: the two fighters with their hit points, the bounds of the board, the bonuses, the turn number, the status and the winner.
- `GET api/match/{id}/stream` — the Server-Sent Events stream of that match. The **first** frame is the state (`kind: "state"`), then every resolved turn arrives as `kind: "turn"` with the events of that turn.
- `GET api/match/{id}/history` — the saved turn frames, including events and resulting snapshots, in turn order.
- `GET api/match/stream` — an initial array of live matches followed by updated arrays when the collection changes.
- Every frame carries the **whole** snapshot, never a delta — so a late subscriber is correct at once, and a dropped frame costs the narration, not the board.
- The stream is **anonymous**. Duel listing is also public; opening, joining, and waiting require a bearer token.
- The consumers are the web UI's `/match/{id}` page and the desktop client's `match`, `watch` and `play` commands.

### Original assignment endpoints → status

| Specified | Status | Implemented as |
|---|---|---|
| `POST /auth` | implemented, renamed | `POST api/auth/login` |
| `POST /signin` | implemented, renamed | `POST api/challenger` |
| `GET /leaderboard` | implemented | `GET api/leaderboard` |
| `POST /lobby` | implemented | `POST api/lobby` |
| `GET /matches?{filter}` | implemented | `GET api/match` |
| `GET /matches/{id}` | implemented | `GET api/match/{id}` |

### Authorization

Bearer authorization applies to `GET /api/test/auth`, `POST /api/lobby`, `POST api/challenger/{id}/avatar`, and the duel POST routes. There is no fallback policy and no global auth filter. The encrypted POST bodies carry their own protection: the payload is sealed with the server's RSA-OAEP-SHA256 public key, and the plaintext secret is hashed with SHA3-512 before storage.

The web UI therefore needs **no** auth flow. The full login flow lives in `kf.sdk`. The desktop client uses `kf::Client` and the bot uses the C# wrapper over the native C ABI.

### Ports

| Port | Protocol | Owner |
|---|---|---|
| 5000 | HTTP | ASP.NET API **in development** — `kf.api/Properties/launchSettings.json`; the Vite dev proxy and the client's `AppConfig.h` target it |
| 8080 | HTTP | ASP.NET API **inside the container** — `ASPNETCORE_HTTP_PORTS=8080`, the Dockerfile's `EXPOSE`, and nginx's `proxy_pass http://kf-api:8080`. Not published to the host |
| 8081 | HTTP | Web UI container (`compose.yaml`, `WEB_PORT` — the published port is currently commented out) |
| 5050 | UDP | Game command protocol — `UdpCommandService` listens here |
| 5051 | UDP | The same listener **in development** (`appsettings.Development.json`); pass `--udp-port 5051` to `kf.client` or `kf.bot` |
| 5173 | HTTP | Vite dev server (`kf.web_ui`) |
| 80 / 443 | HTTP(S) | nginx reverse proxy (`compose-modules/nginx`) |

---

### Challenger profiles

Open a challenger from the leaderboard or newcomers panel. Profiles show recorded match history, including active and interrupted matches, with links to the match pages. The best opponent has the highest win rate against that opponent from the challenger's perspective. The toughest has the highest loss rate. Each requires at least one win or loss, respectively. Draws count toward both rates, and ties favor larger samples. Personal equipment rates use the same definitions as the global table.

## Game design

### Battlefield and rules

See the [full game rules](docs/rules.md) for collision examples, turn order, and bonus effects.

- The battlefield is a square, 20 × 20.
- Fighters outside the active field take 1 damage per turn. A fighter at 0 HP is defeated.
- Both challengers start with 3 hit points.
- Two challengers start from opposite corners — red and blue.
- Two different bonus types spawn on the field.
- Each challenger starts with a different main weapon and a different offhand item from their opponent, and no active bonus.
- Each turn a challenger can move forward, turn 90°, use the main weapon, use the offhand item, or wait.
- After every 5 turns the battlefield shrinks by one tile on every edge.
- Each turn lasts 0.5 seconds.

### Matchmaking

- A challenger declares themselves ready with `POST api/lobby`. The caller is identified by
  the JWT — the `ChallengerName` in the body may only repeat it, never name somebody else.
- The request is held until an opponent shows up. As soon as **two or more** challengers are
  ready, they are paired and a match starts. Four ready challengers start two matches at once.
- The challengers that have been ready the longest are paired first. An odd challenger out
  keeps waiting and is picked up by the next round.
- The pair is taken out of the ready queue as soon as the match starts.
- A challenger who is already in a live match cannot press *ready* again — the request is
  refused with `409 Conflict`.
- If no opponent shows up within 60 seconds, the request ends with `408 Request Timeout` and
  the challenger stays in the ready queue.
- `GET api/lobby` reports the match id and the opponent of every challenger who is fighting,
  so a challenger who was paired by somebody else's request can still find their match.
- Lobby player status is `in_game` while a match is active, otherwise `ready` or `unready`.

**4FFA:** Send `{ "isReady": true, "mode": "4ffa" }` to `POST api/lobby` to queue or retry after a `408`. Send `isReady: false` with the same mode to leave. Four eligible fighters are matched in queue order. Lobby status exposes `freeForAllQueue`. Append `?roster=1` to match list, detail, state, stream, and history requests to include 4FFA; clients that do not opt in retain the two-fighter contract.
- Live games run in memory; recorded turns and their latest state are stored in the database. A restart does not resume a game in progress.

### Weapons

**Main**

1. **sword** — swings in front 3 squares (left one, in front, right one)
2. **spear** — pierces 2 squares in front
3. **bow** — skips the first 2 squares and hits the next 3 (distances 3–5)

**Offhand**

1. **shield** — ignores damage in front, if used
2. **the hummer** — pushes whatever is in front 2 squares away (no damage dealt)
3. **grappling hook** — catches whatever is in 3 squares in front and moves it 1 square towards you

### Bonuses

1. **heart** — active item granting 1 current and maximum HP for the rest of the match
2. **horse** — you now move over 1 square
3. **reverse** — you now move backwards
4. **ring** — whoever stands near you at the end of the turn goes 1 square away from you
5. **tp** — swap squares with the opponent
6. **bolt** — hit your opponent 1 time
7. **storm** — hit you and the opponent 1 time

---

## Game server protocol

**Over TCP (or HTTP):**

- `get state` — max 2 requests per second; returns the squares and whatever stands on them, challengers' HP, weapons and owned bonuses.

**Over UDP (port 5050):** implemented in `kf.api/Infrastructure/Services/UdpCommandService.cs`

- `turn` — turn your challenger 90° left or right
- `hit_main` — use the main weapon on the next turn
- `hit_off` — use the offhand item
- `move` — move forward

Each turn, the game renders its state into a viewable form.

**Packet rules**

- Every packet contains the challenger token obtained for the session.
- Every packet contains the match id.
- The match must already be started.
- Whenever a packet is received it is queued, but only 3 received packets enter the queue — all others are discarded.
- Each turn resolves 1 queued packet.
- An empty queue means wait.

---

## Roadmap

### MVP

- Two players join a match by the same id.
- Both get a synchronised packet with the time to start.
- Both can send their commands into the queue.
- The queue pops commands simultaneously.

MVP covers: spawn, sword / spear / shield, movement, hits.

### Next

- Exercise a full UDP packet-to-`TurnResult` round trip in an end-to-end test.
- Move the SDK's C ABI onto the `kf::Client` facade, and add the shared example bots (see `kf.sdk/docs/status.md`).

---

## Repository layout

```
knights_fight/
├── kf.api/               # ASP.NET Core 10 minimal API
│   ├── Features/         # one class per endpoint (Auth, Challenger, Leaderboard, Matches, Lobby, Test)
│   ├── Infrastructure/   # ApiMap, endpoint base classes, crypto, DbContext, UDP services
│   ├── Models/           # entities, requests, responses, mappers
│   └── Migrations/
├── kf.game/              # the game engine - fighters, weapons, bonuses, shrinking board,
│                        # plus GameManager (registry) and Matchmaker (pairing rule)
├── kf.game.Tests/        # xUnit — the engine and the pairing rule
├── kf.api.Tests/         # xUnit — unit tests + EndpointContractTests
├── kf.web_ui/            # React SPA (Bun + Vite + Tailwind)
│   ├── Dockerfile        # bun build → nginx serve
│   └── nginx.conf        # SPA fallback + cache policy
├── kf.client/            # C++23 desktop client
├── kf.bot/               # .NET automated challenger
├── kf.bot.Tests/         # xUnit — the bot against an in-process API
├── kf.sdk/               # C++23 protocol library, kf::Client, C ABI and four wrappers
│   ├── include/ src/     # the library, the facade and the C ABI
│   ├── wrappers/         # python (ctypes), dotnet (P/Invoke), rust (libloading), go (cgo)
│   └── docs/             # usage docs + client.md + status.md
├── bots/                 # gitignored local bot configs and build output
├── compose-modules/      # nginx + postgres compose fragments
├── compose.yaml          # full stack
├── dev.readme.md         # local development workflow
├── install.sh            # Linux auto-update & deployment cron script
└── AGENTS.md             # notes for AI coding agents
```

---

## Automated deployment (Linux)

An automated deployment script `install.sh` is provided for Linux hosts to continuously sync the repository and redeploy container services upon receiving new commits.

> **Note:** `install.sh` is designed exclusively for Linux environments.

### Usage

```bash
# Install cron job to check and auto-deploy updates every minute
./install.sh --install

# Manually trigger update check, rebuild, and container redeploy on new commits
./install.sh --update

# Uninstall and remove the scheduled cron job
./install.sh --uninstall
```

### Operation

- **Cron Schedule:** Runs every minute via `crontab`.
- **Commit Detection:** Compares Git commit hashes (`git rev-parse HEAD`) before and after `git pull`.
- **Container Redeployment:** If new commits are detected, executes `docker compose build` followed by `docker compose up -d --remove-orphans` to ensure maximum uptime and immediate reflection of updates with zero unnecessary rebuilds.

---

## Known gaps

- **Live matches live in memory, their history does not.** The running state is held by `GameManager`, so a restart loses a game in progress; every resolved turn and the final result are persisted (`StoredMatchTurns`, `MatchHistoryStore`), which is what feeds the leaderboard and the recorded-match endpoints.
- **No end-to-end match run is exercised in tests.** `TurnService` paces `TickAllActiveGames()` and `CommandProcessorTests` cover the queue path, but nothing asserts a full UDP packet-to-`TurnResult` round trip through the running server.
- Elo history covers recorded finished matches with identifiable distinct challengers; older lifetime counters may have no attributable rating history.
