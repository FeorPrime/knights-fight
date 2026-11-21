# Match Renderer and Interactive Client — Design Spec

**Date:** 2026-11-21
**Status:** Approved
**Feature:** The live state of a match becomes visible and playable — a board renderer in the web
UI driven by an event stream, and an interactive desktop client that can watch and play a match.

**Depends on:** `2026-11-21-multi-challenger-match-start-design.md` (instant pairing, the JWT-scoped
ready endpoint, the 60-second wait). This spec assumes that contract is in place.

---

## 1. Problem

The engine simulates a match in full — two knights on a shrinking 20×20 battlefield, weapons,
bonuses, hit points — and it does so every 500 ms. None of it is visible.

1. **The match state cannot be read.** `GET api/match` and `GET api/match/{id}` return only
   `MatchDto` — id, two names, status, `startedAt`. The `GameSnapshot` the engine produces
   (positions, directions, hit points, weapons, bonuses, board bounds) is never exposed. A client
   cannot draw the fight even if it wanted to.

2. **The turn results are thrown away.** `TurnService` resolves every active match every 500 ms and
   gets a `TurnResult` back — a list of `GameEvent`s (`Moved`, `FighterDamaged`, `BoardShrunk`,
   `BonusCollected`, `GameEnded`, …) plus the snapshot after the turn. The service logs them at
   Debug level and drops them. The narration of a match exists for exactly zero milliseconds.

3. **The desktop client is one-shot.** `CliApp::run` dispatches a single command and exits. The
   client already holds everything a player needs — a JWT, an OTP seed, the UDP command grammar
   (`move`, `hit_main`, `hit_off`, `turn left|right`) — but it cannot show a board, and it cannot
   take input while a match runs. The UDP channel is one-way (command in, no feedback), so a
   player has no idea what the fight looks like while they are in it.

The web UI has the same blindness: the "Current Matches" widget shows a name-versus-name list and
nothing else.

## 2. Decisions

Settled with the user before writing this spec.

| Decision | Choice | Rationale |
|---|---|---|
| Event delivery | **Per-match SSE + a one-shot state endpoint** | Push is what a live board needs; a one-shot endpoint covers scripts, tests and the client's non-interactive command. A single global stream would force every subscriber to filter every other match's traffic. |
| Web UI placement | **A dedicated `/match/{id}` page** | A match is a screen of its own, and a deep link is shareable. The tabbed shell stays as it is. |
| Web UI renderer scope | **Full board grid + hit points + event feed** | The board is the feature. HP bars give the fight a scoreboard; the feed narrates it. |
| Web UI routing | **`react-router-dom`** | Standard routing: route params, link navigation, a working back button. A hand-rolled switch would own all of that for one dynamic route. |
| Desktop client | **Both watch and play, as separate subcommands** | Watching is useful without a secret; playing is the point of the client. Both share the same board renderer and the same stream client. |
| Plan shape | **One plan, three ordered phases** | Both clients depend on the same API foundation, so it has to land first; the two client phases are independent of each other and can be reviewed separately. |
| Authorization | **The new endpoints are anonymous** | The web UI calls only anonymous endpoints — adding auth would break that rule for a spectator view. The client's UDP commands stay TOTP-authenticated as they are. |

## 3. Current state

### What exists

| Piece | Location | Note |
|---|---|---|
| Turn resolution | `kf.api/Infrastructure/Services/TurnService.cs` | Hosted service, ticks every live match every `TurnSettings:IntervalMs` (default 500 ms) via `IGameManager.TickAllActiveGames()`. The `TurnResult` it receives is logged and dropped. |
| Turn payload | `kf.game/Engine/TurnResult.cs` | `TurnResult { TurnNumber, Fighter1Action, Fighter2Action, BoundsBefore, BoundsAfter, DidBoardShrink, Events[], StateAfterTurn }`. `GameEvent { EventType, Description, SubjectId, Position, Value }`. |
| State snapshot | `kf.game/Engine/TurnResult.cs` | `GameSnapshot { GameId, TurnNumber, Status, Winner, Bounds, Fighter1, Fighter2, Bonuses }`, `FighterSnapshot`, `BonusSnapshot`. Produced by `IGame.CreateSnapshot()`. |
| Board model | `kf.game/Common/BoardBounds.cs` | 20×20, shrinks one row and column per side; `ShrinkAmount`/`TurnsPerShrink` in `GameConfig`. |
| SSE plumbing | `kf.api/Infrastructure/EndpointsMethods/StreamEndpoint.cs` | Generic `StreamEndpoint<TEvent>`: writes `data: {json}` frames, flushes each one, sets `X-Accel-Buffering: no`. Used by `api/challenger/stream`. |
| Pub/sub pattern | `kf.api/Infrastructure/Services/INewcomerNotificationService.cs` | One bounded channel per subscriber, `DropOldest`. The match broker follows the same shape. |
| Match list | `kf.api/Features/Matches/MatchesGetAll.cs` | `GET api/match` → `MatchDto[]`. |
| Web UI shell | `kf.web_ui/src/app/App.tsx` | Tab bar + `MainPage`, no router. `viewStore` (zustand) holds the active tab. |
| Web UI SSE | `kf.web_ui/src/shared/lib/sse.ts` | `createSSE(url, onMessage)` over `EventSource`; `API_ORIGIN` points the stream straight at the API in dev because the Vite proxy buffers responses. |
| Client CLI | `kf.client/src/cli/CliApp.cpp` | One-shot dispatch: `create`, `avatar`, `login`, `ready`, `lobby`, `send-cmd`. |
| Client models | `kf.client/include/models/*.h` | Header-only DTOs with `from_json`/`to_json` free functions. |
| Client HTTP | `kf.client/src/http/CprHttpClient.cpp` | CPR 1.10.5. `cpr::WriteCallback` is available for streamed responses. |
| Client UDP | `kf.client/src/services/UdpCommandService.cpp` | Builds and sends the UDP packet; the grammar is `move`, `hit_main`, `hit_off`, `turn left|right`. |
| Client login | `kf.client/include/services/AuthService.h` | `login()` returns `{jwt, otp}` — the JWT for HTTP and the OTP seed for UDP commands. |

### What is missing

- No endpoint exposes `GameSnapshot`.
- No endpoint carries `GameEvent`s.
- The web UI cannot route to `/match/{id}`.
- The client cannot read a match state, cannot render a board and cannot take interactive input.

## 4. Architecture

```
TurnService  (every 500 ms, resolves every live match)
    │  TurnResult { Events[], StateAfterTurn }
    ▼
IMatchEventBroker          (singleton; one bounded channel per subscriber per match)
    │
    ├──► GET api/match/{id}/stream   (SSE)  ──► web UI /match/{id} page
    │       frame 1: kind="state"           the current snapshot
    │       frame N: kind="turn"            that turn's events + the snapshot after it
    │
    └──► GET api/match/{id}/state   (JSON) ──► CLI one-shot dump, web UI fallback
```

**Every frame carries the whole snapshot, never a delta.** A client that connects late is instantly
correct, and a frame that gets dropped costs the narration of one turn but never the board. The
board is small — two fighters, two bonuses, four bounds — so the redundancy is cheap.

## 5. API contract

### 5.1 Endpoints

| Method | URL | Defined in | Auth | Response |
|---|---|---|---|---|
| GET | `api/match/{id}/state` | `ApiMap.Match.STATE` | none | `MatchStateDto`, or 404 |
| GET | `api/match/{id}/stream` | `ApiMap.Match.STREAM` | none | SSE frames of `MatchEventFrameDto` |

Both are read-only views of a match that already exists. `id` is the match id as a GUID — the same
string `GET api/match/{id}` takes and `MatchDto.Id` carries.

`api/match/{id}/state` and `api/match/{id}/stream` do not collide with `api/match/{id}`: ASP.NET
Core matches route templates by segment count.

No reverse-proxy change is needed: nginx already sets `proxy_buffering off` and
`proxy_read_timeout 3600s` on the `/api/` location, which is exactly what a long-lived stream
needs.

### 5.2 DTOs

New file `kf.api/Models/Responses/MatchStateResponses.cs`. These are a flat projection of the
engine's snapshot — no engine types leak into the wire format, so both clients read a shape that
does not change when the engine's internals do.

```csharp
public record PositionDto(int X, int Y);

public record FighterStateDto(
    string Id,
    string Name,
    PositionDto Position,
    string Direction,          // North | South | East | West
    int HitPoints,
    int MaxHitPoints,
    bool IsAlive,
    bool IsShieldActive,
    string MainWeapon,
    string OffhandItem,
    IReadOnlyList<string> ActiveBonuses,
    int BufferedMovesCount);

public record BonusStateDto(
    Guid Id,
    string Type,
    PositionDto Position,
    int HitPoints,
    bool IsCollected,
    bool IsDestroyed);

public record MatchStateDto(
    string MatchId,
    string Status,              // NotStarted | InProgress | Finished
    string Winner,              // None | Fighter1 | Fighter2 | Draw
    int TurnNumber,
    PositionDto BoundsMin,
    PositionDto BoundsMax,
    FighterStateDto Fighter1,
    FighterStateDto Fighter2,
    IReadOnlyList<BonusStateDto> Bonuses);

public record MatchEventDto(
    string EventType,
    string Description,
    string? SubjectId,
    PositionDto? Position,
    int? Value);

public record MatchEventFrameDto(
    string MatchId,
    string Kind,                // "state" | "turn"
    int TurnNumber,
    IReadOnlyList<MatchEventDto> Events,
    MatchStateDto State);
```

`MatchEventDto` mirrors the engine's `GameEvent` one-to-one; `Description` is the engine's own
human-readable sentence and is what the event feed shows.

The mapper lives in `kf.api/Models/Mappers/MatchMapper.cs` — `GameSnapshot` → `MatchStateDto`,
`FighterSnapshot` → `FighterStateDto`, `BonusSnapshot` → `BonusStateDto`, `GameEvent` →
`MatchEventDto`. Enums are stringified, so the wire format stays readable and a new enum member
cannot break a client. The board bounds are projected as `BoundsMin` = `(MinX, MinY)` and
`BoundsMax` = `(MaxX, MaxY)`.

Both new frame types are registered in `AppJsonContext`, so the stream serializes through the
source-generated context and keeps the camelCase casing the rest of the API uses.

### 5.3 The broker

New file `kf.api/Infrastructure/Services/IMatchEventBroker.cs`, registered as a singleton.

```csharp
public interface IMatchEventBroker
{
    ValueTask PublishAsync(MatchEventFrameDto frame, CancellationToken cancellationToken = default);
    IAsyncEnumerable<MatchEventFrameDto> Subscribe(string matchId, CancellationToken cancellationToken);
}
```

The implementation holds `ConcurrentDictionary<string /*matchId*/, ConcurrentDictionary<Guid /*subscriber*/, Channel<MatchEventFrameDto>>>`
— one bounded channel (capacity 100, `DropOldest`, single reader) per subscriber, grouped by match
so a publish only touches the subscribers of that match. This is the same shape as
`NewcomerNotificationService`, with the extra grouping.

Publishing happens in `TurnService.ResolveTurns()`: for every `(gameId, turnResult)` it builds a
`kind="turn"` frame from `turnResult.Events` and `turnResult.StateAfterTurn` and publishes it.

### 5.4 The stream endpoint

`kf.api/Features/Matches/MatchStream.cs`, deriving from `StreamEndpoint<MatchEventFrameDto>`.

The order matters and is deliberate:

1. **Subscribe first.** The broker subscription is opened before the snapshot is read, so a turn
   that resolves in between is queued rather than lost.
2. **Then read the snapshot** from `IGameManager.GetGame(id).CreateSnapshot()` and yield it as the
   first frame (`kind="state"`, no events). A finished match still answers — the game stays in the
   manager after it ends.
3. **Then yield every published frame** (`kind="turn"`).

A client therefore always gets a board before it gets narration, and never sees a turn it missed.

An unknown match id answers `404` before the stream opens.

### 5.5 The state endpoint

`kf.api/Features/Matches/MatchStateGet.cs` — `GET api/match/{id}/state` returns the same
`MatchStateDto`, or 404 for an unknown id. It is the endpoint a script or a one-shot client command
uses; it needs no stream.

### 5.6 Errors and edge cases

| Case | Behaviour |
|---|---|
| `id` is not a GUID | 404 |
| No such match | 404 |
| Match finished | The stream stays open; the state frame reports `Status=Finished` and `Winner`. No further turn frames arrive. |
| Client disconnects mid-stream | The subscription is removed and its channel closed — the same `finally` the newcomer stream uses. |
| A subscriber is too slow | The channel drops its oldest frames (`DropOldest`). The next frame still carries a full snapshot, so the board stays correct. |
| The API restarts | Matches are in-memory and are lost. The stream ends with the process; clients fall back to polling and see a 404. |

## 6. Web UI

### 6.1 Routing

`react-router-dom` is added. The tabbed shell stays exactly as it is — `viewStore` still drives the
tabs — and `/match/:id` is a new route rendered beside it:

```tsx
<BrowserRouter>
    <Routes>
        <Route path="/match/:matchId" element={<MatchPage />} />
        <Route path="*" element={<ExistingShell />} />
    </Routes>
</BrowserRouter>
```

`MatchPage` renders its own minimal header (brand, the two fighter names, a "← Back to matches"
link) instead of the tab bar, because a match is a screen of its own. nginx already serves deep
links (`try_files $uri $uri/ /index.html`) and Vite's dev server has the SPA fallback, so no
server-side change is needed.

The "Current Matches" widget turns each row into a link to `/match/{id}`.

### 6.2 The board

`kf.web_ui/src/widgets/match/Board.tsx` renders the battlefield as a CSS grid of 20×20 cells.

- Cells **outside** the current bounds stay visible but dimmed. The shrinking battlefield is the
  point of the game, and a grid that shrinks with the bounds would hide it.
- A fighter is a token with a facing arrow (`↑ → ↓ ←`) and the fighter's colour.
- A bonus is a small glyph, dimmed when collected or destroyed.
- The grid is rendered from the latest frame's `State`; it is a pure function of that state.

`MatchHud.tsx` shows both fighters: name, an HP bar, the weapon, the shield state and the active
bonuses. `EventFeed.tsx` lists the recent events newest-first, each with its turn number and the
engine's own `Description`.

### 6.3 Data flow

`MatchPage` opens the stream once per match id:

```ts
const unsubscribe = createSSE<MatchEventFrameDto>(
    `${API_ORIGIN}/api/match/${matchId}/stream`,
    (frame) => setFrame(frame),
);
```

`API_ORIGIN` is required here for the same reason the newcomers widget needs it: the Vite dev
proxy buffers responses, so an `EventSource` on `/api/...` never receives frames in development.

If the stream errors, the page falls back to polling `matchApi.getState(matchId)` every 2 s — the
same degradation the newcomers panel already uses.

### 6.4 Files

| File | Change |
|---|---|
| `package.json`, `bun.lock` | `react-router-dom` added (`bun add`, Bun is the package manager) |
| `src/entities/match/model.ts` | New — the TS mirror of the DTOs |
| `src/entities/match/api.ts` | New — `getState(id)`, the stream URL |
| `src/entities/match/index.ts` | New — barrel |
| `src/pages/match/MatchPage.tsx` | New — the page |
| `src/widgets/match/Board.tsx` | New — the grid |
| `src/widgets/match/MatchHud.tsx` | New — the fighter cards |
| `src/widgets/match/EventFeed.tsx` | New — the event list |
| `src/widgets/match/index.ts` | New — barrel |
| `src/app/App.tsx` | Modified — the router |
| `src/widgets/current-matches/CurrentMatchesWidget.tsx` | Modified — link to `/match/{id}` |

## 7. Desktop client

### 7.1 Commands

| Command | Behaviour |
|---|---|
| `kf_client match <matchId>` | One-shot: fetch `api/match/{matchId}/state` and print the board, the two fighters and their hit points. Exits. |
| `kf_client watch <matchId>` | Subscribe to `api/match/{matchId}/stream`. Print each event as it arrives and redraw the board when the state changes. Ctrl-C exits. |
| `kf_client play <name> <secret>` | Log in (JWT **and** OTP seed), press *ready* (the 60-second wait returns the `matchId`), then enter the interactive REPL for that match. |

The REPL accepts the engine's own command grammar plus a few local ones:

| Input | Effect |
|---|---|
| `move` | Sends the `move` command over UDP |
| `hit_main` / `hit_off` | Sends the corresponding attack command |
| `turn left` / `turn right` | Sends the corresponding turn command |
| `state` | Redraws the board now |
| `events` | Prints the recent event log |
| `help` | Lists the commands |
| `quit` | Leaves the REPL |

Commands go out over the existing UDP path (`UdpCommandService`), unchanged. The board arrives over
the SSE stream, so the two never block each other.

### 7.2 Threads

The REPL runs three threads:

1. **The stream thread** — `cpr::Get` with a `cpr::WriteCallback` appending to a buffer; a parser
   splits `data: {json}` frames and updates a mutex-protected state holder.
2. **The stdin thread** — reads lines and pushes them onto a queue.
3. **The main thread** — waits on a condition variable for either a command or a state change, then
   acts: executes the command, or redraws the board.

`cpr::Get` blocks until the transfer ends, which is why it gets its own thread.

### 7.3 Files

| File | Change |
|---|---|
| `include/models/MatchState.h` | New — header-only DTOs with `from_json`, matching the client's model style |
| `include/http/SseClient.h`, `src/http/SseClient.cpp` | New — `cpr::WriteCallback` → frame parser |
| `include/game/BoardRenderer.h`, `src/game/BoardRenderer.cpp` | New — pure `MatchState → string` |
| `src/cli/CliApp.cpp`, `include/cli/CliApp.h` | Modified — the three commands and the REPL |
| `CMakeLists.txt` | Modified — the new sources and the two test targets |
| `tests/test_board.cpp` | New — the renderer |
| `tests/test_sse.cpp` | New — the frame parser |

The renderer and the parser are pure functions, so both are unit-testable without a server. Like
the existing `test_otp`, the new test executables are standalone and are **not** registered with
CTest — run them directly from `build/`.

## 8. Testing

### API (`kf.api.Tests`)

| Test | Asserts |
|---|---|
| `MatchState_ReturnsTheSnapshot` | The state endpoint returns the fighters, the bonuses, the bounds and the turn number of a running match |
| `MatchState_UnknownMatch_Returns404` | An unknown id is a 404, not an empty state |
| `MatchStream_FirstFrameIsTheState` | The first frame of the stream is `kind="state"` and carries the current snapshot |
| `MatchStream_PublishesATurnFrame` | A resolved turn arrives as a `kind="turn"` frame with the events and the state after the turn |
| `MatchEventBroker_DeliversOnlyToSubscribersOfThatMatch` | A subscriber of match A never sees match B's frames |
| `MatchEventBroker_DropsTheOldestFrameForASlowSubscriber` | A full channel drops the oldest frame instead of blocking the publisher |

### Web UI (Vitest)

| Test | Asserts |
|---|---|
| `Board` | A fighter is drawn at its position; a cell outside the bounds is dimmed; the facing arrow matches the direction |
| `MatchHud` | The HP bar reflects `HitPoints`/`MaxHitPoints` |
| `EventFeed` | The events are listed newest-first with their descriptions |
| `MatchPage` | The route parameter selects the match; the stream URL is built from it |

### Desktop client (standalone executables)

| Test | Asserts |
|---|---|
| `test_board` | The rendered board places the fighters, dims the out-of-bounds cells and shows the bounds and the turn number |
| `test_sse` | The parser splits `data: {...}\n\n` frames, ignores comments and blank lines, and rejects a malformed frame |

## 9. Out of scope

- **The game engine is not touched.** `kf.game/` and `kf.game.Tests/` stay as they are — the
  snapshot and the events already exist and are read-only here.
- **No replay or history.** The stream is live only; nothing is persisted.
- **No new authorization.** The two endpoints are anonymous. The client's UDP commands keep their
  TOTP authentication.
- **The existing match list endpoints are unchanged.** `GET api/match` still returns `MatchDto[]`.
- **The desktop client's one-shot commands are unchanged.** `create`, `avatar`, `login`, `ready`,
  `lobby` and `send-cmd` keep their current behaviour.

## 10. Risks

| Risk | Mitigation |
|---|---|
| The stream is a firehose — 2 frames per second per match, each carrying a snapshot | The snapshot is a few hundred bytes; the newcomer stream already runs at a similar rate. If it becomes a problem, the frame can carry only the changed fighter. |
| A subscriber that stops reading fills its channel | `DropOldest` — the publisher never blocks, and the newest frame always wins. |
| CPR's streaming support is awkward in C++ | `cpr::WriteCallback` is the documented way to read a chunked response; the frame parser is a pure function and is unit-tested. If it misbehaves, the client can poll `api/match/{id}/state` instead — the endpoint exists either way. |
| `react-router-dom` is a new dependency in a deliberately lean bundle | It is the standard React router and the alternative — owning history, params and the back button by hand — costs more than it saves. |
| A board drawn from a snapshot lags reality by up to one turn (500 ms) | Inherent to the turn-based engine: the board changes when the turn resolves. |
