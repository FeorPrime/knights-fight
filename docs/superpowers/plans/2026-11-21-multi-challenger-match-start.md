# Multi-Challenger Match Start — Implementation Plan

> **Status (2026-11-30): implemented.** The JWT caller, the `409 Conflict` guard and the live-match reporting in the lobby read model are live and covered by `EndpointContractTests`. The checkboxes below are unticked; this is the design record.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the lobby start matches the instant two or more challengers are ready, and let every challenger in a match — including one matched by somebody else's request — find out which match they are in.

**Architecture:** The pairing rule (`kf.game/Management/Matchmaker.cs`) and the orchestrator (`LobbyMatchService`) stay as they are; instant start already works. This plan closes three edges around them: the lobby read model reports each challenger's live match, `POST /api/lobby` identifies the caller from the JWT instead of the request body, and a challenger who is already fighting is refused a second match. The game engine is not touched.

**Tech Stack:** C# 12 / .NET 10 (ASP.NET Core 10 minimal API, xUnit), React 19 + Vite + Tailwind 4 + Vitest (Bun), C++23 / nlohmann-json (desktop client).

## Global Constraints

- **The game engine does not change.** `kf.game/` and `kf.game.Tests/` are not touched by any task. `kf.game.Tests` must stay at 28 passing tests.
- **API code style:** C# 12 / .NET 10, file-scoped namespaces, primary constructors, `Nullable` enabled, `ImplicitUsings` on.
- **Namespaces do not match folders and must not be "fixed":** the projects are `kf.api/` and `kf.api.Tests/`, the namespaces are `KnightFight.Api` and `KnightFight.Api.Tests`.
- **Every URL lives in `ApiMap`** — never inline a route string in an endpoint.
- **Binding attributes belong on the override.** `[FromBody]` / `[AsParameters]` sit on the handler that binds them.
- **Responses are camelCase** via the source-generated `AppJsonContext`. Request bodies bind with the default web JSON options (case-insensitive), so `{"challengerName": …}` and `{"ChallengerName": …}` both bind.
- **Web UI style:** TypeScript strict, 4-space indent, single quotes, Tailwind utility classes inline, `cn()` for conditional classes, tests next to the code as `*.test.ts`.
- **Never read, write or modify `.env`.** It holds `POSTGRES_PW`.
- **Never commit secrets.** `CryptoService.STATIC_KEY` is generated per process.
- **Commits** use conventional commit prefixes (`feat:` / `fix:` / `docs:` / `refactor:`). The branch is `feature/multi-challenger-match-start`, cut from `master`; never push to `master`.
- **Baseline to preserve:** `dotnet build knights_fight.slnx` succeeds; **28** `kf.game.Tests` and **225** `kf.api.Tests` pass; `bun run test`, `bun run lint` and `bun run build` in `kf.web_ui` are green.
- **The web UI never POSTs to `/api/lobby`** — it only reads the status. Do not add a write path to the web UI.

---

## File Structure

| File | Responsibility | Change |
|---|---|---|
| `kf.api/Models/Responses/LobbyResponses.cs` | The lobby request/response contracts | `LobbyPlayerDto` gains `MatchId` + `Opponent`; `LobbyJoinRequest.ChallengerName` becomes optional |
| `kf.api/Features/Lobby/LobbyStatus.cs` | `GET /api/lobby` | Resolve each challenger's live match and report it |
| `kf.api/Features/Lobby/LobbyJoin.cs` | `POST /api/lobby` | Authenticate the caller from the JWT; refuse a second match; say "waiting" when unmatched |
| `kf.api/Infrastructure/Services/LobbyMatchService.cs` | Turns the ready set into games | Never pair a challenger who is already fighting |
| `kf.api.Tests/EndpointContractTests.cs` | Live route + shape contract | Lobby match fields, 401/403/409, updated for the JWT-scoped caller |
| `kf.api.Tests/Infrastructure/Services/LobbyMatchServiceTests.cs` | Orchestrator behaviour | Skip a challenger who is already fighting |
| `kf.web_ui/src/entities/lobby/model.ts` | The client's view of a lobby player | `matchId` + `opponent` |
| `kf.web_ui/src/widgets/lobby/LobbyWidget.tsx` | The lobby panel | Render the fight |
| `kf.web_ui/src/widgets/lobby/LobbyWidget.test.tsx` | Widget tests | Assert the fight line |
| `kf.client/src/cli/CliApp.cpp` | Desktop CLI | Print the match and the waiting state |
| `readme.md`, `AGENTS.md` | The documented contract | Describe the new behaviour |

**No new files.** Every task modifies files that already exist, following the repo's flat, feature-folder layout.

---

### Task 1: The lobby reports each challenger's live match

A challenger who gets paired inside somebody else's request never receives a `matchId`, because `LobbyJoinResponse` only travels back to the requester. `GET /api/lobby` is the one place both clients already poll, so the live match goes there: every player gains `matchId` and `opponent`, and only for a game that is still `InProgress`.

**Files:**
- Modify: `kf.api/Models/Responses/LobbyResponses.cs` (`LobbyPlayerDto`)
- Modify: `kf.api/Features/Lobby/LobbyStatus.cs`
- Test: `kf.api.Tests/EndpointContractTests.cs`

**Interfaces:**
- Consumes: `IGameManager.GetGameByChallenger(string challengerId) → IGame?` (`kf.game/Management/GameManager.cs`), `IGame.Status`, `IGame.Id`, `IGame.Fighter1`, `IGame.Fighter2`.
- Produces: `LobbyPlayerDto.MatchId` (`Guid?`) and `LobbyPlayerDto.Opponent` (`string?`) — consumed by Task 4 (web UI), Task 5 (desktop client) and Task 6 (docs).

- [ ] **Step 1: Write the failing test**

Add to `kf.api.Tests/EndpointContractTests.cs`, right after `GetLobby_ReturnsOk`:

```csharp
    [Fact]
    public async Task Lobby_ReportsTheMatchIdAndOpponentForAMatchedPlayer()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await seedsProvider.ForceAdd("LobbyMatchA", "SEED-A");
        await seedsProvider.ForceAdd("LobbyMatchB", "SEED-B");
        await seedsProvider.ForceAdd("LobbyMatchC", "SEED-C");
        await seedsProvider.SetReady("LobbyMatchA", true);
        await seedsProvider.SetReady("LobbyMatchB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        var response = await _client.GetAsync("/api/lobby/status");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var content = await response.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        Assert.NotNull(content);

        // Both challengers of the match see it.
        var a = Assert.Single(content.Players, p => p.Name == "LobbyMatchA");
        Assert.Equal(match.Id, a.MatchId!.Value);
        Assert.Equal("LobbyMatchB", a.Opponent);

        var b = Assert.Single(content.Players, p => p.Name == "LobbyMatchB");
        Assert.Equal(match.Id, b.MatchId!.Value);
        Assert.Equal("LobbyMatchA", b.Opponent);

        // A challenger who is not fighting has no match.
        var c = Assert.Single(content.Players, p => p.Name == "LobbyMatchC");
        Assert.Null(c.MatchId);
        Assert.Null(c.Opponent);
    }
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~Lobby_ReportsTheMatchIdAndOpponentForAMatchedPlayer"
```

Expected: **FAIL** — compile error, `LobbyPlayerDto` has no `MatchId` / `Opponent`.

- [ ] **Step 3: Add the fields to the DTO**

In `kf.api/Models/Responses/LobbyResponses.cs`, replace the `LobbyPlayerDto` record with:

```csharp
public record LobbyPlayerDto(
    string Name,
    bool IsReady,
    string Status,
    DateTime LastActive,
    DateTime? ReadySince,
    string? AvatarUrl = null,
    Guid? MatchId = null,
    string? Opponent = null
);
```

Both new members are optional and come last, so every existing construction site keeps compiling.

- [ ] **Step 4: Report the live match from the lobby endpoint**

Replace `kf.api/Features/Lobby/LobbyStatus.cs` with:

```csharp
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Engine;
using KnightFight.Game.Management;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Features.Lobby;

public class LobbyStatus(
    IOtpSeedsProvider seedsProvider,
    IDbContextFactory<KfContext> factory,
    IGameManager gameManager) : GetEndpoint(ApiMap.Lobby.STATUS)
{
    public override void MapEndpoint(WebApplication app)
    {
        app.MapGet(UriPattern, Handler);
        app.MapGet(ApiMap.Lobby.JOIN, Handler); // alias GET /api/lobby
    }

    public override async Task<IResult> Handler()
    {
        var users = await seedsProvider.GetLobbyUsers();
        var names = users.Select(u => u.Name).ToList();

        await using var ctx = await factory.CreateDbContextAsync();
        var avatars = await ctx.Challengers
            .AsNoTracking()
            .Where(c => names.Contains(c.ChallengerName))
            .Select(c => new { c.Id, c.ChallengerName })
            .ToDictionaryAsync(c => c.ChallengerName, c => AvatarUrl.For(c.Id));

        var players = users.Select(u =>
        {
            // A finished match is over: its challengers are free to fight again, so the
            // lobby only reports a game that is still running.
            var game = gameManager.GetGameByChallenger(u.Name);
            var fighting = game is not null && game.Status == GameStatus.InProgress;

            return new LobbyPlayerDto(
                u.Name,
                u.IsReady,
                u.Status,
                u.LastActive,
                u.ReadySince,
                avatars.GetValueOrDefault(u.Name),
                fighting ? game!.Id : null,
                fighting ? OpponentOf(game!, u.Name) : null);
        }).ToList();

        var queue = players.Select(p => p.Name).ToList();
        var response = new LobbyStatusResponse(players.Count, queue, players);
        return Results.Ok(response);
    }

    /// <summary>
    /// The fighter id is the challenger name - the same key the lobby store uses.
    /// </summary>
    private static string OpponentOf(IGame game, string challengerName) =>
        string.Equals(game.Fighter1.Id, challengerName, StringComparison.OrdinalIgnoreCase)
            ? game.Fighter2.Name
            : game.Fighter1.Name;
}
```

- [ ] **Step 5: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~Lobby_ReportsTheMatchIdAndOpponentForAMatchedPlayer"
```

Expected: **PASS**.

- [ ] **Step 6: Run the whole API test suite**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo
```

Expected: **226 passed, 0 failed** (225 before + 1 new).

- [ ] **Step 7: Commit**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.api/Models/Responses/LobbyResponses.cs kf.api/Features/Lobby/LobbyStatus.cs kf.api.Tests/EndpointContractTests.cs
git commit -m "feat(api): report each challenger's live match in the lobby

A challenger paired inside somebody else's request never got the match
id. The lobby is the place both clients already poll, so the live match
id and opponent are reported there."
```

---

### Task 2: The caller is the JWT, not the request body

`POST /api/lobby` currently reads `request.ChallengerName` and flips that challenger's ready flag. Any authenticated caller can therefore ready somebody else — including a challenger waiting in the lobby, whose match they then steal. The JWT already carries the caller's name in the `unique_name` claim, so the body becomes optional and must agree with the token.

**Files:**
- Modify: `kf.api/Models/Responses/LobbyResponses.cs` (`LobbyJoinRequest`)
- Modify: `kf.api/Features/Lobby/LobbyJoin.cs`
- Test: `kf.api.Tests/EndpointContractTests.cs`

**Interfaces:**
- Consumes: `IAuthService.GenerateToken(ChallengerModel)` — its token carries `JwtRegisteredClaimNames.UniqueName` = the challenger name (`kf.api/Infrastructure/Services/AuthService.cs:33`). The default inbound claim mapping rewrites `unique_name` to `ClaimTypes.Name`, so **both** claim types are checked. The existing pattern to copy is `kf.api/Features/Challenger/ChallengerAvatarUpload.cs:84-90`.
- Produces: `LobbyJoinRequest.ChallengerName` becomes `string?` (optional) — consumed by Task 3.

**Why `LobbyJoin` changes its base class:** `PostEndpoint<TRequest>` declares
`abstract Task<IResult> Handler([FromBody]TRequest request)` — an override cannot add a
`HttpContext` parameter. `ChallengerAvatarUpload` already solved this by deriving from
`ApiMethod` and mapping the handler itself; `LobbyJoin` follows the same pattern.

- [ ] **Step 1: Write the failing test**

Add to `kf.api.Tests/EndpointContractTests.cs`:

```csharp
    [Fact]
    public async Task Lobby_RejectsABodyThatNamesAnotherChallenger()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await seedsProvider.ForceAdd("OwnerKnight", "SEED-OWNER");
        await seedsProvider.ForceAdd("VictimKnight", "SEED-VICTIM");

        var ownerToken = authService.GenerateToken(new ChallengerModel
        {
            Id = 301,
            ChallengerName = "OwnerKnight",
            Secret = "secret"
        });

        // The caller tries to ready somebody else.
        var response = await PostLobbyAsync(ownerToken, "VictimKnight", true);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        // The victim's ready flag was not touched.
        var lobby = await seedsProvider.GetLobbyUsers();
        var victim = Assert.Single(lobby, u => u.Name == "VictimKnight");
        Assert.False(victim.IsReady);
    }

    [Fact]
    public async Task Lobby_AcceptsAPostThatOmitsTheChallengerName()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await seedsProvider.ForceAdd("SilentKnight", "SEED-SILENT");

        var token = authService.GenerateToken(new ChallengerModel
        {
            Id = 302,
            ChallengerName = "SilentKnight",
            Secret = "secret"
        });

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/lobby")
        {
            Content = JsonContent.Create(new LobbyJoinRequest(null, true))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var lobby = await seedsProvider.GetLobbyUsers();
        var knight = Assert.Single(lobby, u => u.Name == "SilentKnight");
        Assert.True(knight.IsReady);
    }

    [Fact]
    public async Task Lobby_RejectsATokenThatDoesNotIdentifyAChallenger()
    {
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        // A token without a usable name claim - the caller cannot be identified.
        var token = authService.GenerateToken(new ChallengerModel
        {
            Id = 303,
            ChallengerName = "",
            Secret = "secret"
        });

        var response = await PostLobbyAsync(token, "Anyone", true);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
```

- [ ] **Step 2: Run the tests to verify they fail**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~Lobby_Rejects|FullyQualifiedName~Lobby_Accepts"
```

Expected: **FAIL** — `Lobby_RejectsABodyThatNamesAnotherChallenger` gets 200 instead of 403 (the victim's flag is flipped), `Lobby_AcceptsAPostThatOmitsTheChallengerName` fails to compile (`LobbyJoinRequest` takes a non-nullable `string`), and `Lobby_RejectsATokenThatDoesNotIdentifyAChallenger` gets 404 instead of 401.

- [ ] **Step 3: Make the request name optional**

In `kf.api/Models/Responses/LobbyResponses.cs`, replace the `LobbyJoinRequest` record with:

```csharp
public record LobbyJoinRequest(
    string? ChallengerName = null,
    bool IsReady = true
);
```

- [ ] **Step 4: Identify the caller from the token**

Replace `kf.api/Features/Lobby/LobbyJoin.cs` with:

```csharp
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace KnightFight.Api.Features.Lobby;

public class LobbyJoin(IOtpSeedsProvider seedsProvider, ILobbyMatchService matchService)
    : ApiMethod(ApiMap.Lobby.JOIN)
{
    public override void MapEndpoint(WebApplication app)
    {
        // RequireAuthorization is explicit as well as the attribute, so the requirement never
        // depends on metadata inference.
        app.MapPost(UriPattern, Handler).RequireAuthorization();
    }

    [Authorize]
    public async Task<IResult> Handler([FromBody] LobbyJoinRequest request, HttpContext http)
    {
        // The caller is the token, not the body. The default inbound claim mapping rewrites
        // "unique_name" to ClaimTypes.Name, so both spellings are tried.
        var callerName = http.User.FindFirst(JwtRegisteredClaimNames.UniqueName)?.Value
                         ?? http.User.FindFirst(ClaimTypes.Name)?.Value;

        if (string.IsNullOrWhiteSpace(callerName))
        {
            return Results.Json(
                new LobbyJoinResponse(false, "The access token does not identify a challenger."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        // The body may name the caller. It may never name somebody else.
        if (!string.IsNullOrWhiteSpace(request.ChallengerName)
            && !string.Equals(request.ChallengerName, callerName, StringComparison.OrdinalIgnoreCase))
        {
            return Results.Json(
                new LobbyJoinResponse(false, "The token does not match the requested challenger."),
                statusCode: StatusCodes.Status403Forbidden);
        }

        var result = await seedsProvider.SetReady(callerName, request.IsReady);
        if (result.IsError)
        {
            return Results.NotFound(new LobbyJoinResponse(false, $"Challenger '{callerName}' is not logged in or session expired."));
        }

        // Two ready challengers are enough to start a match.
        var outcome = await matchService.TryStartMatchesAsync();
        var myMatch = outcome.ForPlayer(callerName);

        if (myMatch is not null)
        {
            var opponent = outcome.OpponentFor(callerName);
            return Results.Ok(new LobbyJoinResponse(
                true,
                $"Match {myMatch.Id} started: {callerName} vs {opponent}.",
                myMatch.Id,
                opponent));
        }

        var status = request.IsReady ? "ready" : "unready";
        var response = request.IsReady
            ? new LobbyJoinResponse(true, $"Challenger {callerName} is ready and waiting for an opponent.")
            : new LobbyJoinResponse(true, $"Challenger {callerName} status updated to {status}.");
        return Results.Ok(response);
    }
}
```

Two details worth noticing:

- `SetReady` now receives `callerName`, never the body name.
- **The old `400 "ChallengerName is required."` check is gone on purpose.** An empty body name
  is now legal — the token identifies the caller — and the body may only repeat that name.
- `PostEndpoint<LobbyJoinRequest>` is replaced by `ApiMethod`, exactly like
  `ChallengerAvatarUpload`. `EncryptedPostEndpoint` still derives from `PostEndpoint` and is
  untouched, so the base class stays as it is.

- [ ] **Step 5: Run the new tests to verify they pass**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~Lobby_Rejects|FullyQualifiedName~Lobby_Accepts"
```

Expected: **PASS**.

- [ ] **Step 6: Fix the two existing contract tests that posted as another challenger**

Both existing tests posted a name that no longer matches the token, so they now fail. Update them to mint a token per challenger.

In `kf.api.Tests/EndpointContractTests.cs`, replace the body of `Lobby_LoggedInUserAppearsUnready_AndCanBeMarkedReadyViaPost` with:

```csharp
    [Fact]
    public async Task Lobby_LoggedInUserAppearsUnready_AndCanBeMarkedReadyViaPost()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();
        await seedsProvider.ForceAdd("LobbyKnight", "SEED123");

        var token = authService.GenerateToken(new ChallengerModel
        {
            Id = 42,
            ChallengerName = "LobbyKnight",
            Secret = "secret"
        });

        // 1. Get lobby: challenger appears with isReady = false / unready
        var response1 = await _client.GetAsync("/api/lobby/status");
        Assert.Equal(HttpStatusCode.OK, response1.StatusCode);

        var content1 = await response1.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        Assert.NotNull(content1);
        Assert.Contains(content1.Players, p => p.Name == "LobbyKnight" && !p.IsReady && p.Status == "unready");

        // 2. Unauthenticated POST /api/lobby returns 401 Unauthorized
        var joinReq = new LobbyJoinRequest("LobbyKnight", true);
        var unauthResponse = await _client.PostAsJsonAsync("/api/lobby", joinReq);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResponse.StatusCode);

        // 3. Authenticated POST /api/lobby marks challenger ready
        var authRequest = new HttpRequestMessage(HttpMethod.Post, "/api/lobby")
        {
            Content = JsonContent.Create(joinReq)
        };
        authRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var postResponse = await _client.SendAsync(authRequest);
        Assert.Equal(HttpStatusCode.OK, postResponse.StatusCode);

        // 4. Get lobby: challenger appears with isReady = true / ready
        var response2 = await _client.GetAsync("/api/lobby/status");
        Assert.Equal(HttpStatusCode.OK, response2.StatusCode);

        var content2 = await response2.Content.ReadFromJsonAsync<LobbyStatusResponse>(JsonOptions);
        Assert.NotNull(content2);
        Assert.Contains(content2.Players, p => p.Name == "LobbyKnight" && p.IsReady && p.Status == "ready");

        // 5. A challenger with no session returns 404 - the token must name that challenger.
        var strangerToken = authService.GenerateToken(new ChallengerModel
        {
            Id = 43,
            ChallengerName = "NonExistentKnight",
            Secret = "secret"
        });

        var badReq = new LobbyJoinRequest("NonExistentKnight", true);
        var badAuthRequest = new HttpRequestMessage(HttpMethod.Post, "/api/lobby")
        {
            Content = JsonContent.Create(badReq)
        };
        badAuthRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", strangerToken);
        var badPostResponse = await _client.SendAsync(badAuthRequest);
        Assert.Equal(HttpStatusCode.NotFound, badPostResponse.StatusCode);
    }
```

Then replace the body of `Lobby_TwoReadyChallengers_StartAMatchAndReportItsId` with:

```csharp
    [Fact]
    public async Task Lobby_TwoReadyChallengers_StartAMatchAndReportItsId()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await seedsProvider.ForceAdd("MatchKnightA", "SEED-A");
        await seedsProvider.ForceAdd("MatchKnightB", "SEED-B");

        var tokenA = authService.GenerateToken(new ChallengerModel
        {
            Id = 101,
            ChallengerName = "MatchKnightA",
            Secret = "secret"
        });

        var tokenB = authService.GenerateToken(new ChallengerModel
        {
            Id = 102,
            ChallengerName = "MatchKnightB",
            Secret = "secret"
        });

        // 1. The first challenger becomes ready - nobody to play against yet.
        var firstResponse = await PostLobbyAsync(tokenA, "MatchKnightA", true);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var firstBody = await firstResponse.Content.ReadFromJsonAsync<LobbyJoinResponse>(JsonOptions);
        Assert.NotNull(firstBody);
        Assert.True(firstBody.Success);
        Assert.Null(firstBody.MatchId);

        // 2. The second challenger becomes ready - a match starts.
        var secondResponse = await PostLobbyAsync(tokenB, "MatchKnightB", true);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        var secondBody = await secondResponse.Content.ReadFromJsonAsync<LobbyJoinResponse>(JsonOptions);
        Assert.NotNull(secondBody);
        Assert.True(secondBody.Success);
        Assert.NotNull(secondBody.MatchId);
        Assert.NotNull(secondBody.Opponent);
        Assert.Equal("MatchKnightA", secondBody.Opponent);
    }
```

- [ ] **Step 7: Run the whole API test suite**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo
```

Expected: **229 passed, 0 failed** (226 after Task 1 + 3 new; the two existing tests were
rewritten, not added).

- [ ] **Step 8: Commit**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.api/Models/Responses/LobbyResponses.cs kf.api/Features/Lobby/LobbyJoin.cs kf.api.Tests/EndpointContractTests.cs
git commit -m "feat(api): identify the lobby caller from the JWT

The ready endpoint trusted the challenger name in the request body, so
any authenticated caller could ready somebody else and take their
match. The name now comes from the token; the body may only repeat it."
```

---

### Task 3: A challenger who is already fighting cannot press ready again

Today a challenger in a live match can press *ready* and be paired into a second, simultaneous match. `GameManager.GetGameByChallenger` prefers the in-progress game, so the challenger's UDP commands then land in an arbitrary one of the two. Two changes: the endpoint refuses with **409**, and the orchestrator never pairs somebody who is already fighting.

**Files:**
- Modify: `kf.api/Features/Lobby/LobbyJoin.cs`
- Modify: `kf.api/Infrastructure/Services/LobbyMatchService.cs`
- Test: `kf.api.Tests/Infrastructure/Services/LobbyMatchServiceTests.cs`
- Test: `kf.api.Tests/EndpointContractTests.cs`

**Interfaces:**
- Consumes: `IGameManager.GetGameByChallenger(string challengerId) → IGame?`, `IGame.Status` — `GameStatus.InProgress`.
- Produces: `POST /api/lobby` returns **409 Conflict** with `LobbyJoinResponse(false, "You are already in match <id>.")` when the caller presses *ready* while fighting.

- [ ] **Step 1: Write the failing orchestrator test**

Add to `kf.api.Tests/Infrastructure/Services/LobbyMatchServiceTests.cs`:

```csharp
    [Fact]
    public async Task TryStartMatches_SkipsAChallengerWhoIsAlreadyFighting()
    {
        // Alice and Bob fight first.
        await Ready("Alice");
        await Ready("Bob");
        await _service.TryStartMatchesAsync();

        // Carol readies, then Alice readies again while still in the first match.
        await Ready("Carol");
        await Ready("Alice");

        var outcome = await _service.TryStartMatchesAsync();

        Assert.Empty(outcome.StartedMatches);
        Assert.Single(_games.GetAllGames());

        var lobby = await _seeds.GetLobbyUsers();
        Assert.Contains(lobby, u => u.Name == "Carol" && u.IsReady);
        Assert.Contains(lobby, u => u.Name == "Alice" && !u.IsReady);
    }
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~TryStartMatches_SkipsAChallengerWhoIsAlreadyFighting"
```

Expected: **FAIL** — a second match is started (Alice is paired with Carol).

- [ ] **Step 3: Never pair a challenger who is fighting**

In `kf.api/Infrastructure/Services/LobbyMatchService.cs`, replace the ready-set block with:

```csharp
            var lobby = await seedsProvider.GetLobbyUsers();

            // A challenger who is already fighting is not eligible for a new match, and their
            // ready flag is cleared so the queue only ever holds challengers who can start.
            var ready = new List<MatchCandidate>(lobby.Count);
            foreach (var user in lobby)
            {
                if (!user.IsReady)
                {
                    continue;
                }

                var candidate = new MatchCandidate(user.Name, user.Name, user.ReadySince ?? user.LastActive);

                if (gameManager.GetGameByChallenger(candidate.Id) is { Status: GameStatus.InProgress })
                {
                    await seedsProvider.SetReady(candidate.Id, false);
                    continue;
                }

                ready.Add(candidate);
            }

            if (ready.Count < 2)
            {
                return new MatchStartOutcome(Array.Empty<StartedMatch>());
            }
```

Add `using KnightFight.Game.Engine;` to the top of the file. `gameManager` is the primary
constructor parameter and is already in scope.

- [ ] **Step 4: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~TryStartMatches_SkipsAChallengerWhoIsAlreadyFighting"
```

Expected: **PASS**.

- [ ] **Step 5: Write the failing endpoint test**

Add to `kf.api.Tests/EndpointContractTests.cs`:

```csharp
    [Fact]
    public async Task Lobby_RefusesToReadyAChallengerWhoIsAlreadyFighting()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var authService = _factory.Services.GetRequiredService<IAuthService>();

        await seedsProvider.ForceAdd("BusyKnightA", "SEED-A");
        await seedsProvider.ForceAdd("BusyKnightB", "SEED-B");

        var tokenA = authService.GenerateToken(new ChallengerModel
        {
            Id = 401,
            ChallengerName = "BusyKnightA",
            Secret = "secret"
        });

        var tokenB = authService.GenerateToken(new ChallengerModel
        {
            Id = 402,
            ChallengerName = "BusyKnightB",
            Secret = "secret"
        });

        await PostLobbyAsync(tokenA, "BusyKnightA", true);
        var started = await PostLobbyAsync(tokenB, "BusyKnightB", true);
        Assert.Equal(HttpStatusCode.OK, started.StatusCode);

        // The first challenger is now in a match and must not be matched again.
        var conflict = await PostLobbyAsync(tokenA, "BusyKnightA", true);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var body = await conflict.Content.ReadFromJsonAsync<LobbyJoinResponse>(JsonOptions);
        Assert.NotNull(body);
        Assert.False(body.Success);
        Assert.Contains("already in match", body.Message);
    }
```

- [ ] **Step 6: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~Lobby_RefusesToReadyAChallengerWhoIsAlreadyFighting"
```

Expected: **FAIL** — the response is 200, not 409.

- [ ] **Step 7: Refuse the second match in the endpoint**

In `kf.api/Features/Lobby/LobbyJoin.cs`:

1. Add `using KnightFight.Game.Engine;` and `using KnightFight.Game.Management;`.
2. Change the constructor to take the game manager:

```csharp
public class LobbyJoin(
    IOtpSeedsProvider seedsProvider,
    ILobbyMatchService matchService,
    IGameManager gameManager)
    : ApiMethod(ApiMap.Lobby.JOIN)
```

3. Insert this block right after the 403 check and **before** `SetReady`:

```csharp
        // One live match per challenger. Pressing *unready* while fighting stays allowed.
        if (request.IsReady)
        {
            var live = gameManager.GetGameByChallenger(callerName);
            if (live is not null && live.Status == GameStatus.InProgress)
            {
                return Results.Json(
                    new LobbyJoinResponse(false, $"You are already in match {live.Id}."),
                    statusCode: StatusCodes.Status409Conflict);
            }
        }
```

- [ ] **Step 8: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~Lobby_RefusesToReadyAChallengerWhoIsAlreadyFighting"
```

Expected: **PASS**.

- [ ] **Step 9: Run the whole API test suite**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo
```

Expected: **231 passed, 0 failed** (229 after Task 2 + 2 new).

- [ ] **Step 10: Commit**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.api/Features/Lobby/LobbyJoin.cs kf.api/Infrastructure/Services/LobbyMatchService.cs kf.api.Tests/Infrastructure/Services/LobbyMatchServiceTests.cs kf.api.Tests/EndpointContractTests.cs
git commit -m "feat(api): refuse a second match for a fighting challenger

A challenger in a live match could press ready again and be paired
into a second, simultaneous match. The endpoint now answers 409 and
the orchestrator never pairs somebody who is already fighting."
```

---

### Task 4: The web UI shows who is fighting whom

The lobby panel is the browser's window into the lobby. Now that the API reports each
challenger's live match, the panel shows it.

**Files:**
- Modify: `kf.web_ui/src/entities/lobby/model.ts`
- Modify: `kf.web_ui/src/widgets/lobby/LobbyWidget.tsx`
- Test: `kf.web_ui/src/widgets/lobby/LobbyWidget.test.tsx`

**Interfaces:**
- Consumes: `LobbyPlayer.matchId` (`string | null`) and `LobbyPlayer.opponent` (`string | null`) — the camelCase form of `LobbyPlayerDto.MatchId` / `LobbyPlayerDto.Opponent` from Task 1.

- [ ] **Step 1: Write the failing test**

Add to `kf.web_ui/src/widgets/lobby/LobbyWidget.test.tsx`, inside the existing `describe` block:

```tsx
    it('renders the live match for a fighting player', async () => {
        const mockData: LobbyStatus = {
            waitingCount: 1,
            queue: ['Alice'],
            players: [
                {
                    name: 'Alice',
                    isReady: false,
                    status: 'unready',
                    lastActive: new Date().toISOString(),
                    readySince: null,
                    avatarUrl: null,
                    matchId: '3f2a1b4c-0000-0000-0000-000000000000',
                    opponent: 'Bob',
                },
            ],
        };

        getStatus.mockResolvedValue(mockData);
        const { container } = await renderWidget();

        await act(async () => {
            await vi.advanceTimersByTimeAsync(0);
        });

        expect(container.textContent).toContain('Alice');
        expect(container.textContent).toContain('Fighting Bob');
    });
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **FAIL** — `Fighting Bob` is not rendered (and `matchId`/`opponent` are not in the
`LobbyPlayer` type yet, so the test may also fail to type-check).

- [ ] **Step 3: Extend the client type**

In `kf.web_ui/src/entities/lobby/model.ts`, replace the `LobbyPlayer` type with:

```ts
export type LobbyPlayer = {
    name: string;
    isReady: boolean;
    status: 'ready' | 'unready' | string;
    lastActive: string;
    readySince: string | null;
    avatarUrl?: string | null;
    matchId?: string | null;
    opponent?: string | null;
};
```

- [ ] **Step 4: Render the fight**

In `kf.web_ui/src/widgets/lobby/LobbyWidget.tsx`, add this block inside `LobbyPlayerRow`,
directly after the `Ready since` paragraph:

```tsx
                    {player.matchId && player.opponent && (
                        <p className="text-xs text-slate-600">
                            ⚔ Fighting {player.opponent} · match {player.matchId.slice(0, 8)}
                        </p>
                    )}
```

The result reads:

```tsx
                <div className="min-w-0">
                    <p className="text-sm font-semibold text-slate-900 truncate">{player.name}</p>
                    <p className="text-xs text-slate-400">
                        Active: {new Date(player.lastActive).toLocaleTimeString()}
                    </p>
                    {player.isReady && player.readySince && (
                        <p className="text-xs text-emerald-600">
                            Ready since {new Date(player.readySince).toLocaleTimeString()}
                        </p>
                    )}
                    {player.matchId && player.opponent && (
                        <p className="text-xs text-slate-600">
                            ⚔ Fighting {player.opponent} · match {player.matchId.slice(0, 8)}
                        </p>
                    )}
                </div>
```

- [ ] **Step 5: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **PASS** — all widget tests green.

- [ ] **Step 6: Type-check and lint**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run lint
bun run build
```

Expected: both succeed. `bun run build` runs `tsc -b` first, so a type error fails the build.

- [ ] **Step 7: Commit**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.web_ui/src/entities/lobby/model.ts kf.web_ui/src/widgets/lobby/LobbyWidget.tsx kf.web_ui/src/widgets/lobby/LobbyWidget.test.tsx
git commit -m "feat(web): show the live match in the lobby widget

The API reports each challenger's match id and opponent, so the panel
can show who is fighting whom."
```

---

### Task 5: The desktop client prints the match and the waiting state

The desktop client is the only component that can press *ready*. It prints the match id when
the requester starts a match — but a challenger matched by somebody else's request never sees
it. The `lobby` command now shows the fight, and the `ready` command says when the caller is
waiting rather than matched.

**Files:**
- Modify: `kf.client/src/cli/CliApp.cpp`

**Interfaces:**
- Consumes: the `players[].matchId` / `players[].opponent` fields of `GET /api/lobby` (Task 1) and the `matchId` / `opponent` fields of the `POST /api/lobby` response (existing).

- [ ] **Step 1: Print the waiting state**

In `kf.client/src/cli/CliApp.cpp`, inside `executeReady`, replace the match-reporting block:

```cpp
                // A match may have started - the server answers with its id and the opponent.
                try {
                    auto body = nlohmann::json::parse(r.text);
                    if (body.contains("matchId") && !body["matchId"].is_null()) {
                        std::cout << std::format("   [⚔] Match started! id={} opponent={}\n",
                            body["matchId"].get<std::string>(),
                            body.value("opponent", std::string("unknown")));
                    } else if (isReady) {
                        // Ready, but no opponent yet - the match starts with the next challenger.
                        std::cout << "   [⏳] Ready - waiting for an opponent. Run 'lobby' to check for a match.\n";
                    }
                } catch (const nlohmann::json::exception&) {
                    // The response was not JSON - the raw text above already told the story.
                }
```

- [ ] **Step 2: Print the fight in the lobby listing**

In `kf.client/src/cli/CliApp.cpp`, inside `executeLobby`, replace the player loop:

```cpp
                    if (j.contains("players") && j["players"].is_array()) {
                        for (const auto& p : j["players"]) {
                            std::string pname = p.value("name", "unknown");
                            bool ready = p.value("isReady", false);
                            std::string status = p.value("status", ready ? "ready" : "unready");
                            std::cout << std::format("   - {} [{}]", pname, status);

                            // A challenger in a live match - the id and the opponent are
                            // reported for both players of the match.
                            std::string matchId;
                            std::string opponent;
                            if (p.contains("matchId") && p["matchId"].is_string()) {
                                matchId = p["matchId"].get<std::string>();
                            }
                            if (p.contains("opponent") && p["opponent"].is_string()) {
                                opponent = p["opponent"].get<std::string>();
                            }
                            if (!matchId.empty() && !opponent.empty()) {
                                std::cout << std::format(" ⚔ vs {} (match {})", opponent, matchId);
                            }
                            std::cout << "\n";
                        }
                    } else if (j.contains("queue") && j["queue"].is_array()) {
```

The `is_string()` guards matter: the API sends `null` for a challenger who is not fighting, and
`nlohmann::json::value()` throws on a null value.

- [ ] **Step 3: Build the client**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
cmake -S . -B build -DCMAKE_BUILD_TYPE=Release && cmake --build build -j
```

Expected: the build succeeds. If `vcpkg` dependencies are missing on this machine, note it and
skip to the manual verification in Step 5 — do not change the CMake setup to work around it.

- [ ] **Step 4: Verify the JSON handling with the API response shape**

Confirm the field names the client reads match the API exactly:

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
grep -n "MatchId\|Opponent" kf.api/Models/Responses/LobbyResponses.cs
```

Expected: `Guid? MatchId` and `string? Opponent` in `LobbyPlayerDto` — the API's camelCase
policy turns them into `matchId` and `opponent`, which is what the client reads.

- [ ] **Step 5: Manual end-to-end check**

With the API running on port 8080 and the Postgres container up:

```bash
# Terminal 1 - Alice becomes ready
./kf.client/build/kf_client ready Alice s3cret true

# Terminal 2 - Bob becomes ready; this starts the match
./kf.client/build/kf_client ready Bob s3cret true

# The lobby shows both challengers' fight
./kf.client/build/kf_client lobby
```

Expected: Bob's command prints `Match started! id=… opponent=Alice`, and `lobby` prints a line
`⚔ vs …` for both Alice and Bob.

- [ ] **Step 6: Commit**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.client/src/cli/CliApp.cpp
git commit -m "feat(client): show the live match and the waiting state

The ready command now says when the caller is waiting for an opponent,
and the lobby command lists who is fighting whom."
```

---

### Task 6: Document the match-start contract

`readme.md` is the design spec and `AGENTS.md` lists the implemented API contract. Both
describe the lobby, and both must agree with the code.

**Files:**
- Modify: `readme.md` (the *Matchmaking* section, the endpoint table, the leaderboard-adjacent API notes)
- Modify: `AGENTS.md` (the API contract table row for `POST api/lobby`)

**Interfaces:**
- Consumes: the behaviour shipped by Tasks 1–3.

- [ ] **Step 1: Update the matchmaking section**

In `readme.md`, replace the *Matchmaking* section with:

```markdown
### Matchmaking

- A challenger declares themselves ready with `POST api/lobby`. The caller is identified by
  the JWT — the `ChallengerName` in the body may only repeat it, never name somebody else.
- As soon as **two or more** challengers are ready, they are paired and a match starts.
  Four ready challengers start two matches at once.
- The challengers that have been ready the longest are paired first. An odd challenger out
  keeps waiting and is picked up by the next round.
- The pair is taken out of the ready queue as soon as the match starts.
- A challenger who is already in a live match cannot press *ready* again — the request is
  refused with `409 Conflict`.
- `GET api/lobby` reports the match id and the opponent of every challenger who is fighting,
  so a challenger who was paired by somebody else's request can still find their match.
- Matches live in memory on the API instance and are lost when it restarts.
```

- [ ] **Step 2: Update the endpoint table**

In `readme.md`, replace the lobby rows of the *Implemented endpoints* table with:

```markdown
| POST | `api/lobby` | Join the waiting list; returns the match id when a match starts | **Bearer JWT** |
| GET | `api/lobby` | Lobby status — waiting count, queue, and the live match of every fighter | none |
```

- [ ] **Step 3: Update the AGENTS.md contract table**

In `AGENTS.md`, replace the lobby row of the *API contract as implemented* table with:

```markdown
| POST | `api/lobby` | `ApiMap.Lobby.JOIN` | `[Authorize]` (Bearer JWT) — the caller is the JWT, not the body |
```

- [ ] **Step 4: Verify the documented endpoints still match the code**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
grep -n "Lobby" kf.api/Infrastructure/ApiMap.cs
```

Expected: `JOIN` and `STATUS` — the same two routes the docs describe. No new route was added
by this plan.

- [ ] **Step 5: Commit**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add readme.md AGENTS.md
git commit -m "docs: describe the multi-challenger match start rules"
```

---

## Final Verification

Run everything before declaring the work done:

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight

# 1. The whole solution builds
dotnet build knights_fight.slnx --nologo

# 2. The engine is untouched and still green
dotnet test kf.game.Tests --nologo

# 3. The API is green
dotnet test kf.api.Tests --nologo

# 4. The web UI is green
cd kf.web_ui && bun run test && bun run lint && bun run build
```

Expected: build succeeds (the two pre-existing warnings in `ChallengerCreate.cs` and
`CommandProcessor.cs` are not ours), **28** engine tests pass, **231** API tests pass, and the
web UI tests, lint and build are green.

Then, with the API and Postgres running, walk the manual scenario from Task 5 Step 5 once
more, including the case that motivated this work:

```bash
# Three challengers: the third one is paired by somebody else's request and must
# still be able to find the match.
./kf.client/build/kf_client ready Alice s3cret true
./kf.client/build/kf_client ready Bob s3cret true
./kf.client/build/kf_client ready Carol s3cret true
./kf.client/build/kf_client ready Dave s3cret true
./kf.client/build/kf_client lobby
```

Expected: two matches are listed, each of the four challengers shows `⚔ vs …`, and neither
Alice nor Bob is in a second match.
