# Multi-Challenger Match Start — Design Spec

**Date:** 2026-11-21
**Status:** Approved
**Feature:** The lobby starts matches the moment two or more challengers are ready, and every
challenger involved can find out which match they are in.

**Supersedes:** nothing. It extends the matchmaking feature specified in
`2026-11-07-lobby-match-start-design.md` (instant pairing, in-memory games) and closes the
edges that spec left open.

---

## 1. Problem

The pairing rule itself works: when a challenger becomes ready, `LobbyMatchService` reads the
ready set and starts one 1v1 game per pair. Three edges are missing.

1. **A challenger who is matched by someone else's request never hears about it.**
   With instant start, the third ready challenger waits; when a fourth readies, the pair
   (third + fourth) is created inside the *fourth* player's `POST /api/lobby` request. Only
   the requester receives a `matchId` — `LobbyJoinResponse` is per-request. The waiting
   challenger is told nothing, by anyone. `GET /api/lobby` carries no match information, so
   there is nowhere to look.

2. **A challenger already in a live match can press *ready* again** and be matched into a
   second, simultaneous match. `LobbyMatchService` reads the ready set without consulting
   `IGameManager`, and `GameManager.GetGameByChallenger` deliberately prefers the in-progress
   game — so the challenger's UDP commands then land in an arbitrary one of the two.

3. **`POST /api/lobby` trusts the request body.** The handler reads
   `request.ChallengerName` and flips that challenger's ready flag. Any authenticated caller
   can therefore ready somebody else — including a challenger who is waiting in the lobby,
   whose match they then steal. The JWT already carries the caller's name
   (`unique_name`, `AuthService.cs:33`) and the endpoint already requires it; the body is
   redundant and dangerous.

## 2. Decisions

Settled with the user before writing this spec.

| Decision | Choice | Rationale |
|---|---|---|
| Match shape | **Keep parallel 1v1 matches** | The engine is hardwired to two fighters (`Fighter1`/`Fighter2` throughout `kf.game/Engine/Game.cs`). A free-for-all would rewrite the engine, the snapshot and the wire format for no gameplay gain the design spec asks for. |
| Start trigger | **Instant — launch as soon as 2 are ready** | No delay, no lobby-size target. A player who is ready wants a fight now, not a countdown. |
| Match discovery | **`GET /api/lobby` gains `matchId` + `opponent` per player** | Both clients already poll the lobby (web UI every 3 s, desktop `lobby` command). One place, no new route, and the web UI needs no auth flow to read it. |
| Re-ready while fighting | **Reject with 409** | One live match per challenger. Silent rejection gives the player no feedback; allowing it makes UDP command routing ambiguous. |
| Authorization | **Caller identity comes from the JWT `unique_name` claim** | The name is already in the token — no database round trip. A body name that disagrees is rejected. |

## 3. Current state

### What exists

| Piece | Location | Note |
|---|---|---|
| Pairing rule | `kf.game/Management/Matchmaker.cs` | `IMatchmaker.PairUp` — pure function, sorts by `ReadySince` then id, pairs consecutive entries, leaves an odd candidate out. |
| Orchestrator | `kf.api/Infrastructure/Services/LobbyMatchService.cs` | Singleton, `SemaphoreSlim(1,1)` gate, reads the ready set, creates one game per pair, sets each pair unready. |
| Ready endpoint | `kf.api/Features/Lobby/LobbyJoin.cs` | `POST api/lobby`, `[Authorize]`, body `{ChallengerName, IsReady}` → `SetReady` → `TryStartMatchesAsync` → responds with `matchId`/`opponent` when the caller was matched. |
| Lobby read model | `kf.api/Features/Lobby/LobbyStatus.cs` | `GET api/lobby` (and the `GET api/lobby/status` alias) → `LobbyStatusResponse`. |
| Lobby DTOs | `kf.api/Models/Responses/LobbyResponses.cs` | `LobbyPlayerDto`, `LobbyStatusResponse`, `LobbyJoinRequest`, `LobbyJoinResponse`. |
| Lobby store | `kf.api/Infrastructure/Services/OtpSeedsProvider.cs` | In-memory, keyed by **challenger name**; `LoggedInUserSession.IsReady` / `ReadySince`. |
| Game registry | `kf.game/Management/GameManager.cs` | `ConcurrentDictionary` keyed by `Guid`; `GetGameByChallenger` prefers the in-progress game. |
| JWT claims | `kf.api/Infrastructure/Services/AuthService.cs:32-34` | `sub` = challenger id, `unique_name` = challenger name. |
| Claim-reading pattern | `kf.api/Features/Challenger/ChallengerAvatarUpload.cs:84-90` | `FindFirst(JwtRegisteredClaimNames.Sub)` with a `ClaimTypes` fallback. |
| DI wiring | `kf.api/Program.cs:27-29` | `IMatchmaker`, `IGameManager`, `ILobbyMatchService` are singletons. |
| Live games | `GET api/matches`, `GET api/matches/{id}` | Serve `IGameManager` games as `MatchDto`. |
| Turn clock | `kf.api/Infrastructure/Services/TurnService.cs` | Resolves a turn every 500 ms over every in-progress match. |
| UDP commands | `kf.api/Infrastructure/Services/CommandProcessor.cs` | Authenticates, then `IGameManager.EnqueueAction` — commands reach the live game. |
| Web UI | `kf.web_ui/src/entities/lobby/model.ts`, `kf.web_ui/src/widgets/lobby/LobbyWidget.tsx` | `LobbyPlayer` type + a polling widget. It **reads** the lobby only; it never POSTs to it. |
| Desktop client | `kf.client/src/cli/CliApp.cpp:356-382, 399-437` | `ready` command prints `Match started! id=… opponent=…`; `lobby` command prints `- Name [status]`. |

### What does not exist

- No match information in `LobbyPlayerDto` — a waiting challenger has nowhere to look.
- No check against a challenger's live match in the ready path.
- No use of the caller's identity in `LobbyJoin` — the body is trusted.

### Baseline

`dotnet build knights_fight.slnx` succeeds with 2 warnings; **28** `kf.game.Tests` and **225**
`kf.api.Tests` pass.

## 4. The policy

This is the behaviour the feature guarantees. It is already implemented; this spec pins it
down and closes the three edges above.

1. **Instant.** A match launches the moment the ready set reaches two. There is no delay, no
   lobby-size target and no timer.
2. **Batch.** Everyone ready *at that instant* is paired in one pass. N ready challengers
   yield `floor(N / 2)` matches; an odd challenger out stays ready and is picked up by the
   next challenger that readies.
3. **FIFO.** The ready set is ordered by `ReadySince` ascending, tie-broken by name ordinal.
   The same lobby always produces the same pairing.
4. **The pair leaves the queue.** Both challengers of a started match are set unready, so
   nobody is picked twice by the same pass.
5. **One live match per challenger.** A challenger with an in-progress game is not eligible
   for pairing.

| Ready challengers | Matches started | Still waiting |
|---|---|---|
| 0 | 0 | – |
| 1 | 0 | 1 |
| 2 | 1 | 0 |
| 3 | 1 | 1 (the newest) |
| 4 | 2 | 0 |
| 5 | 2 | 1 (the newest) |

## 5. Changes

### 5.1 `GET /api/lobby` — the match discovery field

`LobbyPlayerDto` gains two optional members:

```csharp
public record LobbyPlayerDto(
    string Name,
    bool IsReady,
    string Status,
    DateTime LastActive,
    DateTime? ReadySince,
    string? AvatarUrl = null,
    Guid? MatchId = null,      // new
    string? Opponent = null);   // new
```

`LobbyStatus` injects `IGameManager` and resolves, for every player, the challenger's live
game:

```csharp
var game = gameManager.GetGameByChallenger(u.Name);
if (game is not null && game.Status == GameStatus.InProgress)
{
    matchId = game.Id;
    opponent = string.Equals(game.Fighter1.Id, u.Name, StringComparison.OrdinalIgnoreCase)
        ? game.Fighter2.Name
        : game.Fighter1.Name;
}
```

The comparison is case-insensitive, matching `Game.HasChallenger` and
`GameManager`'s challenger index.

Only `InProgress` games are reported. A finished match is over: its challengers are free to
press *ready* again, and the lobby must not look like they are still fighting. `GetGameByChallenger`
prefers the in-progress game, so the extra status check is belt and braces.

The opponent is resolved by fighter id, which is the challenger name — the same key the
lobby store uses.

**Web UI** — `LobbyPlayer` gains `matchId?: string | null` and `opponent?: string | null`; the
widget renders `Alice ⚔ vs Bob` next to the ready badge for a matched player.

**Desktop client** — the `lobby` command prints `- Alice [ready] ⚔ match 3f2a… vs Bob` for a
matched player.

### 5.2 `POST /api/lobby` — reject re-ready while fighting

Before touching the ready set, the handler asks `IGameManager` whether the caller already
has an in-progress game. The guard applies only when the caller is pressing *ready*:

```csharp
if (request.IsReady)
{
    var live = gameManager.GetGameByChallenger(callerName);
    if (live is not null && live.Status == GameStatus.InProgress)
    {
        return Results.Conflict(new LobbyJoinResponse(
            false, $"You are already in match {live.Id}."));
    }
}
```

**409 Conflict**, because the request conflicts with the caller's current state. Pressing
*unready* while fighting stays allowed and is a no-op — the challenger was set unready when
the match started.

The same rule is enforced a second time inside `LobbyMatchService`: a candidate with an
in-progress game is skipped when the ready set is read. The endpoint check exists for the
message; the service check exists so the rule survives any other caller of the orchestrator.

### 5.3 `POST /api/lobby` — the caller is the JWT

The handler stops trusting the body:

| Situation | Result |
|---|---|
| The token carries a name | The caller is that challenger. |
| The token carries no name | **401 Unauthorized.** |
| Body `ChallengerName` is empty | Accepted — the caller's name is used. |
| Body `ChallengerName` equals the caller's name | Accepted. |
| Body `ChallengerName` is a different name | **403 Forbidden.** |

The claim is read with the existing pattern:

```csharp
var callerName = http.User.FindFirst(JwtRegisteredClaimNames.UniqueName)?.Value
                 ?? http.User.FindFirst(ClaimTypes.Name)?.Value;
```

The body field stays in `LobbyJoinRequest` so the existing client keeps compiling and the
contract stays readable; it becomes optional and must agree with the token.

The web UI is unaffected — it never POSTs to `/api/lobby`, it only reads the status.

### 5.4 `POST /api/lobby` — the waiting message

When the caller is ready but not matched, the response says so explicitly:

> `Challenger Carol is ready and waiting for an opponent.`

instead of the current `status updated to ready`. The client can then tell *queued* from
*matched* without parsing the wording of the matched case.

## 6. Data flow

Three challengers, instant start:

```
Carol  POST /api/lobby {isReady:true}  (JWT: Carol)
  └─▶ LobbyJoin
       ├─▶ caller = JWT unique_name                → "Carol"
       ├─▶ body name == caller                     → ok
       ├─▶ no live game for Carol                   → ok
       ├─▶ SetReady("Carol", true)                 → ReadySince = now
       ├─▶ TryStartMatchesAsync()  → 1 ready → no match
       └─▶ 200 {success:true, message:"Carol is ready and waiting for an opponent."}

Dave   POST /api/lobby {isReady:true}  (JWT: Dave)
  └─▶ LobbyJoin
       ├─▶ SetReady("Dave", true)
       ├─▶ TryStartMatchesAsync()  → ready = [Carol, Dave]
       │     ├─▶ PairUp → MatchPair(Carol, Dave)
       │     ├─▶ gameManager.CreateGame("Carol", "Dave")
       │     ├─▶ SetReady("Carol", false), SetReady("Dave", false)
       │     └─▶ outcome = { match 3f2a…, Carol vs Dave }
       └─▶ 200 {success:true, matchId:"3f2a…", opponent:"Carol"}

Carol  GET /api/lobby
  └─▶ players: [ {name:"Carol", isReady:false, matchId:"3f2a…", opponent:"Dave"}, … ]
```

Carol was matched inside Dave's request. She learns about it from the lobby, which both
clients already poll.

## 7. Concurrency

Unchanged. `LobbyMatchService` holds the whole read → pair → create → reset sequence behind a
`SemaphoreSlim(1, 1)`. Two challengers pressing *ready* in the same millisecond produce one
match: the first request creates it and resets the pair, the second re-reads the ready set,
finds fewer than two, and starts nothing.

The gate is in-process, which matches the rest of the store — the lobby and the game registry
are both single-instance in-memory stores. Multiple API instances would split the lobby and
the games; that is a known gap, not a new one.

## 8. Error handling

| Situation | Behaviour |
|---|---|
| No `Authorization` header | **401** — `[Authorize]` already rejects it. |
| Token without a name claim | **401 Unauthorized.** |
| Body name ≠ token name | **403 Forbidden.** The caller's ready flag is not touched. |
| Caller already in an in-progress match, pressing *ready* | **409 Conflict** with the match id. The ready set is not touched. |
| Caller already in an in-progress match, pressing *unready* | **200** — a harmless no-op. |
| Caller not logged in / session expired | **404** — unchanged from today. |
| Fewer than two ready challengers | **200**, no match, `matchId` stays `null`. |
| Odd number of ready challengers | The unpaired challenger stays **ready** and is picked up by the next trigger. |

No new 5xx paths are introduced.

## 9. Testing strategy

| Layer | Test | What it pins |
|---|---|---|
| `kf.api.Tests` | `EndpointContractTests` (extended) | `POST /api/lobby` → 401 without a token; 403 when the body name differs from the token; 200 with an empty body name; 409 when the caller is in a live match; `GET /api/lobby` exposes `matchId` + `opponent` for a matched player and leaves them `null` for an unmatched one. |
| `kf.api.Tests` | `LobbyMatchServiceTests` (extended) | 3 ready → 1 match + 1 still ready; 4 ready → 2 matches; a challenger with an in-progress game is skipped; concurrent calls still produce exactly one match per pair. |
| `kf.web_ui` | `LobbyWidget.test.tsx` (extended) | A matched player renders `Alice ⚔ vs Bob`. |
| `kf.client` | manual | `lobby` prints the match line; `ready` prints the waiting message. |

`kf.game.Tests` is **untouched** — the engine does not change.

Baseline to preserve: 28 engine tests, 225 API tests, web UI build + lint + vitest green.

## 10. Out of scope

- **N-player free-for-all** and tournament brackets — the engine stays 1v1.
- **Any start delay**, lobby-size target or countdown — the policy is instant.
- **Requeueing a challenger when their match ends** — the challenger presses *ready* again by
  hand.
- **Feeding wins/draws into the leaderboard** and persisting matches to Postgres.
- **A dedicated `GET /api/matches/mine` endpoint** — the lobby field covers both clients.
- **Multi-instance deployments** — the lobby and the game registry are in-process.

## 11. Known gaps left by this feature

- Matches live in memory only; an API restart loses them. The leaderboard is unaffected
  because it reads `Wins`/`Draws` from the database.
- `GET /api/lobby` is anonymous, so anybody can read the whole lobby, including who is
  fighting whom. Acceptable for the POC.
- The lobby store and the game registry are both in-process. More than one API instance would
  split the lobby from the games.
