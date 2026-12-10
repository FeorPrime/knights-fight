# AGENTS.md

KnightFight — a turn-based tactics game: two challengers fight on a shrinking 20×20 battlefield over a shared HTTP API.

## Setup commands

```bash
# Database (dev) — POSTGRES_PW must be present in the shell environment
docker compose -f dev.compose.yaml up -d

# API — HTTP API listens on 5000 in development
# The --urls flag is explicit on purpose: it overrides launchSettings.json,
# and the Vite dev proxy targets 5000. Drop it and launchSettings applies the
# same value, so either way the dev API must be on 5000.
dotnet run --project kf.api/kf.api.csproj --urls http://localhost:5000

# API build / test
dotnet build knights_fight.slnx
dotnet test kf.api.Tests
dotnet test kf.game.Tests
dotnet test kf.bot.Tests

# Bot — build the native SDK, register once, then play matches
cmake -S kf.sdk -B kf.sdk/build && cmake --build kf.sdk/build --target kf_sdk_c -j
dotnet run --project kf.bot -- create bots/bot.json BotName
dotnet run --project kf.bot -- run bots/bot.json

# Web UI — http://localhost:5173 — Bun is the package manager and script runner
cd kf.web_ui
bun install
bun run dev        # vite dev server
bun run build      # tsc -b && vite build → dist/
bun run test       # vitest run
bun run lint       # oxlint

# Web UI container — bun builds, nginx serves
docker build -t kf.web_ui:latest kf.web_ui
docker run --rm -p 8081:80 kf.web_ui:latest

# Desktop client (C++23 / CMake, needs vcpkg: curl openssl cpr nlohmann-json)
(cd kf.client && cmake -S . -B build -DCMAKE_BUILD_TYPE=Release && cmake --build build -j)

# SDK library + C ABI (CMake fetches cpr and nlohmann-json; needs OpenSSL)
cmake -S kf.sdk -B kf.sdk/build && cmake --build kf.sdk/build -j
# Install the package kf.sdk (targets kf::sdk, kf::sdk_c) and prove it with the consumer
cmake --install kf.sdk/build --prefix kf.sdk/build/prefix
cmake -S kf.sdk/tests/consumer -B kf.sdk/build/consumer -DCMAKE_PREFIX_PATH=$PWD/kf.sdk/build/prefix && cmake --build kf.sdk/build/consumer
# The C ABI library plus the 13 test executables
./kf.sdk/build/test_sdk        # and test_enums, test_models, test_otp, test_sse, test_cabi,
                               #     test_udp, test_auth, test_lobby, test_match,
                               #     test_stream, test_command, test_client

# SDK wrappers
(cd kf.sdk/wrappers/python && python3 -m pytest tests)
(cd kf.sdk/wrappers/dotnet && dotnet test Kf.Sdk.Tests/Kf.Sdk.Tests.csproj)
(cd kf.sdk/wrappers/rust && cargo test --offline)
(cd kf.sdk/wrappers/go && go test ./...)
```

## Project layout

- `kf.api/` — ASP.NET Core 10 minimal API (EF Core + Npgsql, JWT bearer, RSA/AES-GCM crypto, UDP game protocol)
- `kf.game/` — the game engine (fighters, weapons, bonuses, shrinking board) plus `GameManager` and the `Matchmaker`; `kf.api` references it
- `kf.game.Tests/` — xUnit tests for the engine (28 tests)
- `kf.api.Tests/` — xUnit test project (unit tests + `EndpointContractTests.cs`); 256 tests
- `kf.bot/` — .NET 10 console challenger that registers, joins the lobby and plays over HTTP + UDP; it uses the C# SDK wrapper for the protocol and owns its match strategies
- `kf.bot.Tests/` — xUnit strategy and SDK integration tests against an in-process Kestrel API
- `kf.web_ui/` — React 19 + Vite 8 + Tailwind 4 + Zustand + React Query SPA (Bun, Vitest)
- `kf.client/` — C++23 desktop client (CMake, OpenSSL, cpr, nlohmann-json); links `kf.sdk` and runs on its `kf::Client` facade
  - `include/game/`, `src/game/` — the `game` namespace: the text board renderer
  - `include/services/AvatarService.h` — the one service the client still owns: the avatar upload
  - `include/cfg/`, `src/cfg/` — the four-layer configuration and its loader
  - the obsolete copies of the auth, challenger, match, UDP and SSE code are still on disk but **not built**; the protocol lives in `kf.sdk`
- `kf.sdk/` — the C++23 protocol library: the error vocabulary, the configuration, the enums, the crypto primitives (`kf/sdk/crypto/`), the HTTP transport and event stream (`kf/sdk/http/`), the UDP transport (`kf/sdk/udp/`), the models (`kf/sdk/Models.hpp`), the **`kf::Client` facade** (`kf/sdk/Client.hpp`) over `AuthClient`, `LobbyClient`, `MatchClient`/`MatchStream` and `CommandClient`. Its `kf/sdk/c/` headers and the `kf_sdk_c` shared library are the **C ABI** — the seam a bot in another language binds to; the Python (`ctypes`), C# (P/Invoke), Rust (`libloading`) and Go (cgo) wrappers live in `kf.sdk/wrappers/`, and the usage documentation plus the honest status page live in `kf.sdk/docs/` (`status.md` lists what is not built yet)
- `bots/` — local-only bot configs and published binaries; gitignored and holds plaintext bot secrets
- `compose-modules/` — nginx + postgres compose fragments; `dev.full.compose.yaml` — full local stack. Production configuration lives in `infra/production/`.
- `readme.md` — project overview and endpoint table; `dev.readme.md` — local workflow; `kf.client/readme.md` — desktop client; `kf.bot/readme.md` — bot
- `docs/superpowers/` — implementation plans and design specs (tracked in git); each plan carries a status line, and the SDK plan is **partially** executed
- `knights_fight.slnx` — the solution: `kf.api`, `kf.game`, `kf.api.Tests`, `kf.game.Tests`, `kf.bot`, `kf.bot.Tests`

## Architecture: three sources of truth — keep them aligned

The API surface is described in **three** places. They are supposed to agree; keep it that way:

1. **`readme.md`** — the project overview and the endpoint table.
2. **`kf.api/Infrastructure/ApiMap.cs`** — the **implemented** HTTP contract. The single source of truth for what actually exists.
3. **`kf.web_ui/src/entities/*/api.ts`** — the client's expectations.

**When adding or changing an endpoint, update `ApiMap.cs` first, then the client — and never invent URLs in the frontend that aren't in `ApiMap.cs`.** `kf.api.Tests/EndpointContractTests.cs` asserts the live route table and response shapes; run it after any contract change.

### The routes are singular

`ApiMap.cs` defines every collection route in the **singular**. Both `readme.md` and `dev.readme.md` follow the code now — the names in the first column below are what the docs used to say. The code is authoritative:

| The docs used to say | Actually served |
|---|---|
| `api/challengers` | `api/challenger` |
| `api/challengers/stream` | `api/challenger/stream` |
| `api/challengers/{id}/avatar` | `api/challenger/{id}/avatar` |
| `api/matches`, `api/matches/{id}` | `api/match`, `api/match/{id}` |
| `GET api/lobby` | `GET api/lobby/status` — and `GET api/lobby` is served as an alias of it |
| `GET /api/test` | `GET /api/test/auth` |
| `GET /api/test-otp` | `GET /api/test/otp` |

There is **one** challenger collection route, not two — `ApiMap.Challenger.GET_ALL` and `ApiMap.Challenger.CREATE` are the same path (`api/challenger`), differing only by method. No `GET_ALL_LEGACY` constant exists.

Routing is case-insensitive, so `api/Auth` vs `api/auth` does not matter — but singular vs plural does.

### Remaining drift between the docs and the code

There is none left. `readme.md` and `dev.readme.md` are both aligned with the code: the singular
routes, the dev port 5000 and every match route (`api/match`, `api/match/stream`,
`api/match/{id}`, its `state`, `stream` and `history` children) are in their tables, the dev port
5051 is named where it matters, and neither document claims a legacy alias that the API does not
serve. The code is authoritative.

The two client-side bugs that used to live here are **fixed**: `kf.client/src/cfg/ConfigLoader.cpp`
now uses the singular `/challenger/{id}/avatar`, and the client's default base URL is
`http://localhost:5000/api` — in `kf.client/include/cfg/AppConfig.h` *and* in the `CONFIG_KEYS`
table of `ConfigLoader.cpp`, which rewrites every endpoint URL at startup and therefore
overrides the header.

### Ports

| Port | Protocol | Owner |
|---|---|---|
| 5000 | HTTP | ASP.NET API **in development** — `Properties/launchSettings.json` (`applicationUrl`); the Vite dev proxy and `API_ORIGIN` both target it |
| 8080 | HTTP | ASP.NET API **inside the container** — `ASPNETCORE_HTTP_PORTS=8080` from the `mcr.microsoft.com/dotnet/aspnet:10.0` base image, the Dockerfile's `EXPOSE`, and nginx's `proxy_pass http://kf-api:8080`. Not published to the host by `dev.full.compose.yaml` |
| 8081 | HTTP | Web UI container (`dev.full.compose.yaml`, `WEB_PORT` — currently commented out) |
| 5050 | UDP | Game command protocol — `UdpCommandService`, `UdpSettings:Port` in `appsettings.json`; **5051 in development** (`appsettings.Development.json`) because a UDP port has one global namespace and a Windows system service (`svchost`) or a second API instance can already own 5050 — the bind failure now fails startup rather than being logged and swallowed |
| 5173 | HTTP | Vite dev server (`kf.web_ui`) |
| 80 / 443 | HTTP(S) | nginx reverse proxy — routes `/api/` to the API, `/` to the web UI |

HTTP never runs on 5050.

## API contract as implemented

Every route comes from `ApiMap.cs`.

| Method | URL | Defined in | Auth |
|---|---|---|---|
| GET | `api/auth/public-key` | `ApiMap.Auth.GET_PUBLIC_KEY` | none |
| POST | `api/auth/login` | `ApiMap.Auth.LOGIN` | none (RSA-OAEP-SHA256 envelope) |
| POST | `api/challenger` | `ApiMap.Challenger.CREATE` | none (RSA-OAEP-SHA256 envelope) |
| GET | `api/challenger` | `ApiMap.Challenger.GET_ALL` | none (paged: `page`, `page_size`) |
| GET | `api/challenger/stream` | `ApiMap.Challenger.STREAM` | none (SSE) |
| GET | `api/challenger/{id}/avatar` | `ApiMap.Challenger.AVATAR` | none |
| POST | `api/challenger/{id}/avatar` | `ApiMap.Challenger.AVATAR` | `[Authorize]` (Bearer JWT) |
| GET | `api/leaderboard` | `ApiMap.Leaderboard.GET_TOP` | none (`limit`, clamped 1–100, default 20) |
| GET | `api/match` | `ApiMap.Match.GET_ALL` | none |
| GET | `api/match/stream` | `ApiMap.Match.COLLECTION_STREAM` | none (SSE — live matches, re-sent when the collection changes) |
| GET | `api/match/{id}` | `ApiMap.Match.GET_BY_ID` | none |
| GET | `api/match/{id}/state` | `ApiMap.Match.STATE` | none |
| GET | `api/match/{id}/stream` | `ApiMap.Match.STREAM` | none (SSE — state first, then every resolved turn) |
| GET | `api/match/{id}/history` | `ApiMap.Match.HISTORY` | none (recorded turn frames, in turn order) |
| POST | `api/lobby` | `ApiMap.Lobby.JOIN` | `[Authorize]` (Bearer JWT) — the caller is the JWT, not the body |
| GET | `api/lobby/status` | `ApiMap.Lobby.STATUS` | none |
| GET | `api/lobby` | `ApiMap.Lobby.JOIN` (alias) | none |
| GET | `/api/test/auth` | literal, `Features/Test/Test.cs` | `[Authorize]` |
| GET | `/api/test/otp` | literal, `Features/Test/TestOtp.cs` | none |

Docs are served from `Program.cs`: `/api/openapi/{documentName}.json`, `/api/scalar`, and Swagger UI at `/api/swagger`.

Endpoints are registered by reflection: `ApiMapper.RegisterApiEndpoints()` scans for `IApiMethod` implementations, and `MapApiEndpoints()` maps each via `UriPattern`. **Adding a feature = add a class implementing `IApiMethod` and give it an `ApiMap` constant.**

**Authorization:** `[Authorize]` appears on `/api/test/auth`, `POST /api/lobby`, and `POST api/challenger/{id}/avatar` (where the JWT's `sub` claim must match the route `{id}`). There is no `FallbackPolicy` and no global auth filter, so all other endpoints are anonymous — **including the ones the web UI calls**. The web UI needs no auth flow; the encrypted login/create flow and avatar uploads belong to `kf.client`.

### Leaderboard scoring lives in the API

`Features/Leaderboard/LeaderboardGet.cs` defaults to Elo skill rating; `sort=points` preserves **3 points per win, 1 per draw**, then wins and id. `RatingService` replays finished recorded matches between distinct identified challengers by UTC start time and match id, caching snapshots for five seconds. Elo defaults to 1000, K=32, and provisional placement until 20 matches against three opponents; policies live under `Rating` configuration. Unrated bots have null rank and appear last. `limit` is clamped to 1–100, default 20; `search` preserves global ranks. `ApiMap.Challenger.RATING` serves daily UTC ratings at `api/challenger/{id}/rating?days=30` (1–365 days), based explicitly on match start dates and carrying ratings through idle days. Keep lifetime counters separate from rated history and never infer ratings from counters.

**Do not re-implement this in the client.** An earlier revision of the web UI ranked challengers in the browser; it was removed once the API endpoint landed, because two implementations of the same rule are exactly how this repo's contracts drifted apart before. The web UI only renders what `GET /api/leaderboard` returns.

### Avatar URLs are generated by the API

`ApiMap.Challenger.AVATAR` is the single source for avatar paths: `AvatarUrl.For(id)` (`Models/Mappers/AvatarUrl.cs`) builds `/api/challenger/{id}/avatar` and is embedded in the paged-challenger, leaderboard and lobby responses. Never hardcode an avatar path in a client.

### The ready request waits for the match

`POST /api/lobby` is a long poll, not a plain write:

- **The caller is the JWT, not the body.** The name comes from the `unique_name` claim (both
  `JwtRegisteredClaimNames.UniqueName` and `ClaimTypes.Name` are checked — the default inbound
  claim mapping renames it). The body's `ChallengerName` is optional and may only repeat that
  name; naming somebody else is `403`, a token without a usable name is `401`, a caller without
  a lobby session is `404`.
- **The request is held for up to 60 seconds** (`LobbyJoin.DefaultWaitSeconds`, overridable
  with `Lobby:WaitSeconds`) while it polls for a match. When none appears it ends with
  `408 Request Timeout` and the challenger stays in the ready queue.
- **One live match per challenger.** A challenger who is already in an `InProgress` game is
  refused with `409 Conflict`, and `LobbyMatchService` never pairs them again.
- After a match, each player can queue immediately but must wait a random 10–20 seconds
  before starting another match. Eligible players are paired by smallest Elo gap first,
  with queue age breaking ties. Unrated players use the configured starting Elo.
- The wait keeps the lobby session alive with `IOtpSeedsProvider.Touch` — the session expires
  after a minute of inactivity, which is exactly the length of the wait.

`LobbyMatchService` is the only place that pairs challengers; its `SemaphoreSlim` gate keeps two
simultaneous ready requests from creating the same match twice. `ILobbyMatchService.FindRunningMatch`
is the single way to ask whether a challenger is fighting — both the lobby read model and the
ready endpoint use it, so the match id and the opponent are reported the same way everywhere.

## Web UI: what is already fixed — don't reintroduce these

- `@/*` path mapping lives in `tsconfig.app.json` (`paths`, **no** `baseUrl` — TypeScript 7 removed it) and mirrors the alias in `vite.config.ts`.
- The `src/shared/ui ` directory with the trailing space is gone; the folder is `src/shared/ui`.
- `react-error-boundary` and `@tanstack/react-query-devtools` are declared in `package.json`.
- The ky `beforeError` hook returns `state.error` (an `Error`), not the `BeforeErrorState` it receives. ky 2.x renamed `prefixUrl` → `prefix` — the client uses `prefix: '/api'`.
- The entry point is `src/app/App.tsx`, and `src/index.css` carries the single `@import "tailwindcss"`. The Vite template (`src/App.tsx`, `src/App.css`, `src/assets/*`, `public/icons.svg`) is deleted.
- Vitest is pinned to **v5** — Vitest 3 bundles its own rollup-based Vite and cannot type-check Vite 8's rolldown plugins.
- `vite.config.ts` uses `import.meta.dirname`, not `__dirname` — Vite 8's native config loader has no CommonJS globals.
- TypeScript 7 defaults `strict` to on even though `tsconfig.app.json` never sets it — do not assume the compiler is lenient.
- The newcomers SSE URL is `api/challenger/stream`, matching `ApiMap.Challenger.STREAM`.
- **`/match/{id}` is a route of its own.** The board renderer lives on a dedicated page (`src/pages/match/MatchPage.tsx`, the widgets in `src/widgets/match/`), not on the dashboard — the dashboard links to it from the Current Matches widget. The page reads `GET api/match/{id}/state` and follows `GET api/match/{id}/stream` for the turns; the state query doubles as the fallback when the stream dies.

### The dev proxy buffers SSE — the client works around it

The Vite dev proxy **buffers streaming responses**, so an `EventSource` on `/api/...` never receives frames in development. `API_ORIGIN` in `src/shared/api/client.ts` points the stream straight at the API when `import.meta.env.DEV`, and is empty in production where the SPA and API share an origin.

nginx has the same problem — `proxy_buffering off;` is required on the `/api/` location in `compose-modules/nginx/configs/*.template`, or it buffers the stream too. The web UI's own `kf.web_ui/nginx.conf` does not proxy `/api` at all — the outer reverse proxy in `compose-modules/nginx` owns that location.

The newcomers panel polls every 5 s as a fallback, so a dead stream degrades to polling rather than an empty panel.

## Build, test and run

```bash
cd kf.web_ui
bun install            # package manager + script runner
bun run dev            # dev server on :5173, proxies /api → :5000
bun run build          # tsc -b && vite build → dist/
bun run test           # vitest run (jsdom)
bun run lint           # oxlint
```

`bun run build` type-checks first, so type errors fail the build before bundling. Tests live next to the code (`*.test.ts`).

The container is two-stage: `oven/bun:1-alpine` installs with `--frozen-lockfile` and builds, then `nginx:alpine` serves `dist/` using the checked-in `nginx.conf` (SPA fallback, immutable asset caching, `no-cache` on `index.html`).

**Why Bun:** it was benchmarked against Deno on this project — install 5.1s vs 8.3s, `vitest run` 1.5s vs 2.2s — and it keeps `package.json` as the only manifest. Deno's `deno fmt` would reformat the whole codebase and `deno check`/`deno lint` duplicate `tsc` and oxlint.

Note: `kf.web_ui/` contains a stale `package-lock.json` alongside `bun.lock`. Bun is the package manager — don't regenerate the npm lockfile.

## Manual verification

```bash
# 1. DB
docker compose -f dev.compose.yaml up -d

# 2. API on 5000
dotnet run --project kf.api/kf.api.csproj --urls http://localhost:5000

# 3. Every route the web UI calls
curl -s "http://localhost:5000/api/leaderboard?limit=20" | jq
curl -s "http://localhost:5000/api/challenger?page=0&page_size=5" | jq
curl -s "http://localhost:5000/api/match" | jq
curl -s "http://localhost:5000/api/lobby/status" | jq

# 4. The SSE stream stays open (headers only, no body until an event fires)
curl -sN --max-time 3 -i "http://localhost:5000/api/challenger/stream" | head -8

# 5. UI
cd kf.web_ui && bun install && bun run dev
```

Browser check: DevTools → Network → Fetch/XHR. The leaderboard shows **Top Fighters** with rank badges and points, and a *"Updated HH:MM:SS"* stamp that changes every 5 seconds — that is the auto-refresh working. The newcomers panel lists the newest challengers with their registration time, and the Current Matches / Lobby tabs show live counts.

The encrypted POST flows (`POST /api/challenger`, `POST /api/auth/login`) need an RSA-OAEP-SHA256 encrypted body and are only exercised by `kf.client` — plain `curl` will not do. Note the API deserializes those bodies with **default** `JsonSerializerOptions` (no camelCase policy), so the JSON property names must be PascalCase: `{"ChallengerName":"...","Secret":"..."}`.

## News Feed

- The News Feed reads its announcements from `kf.web_ui/src/widgets/news/announcements.md`. Keep the feed file-based and independent of Git history and repository access.
- Publish dated announcements only for gameplay changes, SDK updates, or new features for players or bot authors. Skip infrastructure, builds, deployments, and other internal technical changes. Use `YYYY-MM-DD | Title` on the first line, followed by a short description of what changed for players or bot authors. Separate entries with a blank line.

## Code style

- **API:** C# 12 / .NET 10, file-scoped namespaces, primary constructors, `Nullable` enabled, `ImplicitUsings` on.
- **Namespaces vs folders.** The projects are `kf.api/` and `kf.api.Tests/`, but the C# namespaces are still `KnightFight.Api` / `KnightFight.Api.Tests` (pinned via `RootNamespace` in the csproj). Namespace does **not** match the folder name — do not "fix" it casually.
- **Endpoints:** inherit from a base in `Infrastructure/EndpointsMethods/` (`GetEndpoint`, `GetFilteredEndpoint`, `PostEndpoint`, `EncryptedPostEndpoint`, `StreamEndpoint`); put the URL in `ApiMap`, never inline it.
- **Binding attributes belong on the override.** The framework binds the most-derived override and does not inherit binding attributes from the base — `[AsParameters]` / `[FromBody]` must sit on the override. This is called out in comments in `GetFilteredEndpoint.cs` and `EncryptedPostEndpoint.cs`; follow it.
- **JSON:** camelCase for responses, source-generated via `AppJsonContext` (`JsonSourceGenerationOptions` with `PropertyNamingPolicy = CamelCase`). Request bodies decrypted from the envelope are deserialized with default options — PascalCase property names.
- **Web UI:** TypeScript strict, `verbatimModuleSyntax`, `noUnusedLocals`/`noUnusedParameters` on; 4-space indent, single quotes; Tailwind utility classes inline; `cn()` helper for conditional classes; feature-first folders `entities / widgets / pages / shared / app`; barrel `index.ts` per entity and widget folder (the `shared/` folders have no barrels).
- **Client:** the endpoint path defaults live in **two** places — `include/cfg/AppConfig.h` and the `CONFIG_KEYS` table in `src/cfg/ConfigLoader.cpp`. `AppConfig.h` says so in a comment. **Fix both or neither**: `ConfigLoader` rewrites every endpoint URL from its own table at startup, so `AppConfig.h` alone has no effect. The two newest keys are the match endpoints: `match-state-url` (`/match/{id}/state`) and `match-stream-url` (`/match/{id}/stream`). The CLI translates the client's `cfg::AppConfig` into a `kf::Config` once, in `CliApp::sdkConfig`, and then uses only `kf::Client`.
- **Bot:** `kf.bot` is .NET 10 with namespace `KnightFight.Bot`. It uses the C# SDK wrapper over the native C ABI for registration, login, lobby, match state and UDP commands. Build `kf_sdk_c` before running the bot or its integration tests.
- **SDK:** C++23, the `kf` / `kf::crypto` / `kf::http` / `kf::udp` namespaces, every public fallible call returns `kf::Result<T>`, no exception crosses a public boundary, and no public header includes `cpr/cpr.h`. The crypto primitives follow the same rule — `kf::Result<T>`, with `ErrorCode::Crypto` (or `Protocol` for a malformed JWT). `kf::Client` composes the four clients and owns the session; the clients take `IHttpClient` / `IUdpClient` so they are testable without a network. The wrappers marshal the C ABI only and never re-implement the protocol. The C ABI delegates the session and client calls to the facade.
- **Crypto:** never roll your own — `CryptoService` (RSA-OAEP-SHA256 + AES-256-GCM), `OtpService`, `Base32` are the sanctioned primitives.

## Testing instructions

- Engine unit tests: `dotnet test kf.game.Tests` (xUnit — combat, movement, bonuses, shrinking board, matchmaker).
- API unit tests: `dotnet test kf.api.Tests` — 256 tests (xUnit; OTP RFC, Base32, auth service, OTP seed provider, command processor, match history, avatars, the public-key contract).
- API contract tests: `kf.api.Tests/EndpointContractTests.cs` asserts the live route table, the leaderboard ordering, the SSE stream and the paged challenger shape via `WebApplicationFactory`. It runs against an in-memory database and binds UDP to an ephemeral port, so it needs no Postgres.
- Bot tests: `dotnet test kf.bot.Tests` — strategy tests and SDK integration against an in-process Kestrel API (`CustomWebApplicationFactory`).
- Web UI: `cd kf.web_ui && bun run test` (Vitest, jsdom; 13 files, 62 tests). Tests sit next to the code as `*.test.ts`.
- The client's tests are **separate CMake targets** — `test_config` and `test_board`, each a standalone executable with its own `main()`. None is registered with CTest, so `ctest` finds nothing. Run them directly: `./build/test_config`. The protocol tests live in the SDK: `test_sdk`, `test_enums`, `test_models`, `test_otp`, `test_sse`, `test_cabi`, `test_udp`, `test_auth`, `test_lobby`, `test_match`, `test_stream`, `test_command` and `test_client`, all built into `kf.sdk/build/`.
- The SDK's language wrappers have their own suites: `cd kf.sdk/wrappers/python && python3 -m pytest tests`, `cd kf.sdk/wrappers/dotnet && dotnet test Kf.Sdk.Tests/Kf.Sdk.Tests.csproj`, `cd kf.sdk/wrappers/rust && cargo test --offline`, and `cd kf.sdk/wrappers/go && go test ./...`.
- **The client and SDK tests use a counting `check` helper, not `assert`.** A release build defines `NDEBUG`, and `assert` compiles the whole file away — the executable then reports success while testing nothing.
- All tests must pass before opening a PR.

## PR & commit conventions

- **This directory is the git repository root** — `/Users/feor/projects/students/TOPAI/knights_fight`. The project used to live inside the `Practice` container repo next to `bitmap/` and `idx_lst/`, but it was moved out and now has its own repository. All commands in this file are relative to the repository root, so `git add AGENTS.md` from here stages `AGENTS.md`.
- Branch from `master` (the default branch); never push to it directly.
- Conventional commits (`feat:` / `fix:` / `docs:` / `refactor:`).
- No CI is configured in this repo — run the build, test and typecheck commands above locally before opening a PR.

## Security

- The KnightFight repository is private. Public bot setup instructions must use the SDK ZIP served by the site at `/sdk/kf-sdk.zip` and commands that work with its extracted contents.

- **Never read, write, or modify `.env`.** It holds `POSTGRES_PW` and is excluded from the Docker build via `.dockerignore`. Agents must leave it alone entirely — set the variable in the shell environment instead. Do not `cat`, `grep`, `source`, or echo its contents to inspect it.
- `.env` is correctly ignored by `*.env` in the repo-root `.gitignore`. Keep it that way — do not commit it or add a negation rule.
- Never commit secrets. `CryptoService.STATIC_KEY` is generated per-process at startup and must not be hardcoded; the same applies to `CryptoService`'s in-memory RSA key.
- `POST /api/challenger` and `POST /api/auth/login` accept RSA-OAEP-SHA256 encrypted payloads; the plaintext secret is hashed with SHA3-512 before storage (`CryptoService.GetHash`). Never log secrets or decrypted payloads.
- The web UI requires no authorization — it calls only anonymous endpoints. Do not add auth to the frontend speculatively; the authenticated client is `kf.client`.
- **Bot configs hold a plaintext secret.** `kf.bot create` writes one at a path you name (owner-only permissions on Unix); `bots/` is gitignored and is where local configs and published binaries live. Never commit a bot config, print its secret, or move one out of `bots/` without reason.
- UDP commands authenticate with a per-challenger TOTP (`CommandProcessor.ValidateAuthenticationAsync`) and are rate-limited per challenger — keep both when extending the protocol.
