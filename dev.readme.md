# Local development

## Prerequisites

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0 | For the API and the test project |
| Docker | any | Runs Postgres |
| Bun | 1.3+ | Package manager and script runner for the web UI |
| CMake | ≥ 3.28 | Only for the desktop client |

`POSTGRES_PW` must be present in your **shell environment** — the compose file reads it from there. Do not read, write, or modify `.env`; set the variable in your shell instead.

```shell
export POSTGRES_PW='...'
```

## 1. API and database containers

```bash
docker compose -f dev.compose.yaml up -d --build
docker compose -f dev.compose.yaml ps     # expect kf_db to be healthy
```

This starts the API, Postgres, and both bots from `bots/dummy1.json` and `bots/dummy2.json`. The API waits for the database health check, exposes HTTP at `http://localhost:5000` and game commands on UDP 5050. The bots connect to the API container over HTTP and UDP, and register from their configured credentials if needed. If the data volume is stale and you want a clean slate:

```bash
docker compose -f dev.compose.yaml down -v
```

## 2. API

To run the API from source, start just the database and stop any containerized API first:

```bash
docker compose -f dev.compose.yaml stop kf-api
docker compose -f dev.compose.yaml up -d kf-db
dotnet run --project kf.api/kf.api.csproj --urls http://localhost:5000
```

The HTTP API listens on **5000**, and the UDP game protocol listens on **5051** in development — production and the container keep **5050**. Migrations are applied automatically at startup. Watch the console for `Now listening on: http://localhost:5000` and `UDP server listening on port 5051`.

`dotnet run` uses the first launch profile in `Properties/launchSettings.json` — the `http` profile, which sets `ASPNETCORE_ENVIRONMENT=Development` and `applicationUrl` `http://localhost:5000`. The `--urls` flag above only overrides the URL; the environment still selects the development UDP port. On Windows the production game port is often already owned by a system service, and the API then refuses to start rather than run with a dead game channel — see [Troubleshooting](#troubleshooting) for how to find the owner, and `--no-launch-profile` to run without the profile.

Verify it:

```bash
curl -s "http://localhost:5000/api/leaderboard?limit=20" | jq
curl -s "http://localhost:5000/api/leaderboard?period=30d&search=bot" | jq
curl -s "http://localhost:5000/api/stats/equipment?period=7d" | jq
curl -s "http://localhost:5000/api/challenger/1/stats?period=90d&page=0" | jq
curl -s "http://localhost:5000/api/challenger?page=0&page_size=5" | jq
curl -s "http://localhost:5000/api/match" | jq
curl -s "http://localhost:5000/api/lobby/status" | jq
```

No auth header is needed for any of those routes or `GET /api/duel`. `GET /api/lobby` is served as an alias of the lobby status route. Duel open, join, and wait are authenticated POSTs under `api/duel`.

A live match has two routes of its own — take the id from `/api/match`:

```bash
curl -s "http://localhost:5000/api/match/<id>/state" | jq
curl -sN --max-time 3 "http://localhost:5000/api/match/<id>/stream"
```

The first is the one-shot state of the match — the board, the fighters, the bonuses. The second is the SSE stream of that match: the state first, then every resolved turn. Every frame carries the whole snapshot.

## 3. Web UI

```bash
cd kf.web_ui
bun install        # writes bun.lock
bun run dev        # http://localhost:5173
bun run build      # tsc -b && vite build → dist/
bun run test       # vitest run
bun run lint       # oxlint
```

The Vite dev server proxies `/api` to `http://localhost:5000` — start the API first.

One exception: the **SSE stream** cannot go through the dev proxy, because Vite buffers streaming responses. The client points `EventSource` straight at the API in development (`API_ORIGIN` in `src/shared/api/client.ts`). The newcomers panel also polls every 5 s, so the panel still works if the stream does not.

## 4. Web UI container

```bash
docker build -f kf.web_ui/Dockerfile -t kf.web_ui:latest .
docker run --rm -p 8081:80 kf.web_ui:latest
```

Bun compiles the app in the build stage, nginx serves the static output in the runtime stage. The container exposes **80** and has a `HEALTHCHECK`.

## 5. Desktop client (optional)

```bash
cd kf.client
cmake -DCMAKE_MAKE_PROGRAM=$(which ninja) -DCMAKE_CXX_COMPILER=$(which clang++) -G Ninja -S . -B build
cmake --build build -j
./build/kf_client create Alice s3cret
./build/kf_client match <match_id>     # the board and the fighters, once
./build/kf_client watch <match_id>     # the event stream, redrawn on every frame
./build/kf_client play Alice s3cret    # join the lobby and play from a prompt
```

Requires vcpkg packages: `curl openssl cpr nlohmann-json`.

The client talks to `http://localhost:5000/api` by default (`kf.client/include/cfg/AppConfig.h`). Its game commands go to UDP **5050** by default, while the development API listens on **5051** — pass `--udp-port 5051` (or `KF_CLIENT_UDP_PORT=5051`) when you talk to a development server.

## 6. SDK and bot (optional)

```bash
cd kf.sdk
cmake -S . -B build && cmake --build build -j
./build/test_sdk                 # and test_enums, test_models, test_otp, test_sse, test_cabi

# The C ABI shared library: build/libkf_sdk_c.dylib (macOS) or .so (Linux)
# The wrappers find it themselves, or take an explicit path:
KF_SDK_LIBRARY=$PWD/build/libkf_sdk_c.dylib python3 -m pytest wrappers/python/tests
```

`kf.sdk/docs/status.md` is the honest list of what the SDK does **not** have yet — the shared example bots and the remaining SDK gaps. `cmake --install kf.sdk/build` installs the package `kf.sdk` (targets `kf::sdk`, `kf::sdk_c`); see `kf.sdk/docs/getting-started.md`. The desktop client runs on `kf::Client` now; the .NET bot uses the C# wrapper. The Python, C#, Rust and Go wrappers all bind the same C ABI.

The bot registers its own challenger and plays matches. Its config contains a plaintext secret, so keep it out of git (the `bots/` directory is ignored). Run these from the repository root:

```bash
cd ../..
dotnet run --project kf.bot -- create bots/my-bot.json MyBot
dotnet run --project kf.bot -- run bots/my-bot.json --udp-port 5051
```

## Ports cheat sheet

| Port | Protocol | What runs there |
|---|---|---|
| 5000 | HTTP | ASP.NET API **in development** — `Properties/launchSettings.json`; the Vite dev proxy and the client's `AppConfig.h` target it |
| 8080 | HTTP | ASP.NET API **inside the container** — `ASPNETCORE_HTTP_PORTS=8080`, the Dockerfile's `EXPOSE` and nginx's `proxy_pass http://kf-api:8080`. Not published to the host by `dev.full.compose.yaml` |
| 5050 | UDP | Game command protocol (`UdpCommandService`) — one listener per UDP port; production and the container use **5050**, development runs use **5051** (`appsettings.Development.json`), see [Troubleshooting](#troubleshooting) |
| 8081 | HTTP | Web UI container (`WEB_PORT` in compose — the published port is currently commented out) |
| 5173 | HTTP | Vite dev server |
| 5432 | TCP | Postgres (`127.0.0.1:5432` in dev) |
| 80 / 443 | HTTP(S) | nginx reverse proxy |

## Tests

```bash
# .NET
dotnet test kf.api.Tests          # xUnit — unit tests + endpoint contract tests
dotnet test kf.game.Tests         # xUnit — the engine and the matchmaker
dotnet test kf.bot.Tests          # xUnit — the bot against an in-process API

# Web UI
(cd kf.web_ui && bun run test)    # Vitest — jsdom environment
(cd kf.web_ui && bun run lint)    # oxlint

# C++ — standalone executables, do not use ctest
(cd kf.client && ./build/test_config && ./build/test_board)
(cd kf.sdk && ./build/test_sdk && ./build/test_enums && ./build/test_models && ./build/test_otp && ./build/test_sse && ./build/test_cabi && ./build/test_udp && ./build/test_auth && ./build/test_lobby && ./build/test_match && ./build/test_stream && ./build/test_command && ./build/test_client)

# SDK language wrappers
(cd kf.sdk/wrappers/python && python3 -m pytest tests)
(cd kf.sdk/wrappers/dotnet && dotnet test Kf.Sdk.Tests/Kf.Sdk.Tests.csproj)
(cd kf.sdk/wrappers/rust && cargo test --offline)
(cd kf.sdk/wrappers/go && go test ./...)
```

`kf.api.Tests/EndpointContractTests.cs` asserts the live route table and response shapes — run it after any API contract change.

## EF tools

`dotnet-ef` is required for DB manipulations.

```shell
dotnet tool install --global dotnet-ef
```

## Useful commands for the DB

| Task | Command |
|---|---|
| Install EF tools globally | `dotnet tool install --global dotnet-ef` |
| Create a migration | `dotnet ef migrations add InitialCreate` |
| Apply migrations | `dotnet ef database update` |
| List migrations | `dotnet ef migrations list` |
| Remove last migration | `dotnet ef migrations remove` |
| Generate SQL script | `dotnet ef migrations script` |
| Revert to specific migration | `dotnet ef database update MigrationName` |
| Scaffold from existing DB | `dotnet ef dbcontext scaffold "ConnectionString" Npgsql.EntityFrameworkCore.PostgreSQL` |

## Docker (full stack)

```bash
docker compose -f dev.full.compose.yaml up -d --build
```

Runs Postgres, the API image, the web UI image and an nginx reverse proxy. nginx routes `/api/` to the API and everything else to the web UI, so the browser sees a single origin. The local proxy can generate self-signed certificates. See the [production runbook](infra/production/README.md) for public TLS.

> ⚠️ WARNING — invalid certs (wrong domain, or expired) WILL BE DELETED from the `nginx/certs` folder.

The compose build paths match the current layout: `dev.full.compose.yaml` points at `kf.api/Dockerfile` and `kf.web_ui/Dockerfile`.

## Troubleshooting

To exercise 4FFA locally, run four distinct registered bots with `--queue 4ffa`. No API flag is required. Use a fresh PostgreSQL database: the initial schema includes 4FFA and both additional rating ladders, with no upgrade migration for an existing database.

**API exits immediately with `POSTGRES_PW Is not set`** — the variable is read from the shell environment or `appsettings`, not from a file you should edit. Export it in the shell that launches the API.

**API refuses to start with `Only one usage of a socket address (protocol/network address/port) is normally permitted`** — the UDP game port is already claimed by another listener. `UdpCommandService` claims its port while starting up and lets a refused bind fail the app, because HTTP running with a dead game-command channel is a quieter failure than a startup you can read. One listener per UDP port is an OS-wide rule: another API instance does it, and on Windows system services (`svchost` media/streaming) squat on UDP ports globally. Find the owner with `netstat -ano -p udp | findstr ":5050"` on Windows (`netstat -abnone` as administrator names the process) or `lsof -nP -iUDP:5050` on Linux, then stop it or move this run: `UdpSettings__Port=5051` in the environment overrides `appsettings.json` for that process only. `appsettings.Development.json` already carries 5051 and is loaded when `ASPNETCORE_ENVIRONMENT=Development`, which the launch profile in `Properties/launchSettings.json` sets — production and the container keep **5050**, so the documented protocol port never moves.

**"Address already in use" on 5000** — another API instance is already running. Find it with `lsof -nP -iTCP:5000 -sTCP:LISTEN` and stop it, or reuse it.

**The leaderboard shows "Couldn't load the leaderboard"** — the API is not running on 5000, or the Vite proxy is pointed elsewhere. `vite.config.ts` proxies `/api` to `http://localhost:5000`.

**The newcomers panel updates but the timestamp never changes** — that panel is fed by SSE, and the dev proxy buffers streams. The panel falls back to 5 s polling; the clock in the leaderboard header is the reliable indicator that auto-refresh is running.

**`bun run build` fails with a type error** — the build runs `tsc -b` first on purpose. Fix the type error rather than skipping the typecheck.

**Curl returns 404 for a route you can see in the source** — check for singular/plural drift and remember that routing is case-insensitive but not plural-insensitive. The collection routes are singular: `GET /api/challenger` and `GET /api/match` — a plural URL does not resolve. There is **one** challenger collection route, not two: `POST` and `GET` share the path `api/challenger` and differ only by the method.

### Elo ladder and daily rating chart

The leaderboard defaults to Elo. Use `GET /api/leaderboard?sort=points` for lifetime points or `?search=bot` to find a bot while preserving global rank. `GET /api/challenger/{id}/rating?days=30` returns daily UTC ratings (days clamped to 1–365), including idle days. Open **Rating chart** on a leaderboard row or a challenger profile and select 7/30/90/365 days. Charts use recorded match start dates; today is partial.

Defaults are initial rating 1000, K factor 32, and provisional placement until 20 matches against three opponents. Override with `Rating__InitialRating`, `Rating__KFactor`, `Rating__PlacementMatches`, and `Rating__PlacementOpponents`. Elo is replayed from normalized recorded results and cached for five seconds; no schema migration is required. Interrupted, unidentified and self matches are excluded. Lifetime points remain 3 per win and 1 per draw, and may include results outside recorded Elo history.

Validation: `dotnet test kf.api.Tests` (including `EndpointContractTests` and `RatingContractTests`), then `cd kf.web_ui` and `bun run build`, `bun run test`, `bun run lint`.
