# Match Renderer and Interactive Client Implementation Plan

> **Status (2026-11-30): implemented.** The state/history/stream endpoints, the web UI's `/match/{id}` page and the client's `match`, `watch` and `play` commands are live; the match history and result persistence landed on top later. The checkboxes below are unticked; this is the design record.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the live state of a match visible and playable — a board renderer in the web UI driven by an event stream, and a desktop client that can watch a match and play it from an interactive prompt.

**Architecture:** The API publishes every resolved turn to a broker; a per-match SSE endpoint streams the state and the turn events to both clients, and a one-shot state endpoint serves the clients that need a single read. The web UI renders the board from the stream on a dedicated `/match/{id}` page; the desktop client renders the same board as text and adds an interactive prompt that sends the engine's own command grammar over the existing UDP channel.

**Tech Stack:** C# 12 / .NET 10 (ASP.NET Core 10 minimal API, xUnit), React 19 + Vite 8 + Tailwind 4 + Zustand + React Query + react-router-dom (Bun, Vitest), C++23 / nlohmann-json / CPR (CMake).

**Spec:** `docs/superpowers/specs/2026-11-21-match-renderer-and-interactive-client-design.md`

## Global Constraints

- **The game engine does not change.** `kf.game/` and `kf.game.Tests/` are not touched by any task. `kf.game.Tests` must stay at **28** passing tests.
- **API code style:** C# 12 / .NET 10, file-scoped namespaces, primary constructors, `Nullable` enabled, `ImplicitUsings` on.
- **Namespaces do not match folders and must not be "fixed":** the projects are `kf.api/` and `kf.api.Tests/`, the namespaces are `KnightFight.Api` and `KnightFight.Api.Tests`.
- **Every URL lives in `ApiMap`** — never inline a route string in an endpoint.
- **Binding attributes belong on the override.** `[FromBody]` / `[AsParameters]` sit on the handler that binds them.
- **Responses are camelCase** via the source-generated `AppJsonContext`. Every new DTO is registered there.
- **The web UI needs no authorization** — it calls only anonymous endpoints. The two new endpoints are anonymous.
- **The web UI never POSTs to `/api/lobby`** and must not gain a write path.
- **Web UI style:** TypeScript strict, 4-space indent, single quotes, Tailwind utility classes inline, `cn()` for conditional classes, tests next to the code as `*.test.ts`.
- **Bun is the package manager and script runner** in `kf.web_ui`. `bun.lock` is the lockfile — do not touch the stale `package-lock.json`.
- **Client style:** the endpoint path defaults live in **two** places — `include/cfg/AppConfig.h` and the `CONFIG_KEYS` table in `src/cfg/ConfigLoader.cpp`. `ConfigLoader` rewrites every endpoint URL from its own table at startup, so **fix both or neither**.
- **The new endpoints are anonymous.** The client's UDP commands keep their TOTP authentication.
- **Never read, write or modify `.env`.** It holds `POSTGRES_PW`.
- **Never commit secrets.** `CryptoService.STATIC_KEY` is generated per process.
- **Baseline to preserve:** `dotnet build knights_fight.slnx` succeeds; **28** `kf.game.Tests` and **233** `kf.api.Tests` pass; `bun run test`, `bun run lint` and `bun run build` in `kf.web_ui` are green.
- **Commits are not part of this plan's execution.** The standing rule for this repository is *no commits without an explicit request from the user*. Every "Commit" step below is written out, but it is only executed when the user asks for it.

---

## File Structure

| File | Responsibility | Change |
|---|---|---|
| `kf.api/Models/Responses/MatchStateResponses.cs` | The wire format of a match state, an event and a stream frame | New |
| `kf.api/Models/Mappers/MatchMapper.cs` | Projects the engine's snapshot and events into the wire format | New |
| `kf.api/Infrastructure/Services/IMatchEventBroker.cs` | Publishes resolved turns to the subscribers of one match | New |
| `kf.api/Features/Matches/MatchStateGet.cs` | `GET api/match/{id}/state` | New |
| `kf.api/Features/Matches/MatchStream.cs` | `GET api/match/{id}/stream` (SSE) | New |
| `kf.api/Infrastructure/EndpointsMethods/StreamEndpoint.cs` | The shared SSE plumbing | Modified — `ReadEvents` receives the `HttpContext` |
| `kf.api/Features/Challenger/ChallengerStream.cs` | The newcomers stream | Modified — the new `ReadEvents` signature |
| `kf.api/Infrastructure/Services/TurnService.cs` | Resolves the turns and publishes them | Modified |
| `kf.api/Infrastructure/ApiMap.cs` | The URLs | Modified |
| `kf.api/Infrastructure/AppJsonContext.cs` | The source-generated JSON | Modified |
| `kf.api/Program.cs` | The DI registrations | Modified |
| `kf.api.Tests/Models/Mappers/MatchMapperTests.cs` | The mapper | New |
| `kf.api.Tests/Infrastructure/Services/MatchEventBrokerTests.cs` | The broker | New |
| `kf.api.Tests/EndpointContractTests.cs` | The live route contract | Modified |
| `kf.web_ui/src/entities/match/model.ts` | The client's view of a match | New |
| `kf.web_ui/src/entities/match/api.ts` | The state request and the stream URL | New |
| `kf.web_ui/src/entities/match/index.ts` | The barrel | New |
| `kf.web_ui/src/pages/match/MatchPage.tsx` | The `/match/:matchId` page | New |
| `kf.web_ui/src/widgets/match/Board.tsx` | The battlefield grid | New |
| `kf.web_ui/src/widgets/match/MatchHud.tsx` | The fighter cards | New |
| `kf.web_ui/src/widgets/match/EventFeed.tsx` | The event list | New |
| `kf.web_ui/src/widgets/match/index.ts` | The barrel | New |
| `kf.web_ui/src/app/App.tsx` | The router | Modified |
| `kf.web_ui/src/widgets/current-matches/CurrentMatchesWidget.tsx` | Links to the match page | Modified |
| `kf.client/include/models/MatchState.h` | The client's DTOs | New |
| `kf.client/include/game/BoardRenderer.h` | The text renderer | New |
| `kf.client/src/game/BoardRenderer.cpp` | The text renderer | New |
| `kf.client/include/http/SseFrameParser.h` | The SSE frame splitter | New |
| `kf.client/include/http/SseClient.h` | The SSE reader | New |
| `kf.client/src/http/SseClient.cpp` | The SSE reader | New |
| `kf.client/include/services/MatchService.h` | Fetches and parses a match state | New |
| `kf.client/src/services/MatchService.cpp` | Fetches and parses a match state | New |
| `kf.client/include/cfg/AppConfig.h` | The endpoint defaults | Modified |
| `kf.client/src/cfg/ConfigLoader.cpp` | The endpoint defaults | Modified |
| `kf.client/include/cli/CliApp.h` | The new commands | Modified |
| `kf.client/src/cli/CliApp.cpp` | The new commands and the REPL | Modified |
| `kf.client/CMakeLists.txt` | The new sources and test targets | Modified |
| `kf.client/tests/test_board.cpp` | The renderer | New |
| `kf.client/tests/test_sse.cpp` | The frame parser | New |
| `readme.md`, `AGENTS.md` | The documented contract | Modified |

---

# Phase 1 — The API foundation

### Task 1: The wire format of a match state and a stream frame

**Files:**
- Create: `kf.api/Models/Responses/MatchStateResponses.cs`
- Create: `kf.api/Models/Mappers/MatchMapper.cs`
- Test: `kf.api.Tests/Models/Mappers/MatchMapperTests.cs`

**Interfaces:**
- Consumes: `KnightFight.Game.Engine.GameSnapshot`, `FighterSnapshot`, `BonusSnapshot`, `GameEvent` (`kf.game/Engine/TurnResult.cs`), `KnightFight.Game.Common.Position`.
- Produces: `KnightFight.Api.Models.Responses.MatchStateDto`, `FighterStateDto`, `BonusStateDto`, `PositionDto`, `MatchEventDto`, `MatchEventFrameDto`, and `KnightFight.Api.Models.Mappers.MatchMapper.ToDto(...)` overloads. Tasks 3, 4 and 5 consume all of them.

- [ ] **Step 1: Write the failing mapper test**

Create `kf.api.Tests/Models/Mappers/MatchMapperTests.cs`:

```csharp
using KnightFight.Api.Models.Mappers;
using KnightFight.Game.Bonuses;
using KnightFight.Game.Common;
using KnightFight.Game.Engine;
using KnightFight.Game.Management;
using KnightFight.Game.Weapons;
using Xunit;

namespace KnightFight.Api.Tests.Models.Mappers;

public class MatchMapperTests
{
    [Fact]
    public void ToDto_MapsTheFightersTheBonusesAndTheBounds()
    {
        var games = new GameManager();

        // The engine draws the weapons and the bonus types at random when a game is
        // created, so the game is created with a fixed provider to keep the expectations
        // below stable.
        var game = games.CreateGame(
            "Alice",
            "Bob",
            "Alice",
            "Bob",
            config: null,
            randomProvider: new FixedRandomProvider(BonusType.Heart, BonusType.Horse));

        var dto = MatchMapper.ToDto(game.CreateSnapshot());

        Assert.Equal(game.Id.ToString(), dto.MatchId);
        Assert.Equal("InProgress", dto.Status);
        Assert.Equal("None", dto.Winner);
        Assert.Equal(0, dto.TurnNumber);

        // The board starts at 20x20.
        Assert.Equal(0, dto.BoundsMin.X);
        Assert.Equal(0, dto.BoundsMin.Y);
        Assert.Equal(19, dto.BoundsMax.X);
        Assert.Equal(19, dto.BoundsMax.Y);

        Assert.Equal("Alice", dto.Fighter1.Name);
        Assert.Equal(1, dto.Fighter1.Position.X);
        Assert.Equal(1, dto.Fighter1.Position.Y);
        Assert.Equal("East", dto.Fighter1.Direction);
        Assert.Equal(3, dto.Fighter1.HitPoints);
        Assert.Equal(3, dto.Fighter1.MaxHitPoints);
        Assert.True(dto.Fighter1.IsAlive);
        Assert.Equal("Sword", dto.Fighter1.MainWeapon);
        Assert.Equal("Shield", dto.Fighter1.OffhandItem);
        Assert.Empty(dto.Fighter1.ActiveBonuses);

        Assert.Equal("Bob", dto.Fighter2.Name);
        Assert.Equal(18, dto.Fighter2.Position.X);
        Assert.Equal(18, dto.Fighter2.Position.Y);
        Assert.Equal("West", dto.Fighter2.Direction);

        Assert.Equal(2, dto.Bonuses.Count);
        Assert.Contains(dto.Bonuses, b => b.Type == "Heart" && b.Position.X == 5 && b.Position.Y == 14);
        Assert.Contains(dto.Bonuses, b => b.Type == "Horse" && b.Position.X == 14 && b.Position.Y == 5);
    }

    [Fact]
    public void ToDto_MapsAGameEvent()
    {
        var events = new List<GameEvent>
        {
            new("Moved", "Alice moved to (2, 1)", "Alice", new Position(2, 1), 1),
            new("GameEnded", "Bob won the match!", null, null, null)
        };

        var dtos = events.Select(MatchMapper.ToDto).ToList();

        Assert.Equal(2, dtos.Count);
        Assert.Equal("Moved", dtos[0].EventType);
        Assert.Equal("Alice", dtos[0].SubjectId);
        Assert.Equal(2, dtos[0].Position!.X);
        Assert.Equal(1, dtos[0].Value);

        Assert.Equal("GameEnded", dtos[1].EventType);
        Assert.Null(dtos[1].SubjectId);
        Assert.Null(dtos[1].Position);
        Assert.Null(dtos[1].Value);
    }

    /// <summary>
    /// Hands out a fixed set of bonus types in the order the engine asks for them.
    /// </summary>
    private sealed class FixedRandomProvider(params BonusType[] bonusTypes) : IRandomProvider
    {
        private readonly Queue<BonusType> _bonusTypes = new(bonusTypes);

        public MainWeapon NextMainWeapon() => MainWeapon.Sword;

        public OffhandItem NextOffhandItem() => OffhandItem.Shield;

        public BonusType NextBonusType() => _bonusTypes.Dequeue();

        public int NextInt(int minValue, int maxValue) => minValue;
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchMapperTests"
```

Expected: **FAIL** — compile error, `MatchMapper` does not exist.

- [ ] **Step 3: Add the DTOs**

Create `kf.api/Models/Responses/MatchStateResponses.cs`:

```csharp
namespace KnightFight.Api.Models.Responses;

/// <summary>
/// A cell on the battlefield.
/// </summary>
public record PositionDto(int X, int Y);

/// <summary>
/// The state of one fighter.
/// </summary>
public record FighterStateDto(
    string Id,
    string Name,
    PositionDto Position,
    string Direction,
    int HitPoints,
    int MaxHitPoints,
    bool IsAlive,
    bool IsShieldActive,
    string MainWeapon,
    string OffhandItem,
    IReadOnlyList<string> ActiveBonuses,
    int BufferedMovesCount);

/// <summary>
/// The state of one bonus entity on the battlefield.
/// </summary>
public record BonusStateDto(
    Guid Id,
    string Type,
    PositionDto Position,
    int HitPoints,
    bool IsCollected,
    bool IsDestroyed);

/// <summary>
/// The whole state of a match at one point in time.
/// </summary>
public record MatchStateDto(
    string MatchId,
    string Status,
    string Winner,
    int TurnNumber,
    PositionDto BoundsMin,
    PositionDto BoundsMax,
    FighterStateDto Fighter1,
    FighterStateDto Fighter2,
    IReadOnlyList<BonusStateDto> Bonuses);

/// <summary>
/// One thing that happened during a turn.
/// </summary>
public record MatchEventDto(
    string EventType,
    string Description,
    string? SubjectId,
    PositionDto? Position,
    int? Value);

/// <summary>
/// One frame of the match stream: either the current state or a resolved turn.
/// </summary>
public record MatchEventFrameDto(
    string MatchId,
    string Kind,
    int TurnNumber,
    IReadOnlyList<MatchEventDto> Events,
    MatchStateDto State);
```

- [ ] **Step 4: Add the mapper**

Create `kf.api/Models/Mappers/MatchMapper.cs`:

```csharp
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Common;
using KnightFight.Game.Engine;

namespace KnightFight.Api.Models.Mappers;

/// <summary>
/// Projects the engine's snapshot and events into the wire format the clients read.
/// The engine types never reach the wire - a change inside the engine stays invisible
/// to the clients as long as this projection keeps its shape.
/// </summary>
public static class MatchMapper
{
    public static MatchStateDto ToDto(GameSnapshot snapshot) => new(
        snapshot.GameId.ToString(),
        snapshot.Status.ToString(),
        snapshot.Winner.ToString(),
        snapshot.TurnNumber,
        ToDto(snapshot.Bounds.MinX, snapshot.Bounds.MinY),
        ToDto(snapshot.Bounds.MaxX, snapshot.Bounds.MaxY),
        ToDto(snapshot.Fighter1),
        ToDto(snapshot.Fighter2),
        snapshot.Bonuses.Select(ToDto).ToList());

    public static FighterStateDto ToDto(FighterSnapshot fighter) => new(
        fighter.Id,
        fighter.Name,
        ToDto(fighter.Position),
        fighter.Direction.ToString(),
        fighter.HitPoints,
        fighter.MaxHitPoints,
        fighter.IsAlive,
        fighter.IsShieldActive,
        fighter.MainWeapon.ToString(),
        fighter.OffhandItem.ToString(),
        fighter.ActiveBonuses.Select(b => b.ToString()).ToList(),
        fighter.BufferedMovesCount);

    public static BonusStateDto ToDto(BonusSnapshot bonus) => new(
        bonus.Id,
        bonus.Type.ToString(),
        ToDto(bonus.Position),
        bonus.HitPoints,
        bonus.IsCollected,
        bonus.IsDestroyed);

    public static MatchEventDto ToDto(GameEvent gameEvent) => new(
        gameEvent.EventType,
        gameEvent.Description,
        gameEvent.SubjectId,
        gameEvent.Position is null ? null : ToDto(gameEvent.Position.Value),
        gameEvent.Value);

    public static PositionDto ToDto(Position position) => new(position.X, position.Y);

    private static PositionDto ToDto(int x, int y) => new(x, y);
}
```

- [ ] **Step 5: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchMapperTests"
```

Expected: **PASS**.

- [ ] **Step 6: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.api/Models/Responses/MatchStateResponses.cs kf.api/Models/Mappers/MatchMapper.cs kf.api.Tests/Models/Mappers/MatchMapperTests.cs
git commit -m "feat(api): add the wire format of a match state and its events"
```

---

### Task 2: The broker that publishes the resolved turns

**Files:**
- Create: `kf.api/Infrastructure/Services/IMatchEventBroker.cs`
- Test: `kf.api.Tests/Infrastructure/Services/MatchEventBrokerTests.cs`

**Interfaces:**
- Consumes: `MatchEventFrameDto` (Task 1).
- Produces: `KnightFight.Api.Infrastructure.Services.IMatchEventBroker` with `PublishAsync(MatchEventFrameDto, CancellationToken)` and `Subscribe(string matchId, CancellationToken) → IAsyncEnumerable<MatchEventFrameDto>`, plus the implementation `MatchEventBroker`. Tasks 4 and 5 consume both.

**Why `Subscribe` and not an `async` iterator method:** an `async IAsyncEnumerable` method does not run its body until the first `MoveNextAsync`, so the subscription would only be registered when the consumer starts iterating — a turn published in between would be lost. `Subscribe` is an ordinary method that registers the channel *before* it returns the enumerable.

- [ ] **Step 1: Write the failing broker test**

Create `kf.api.Tests/Infrastructure/Services/MatchEventBrokerTests.cs`:

```csharp
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using Xunit;

namespace KnightFight.Api.Tests.Infrastructure.Services;

public class MatchEventBrokerTests
{
    /// <summary>
    /// Every read is bounded: a broker that never delivers has to fail the test, not hang it.
    /// </summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    private static MatchEventFrameDto Frame(string matchId, int turn) => new(
        matchId,
        "turn",
        turn,
        Array.Empty<MatchEventDto>(),
        new MatchStateDto(
            matchId,
            "InProgress",
            "None",
            turn,
            new PositionDto(0, 0),
            new PositionDto(19, 19),
            null!,
            null!,
            Array.Empty<BonusStateDto>()));

    [Fact]
    public async Task Subscribe_DeliversOnlyTheFramesOfThatMatch()
    {
        var broker = new MatchEventBroker();
        var forA = broker.Subscribe("match-a", CancellationToken.None);
        var forB = broker.Subscribe("match-b", CancellationToken.None);

        await broker.PublishAsync(Frame("match-b", 1));
        await broker.PublishAsync(Frame("match-a", 2));

        await using var enumeratorA = forA.GetAsyncEnumerator();
        Assert.True(await enumeratorA.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        Assert.Equal("match-a", enumeratorA.Current.MatchId);
        Assert.Equal(2, enumeratorA.Current.TurnNumber);

        // The other subscriber gets its own match and nothing else.
        await using var enumeratorB = forB.GetAsyncEnumerator();
        Assert.True(await enumeratorB.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        Assert.Equal("match-b", enumeratorB.Current.MatchId);
        Assert.Equal(1, enumeratorB.Current.TurnNumber);
    }

    [Fact]
    public async Task Subscribe_DropsTheOldestFrameWhenTheSubscriberIsSlow()
    {
        var broker = new MatchEventBroker();
        var frames = broker.Subscribe("match-a", CancellationToken.None);

        // The channel holds 100 frames; the publisher never blocks.
        for (var turn = 0; turn < 150; turn++)
        {
            await broker.PublishAsync(Frame("match-a", turn));
        }

        // The first 50 frames were dropped - the newest ones survive.
        var received = new List<int>();
        await using var enumerator = frames.GetAsyncEnumerator();
        while (received.Count < 100 && await enumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout))
        {
            received.Add(enumerator.Current.TurnNumber);
        }

        Assert.Equal(100, received.Count);
        Assert.Equal(50, received[0]);
        Assert.Equal(149, received[^1]);
    }

    [Fact]
    public async Task PublishAsync_WithoutSubscribers_KeepsTheFrameForNobody()
    {
        var broker = new MatchEventBroker();

        // Nobody is listening yet, so this frame is dropped.
        await broker.PublishAsync(Frame("match-a", 1));

        var frames = broker.Subscribe("match-a", CancellationToken.None);
        await broker.PublishAsync(Frame("match-a", 2));

        await using var enumerator = frames.GetAsyncEnumerator();
        Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));

        // The frame published before the subscription is not delivered.
        Assert.Equal(2, enumerator.Current.TurnNumber);
    }

    [Fact]
    public async Task Subscribe_AfterTheEnumeratorIsDisposed_ReleasesTheSubscription()
    {
        var broker = new MatchEventBroker();
        var frames = broker.Subscribe("match-a", CancellationToken.None);
        await broker.PublishAsync(Frame("match-a", 1));

        await using (var enumerator = frames.GetAsyncEnumerator())
        {
            Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        }

        // The subscription and the group that held it are both gone.
        Assert.Equal(0, broker.ActiveSubscriberCount);
        Assert.Equal(0, broker.SubscriberGroupCount);
    }

    [Fact]
    public async Task Subscribe_WhenTheTokenIsCancelled_ReleasesTheSubscriptionThatWasNeverEnumerated()
    {
        var broker = new MatchEventBroker();
        using var cts = new CancellationTokenSource();

        // A client that disconnects before the first frame is read: the subscription
        // was registered, but its enumerable is never enumerated.
        broker.Subscribe("match-a", cts.Token);
        Assert.Equal(1, broker.ActiveSubscriberCount);

        await cts.CancelAsync();

        Assert.Equal(0, broker.ActiveSubscriberCount);
        Assert.Equal(0, broker.SubscriberGroupCount);
    }

    [Fact]
    public async Task Subscribe_TwoSubscribersOfTheSameMatch_KeepTheGroupUntilTheLastOneLeaves()
    {
        var broker = new MatchEventBroker();
        var first = broker.Subscribe("match-a", CancellationToken.None);
        var second = broker.Subscribe("match-a", CancellationToken.None);

        Assert.Equal(2, broker.ActiveSubscriberCount);
        Assert.Equal(1, broker.SubscriberGroupCount);

        await using (var enumerator = first.GetAsyncEnumerator())
        {
            await broker.PublishAsync(Frame("match-a", 1));
            Assert.True(await enumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        }

        // One subscriber left, so the group stays for the other one.
        Assert.Equal(1, broker.ActiveSubscriberCount);
        Assert.Equal(1, broker.SubscriberGroupCount);

        // The survivor keeps receiving the frames of the match, the ones it missed
        // while it was not reading included.
        await using var secondEnumerator = second.GetAsyncEnumerator();
        Assert.True(await secondEnumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        Assert.Equal(1, secondEnumerator.Current.TurnNumber);

        await broker.PublishAsync(Frame("match-a", 2));
        Assert.True(await secondEnumerator.MoveNextAsync().AsTask().WaitAsync(ReadTimeout));
        Assert.Equal(2, secondEnumerator.Current.TurnNumber);
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchEventBrokerTests"
```

Expected: **FAIL** — compile error, `MatchEventBroker` does not exist.

- [ ] **Step 3: Add the broker**

Create `kf.api/Infrastructure/Services/IMatchEventBroker.cs`:

```csharp
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using KnightFight.Api.Models.Responses;

namespace KnightFight.Api.Infrastructure.Services;

/// <summary>
/// Hands the resolved turns of a match to whoever is watching it.
/// </summary>
public interface IMatchEventBroker
{
    /// <summary>
    /// Publishes one resolved turn to the subscribers of that match.
    /// </summary>
    ValueTask PublishAsync(MatchEventFrameDto frame, CancellationToken cancellationToken = default);

    /// <summary>
    /// Subscribes to the turns of one match. The subscription is registered before this
    /// method returns, so a frame published right after it is not lost. It is released
    /// when the enumerable is disposed or when the given token is cancelled.
    /// </summary>
    IAsyncEnumerable<MatchEventFrameDto> Subscribe(string matchId, CancellationToken cancellationToken);
}

public sealed class MatchEventBroker : IMatchEventBroker
{
    private const int ChannelCapacity = 100;

    // One channel per subscriber, grouped by the match it belongs to: publishing a
    // frame only touches the subscribers of that one match.
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>>> _subscribers =
        new(StringComparer.OrdinalIgnoreCase);

    // Guards the lifetime of the per-match groups: a group is filled and dropped under
    // this lock, so a subscriber can never end up in a group that has already been
    // removed from the outer dictionary.
    private readonly object _groupsGate = new();

    public ValueTask PublishAsync(MatchEventFrameDto frame, CancellationToken cancellationToken = default)
    {
        if (_subscribers.TryGetValue(frame.MatchId, out var forMatch))
        {
            foreach (var channel in forMatch.Values)
            {
                // A slow subscriber must never hold up the turn clock.
                channel.Writer.TryWrite(frame);
            }
        }

        return ValueTask.CompletedTask;
    }

    public IAsyncEnumerable<MatchEventFrameDto> Subscribe(string matchId, CancellationToken cancellationToken)
    {
        var subscriberId = Guid.NewGuid();
        var channel = Channel.CreateBounded<MatchEventFrameDto>(new BoundedChannelOptions(ChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>> forMatch;
        lock (_groupsGate)
        {
            forMatch = _subscribers.GetOrAdd(
                matchId,
                _ => new ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>>());
            forMatch[subscriberId] = channel;
        }

        // The subscription is released when the caller cancels - even when the returned
        // enumerable is never enumerated, which is what a client that disconnects before
        // the first frame leaves behind.
        var registration = cancellationToken.Register(() => Release(matchId, forMatch, subscriberId, channel));

        return ReadAsync(matchId, forMatch, subscriberId, channel, registration, cancellationToken);
    }

    private async IAsyncEnumerable<MatchEventFrameDto> ReadAsync(
        string matchId,
        ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>> forMatch,
        Guid subscriberId,
        Channel<MatchEventFrameDto> channel,
        CancellationTokenRegistration registration,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            while (await channel.Reader.WaitToReadAsync(cancellationToken))
            {
                while (channel.Reader.TryRead(out var frame))
                {
                    yield return frame;
                }
            }
        }
        finally
        {
            registration.Dispose();
            Release(matchId, forMatch, subscriberId, channel);
        }
    }

    /// <summary>
    /// Drops the subscription and closes its channel. Safe to call more than once.
    /// </summary>
    private void Release(
        string matchId,
        ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>> forMatch,
        Guid subscriberId,
        Channel<MatchEventFrameDto> channel)
    {
        lock (_groupsGate)
        {
            forMatch.TryRemove(subscriberId, out _);

            if (forMatch.IsEmpty)
            {
                // The last subscriber of the match is gone, so the group goes too - an
                // empty group per match id would pile up for the life of the process.
                // Key and value together: a group that has already been replaced must
                // not be removed.
                ((ICollection<KeyValuePair<string, ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>>>>)_subscribers)
                    .Remove(new KeyValuePair<string, ConcurrentDictionary<Guid, Channel<MatchEventFrameDto>>>(matchId, forMatch));
            }
        }

        channel.Writer.TryComplete();
    }

    /// <summary>
    /// The number of live subscriptions. Used by the tests to prove that a released
    /// subscription is really gone.
    /// </summary>
    internal int ActiveSubscriberCount => _subscribers.Values.Sum(group => group.Count);

    /// <summary>
    /// The number of match groups that still hold subscribers. Used by the tests to
    /// prove that an empty group is dropped.
    /// </summary>
    internal int SubscriberGroupCount => _subscribers.Count;
}
```

- [ ] **Step 4: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchEventBrokerTests"
```

Expected: **PASS**.

- [ ] **Step 5: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.api/Infrastructure/Services/IMatchEventBroker.cs kf.api.Tests/Infrastructure/Services/MatchEventBrokerTests.cs
git commit -m "feat(api): add the broker that publishes the resolved turns"
```

---

### Task 3: `GET api/match/{id}/state`

**Files:**
- Modify: `kf.api/Infrastructure/ApiMap.cs`
- Create: `kf.api/Features/Matches/MatchStateGet.cs`
- Modify: `kf.api/Infrastructure/AppJsonContext.cs`
- Test: `kf.api.Tests/EndpointContractTests.cs`

**Interfaces:**
- Consumes: `MatchStateDto`, `MatchMapper` (Task 1); `IGameManager.GetGame(Guid)` and `IGame.CreateSnapshot()`.
- Produces: `ApiMap.Match.STATE` and the route `GET api/match/{id}/state`.

- [ ] **Step 1: Write the failing contract test**

Add to `kf.api.Tests/EndpointContractTests.cs`, right after `GetMatches_ListsTheStartedMatch`:

```csharp
    [Fact]
    public async Task MatchState_ReturnsTheSnapshotOfALiveMatch()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await seedsProvider.ForceAdd("StateKnightA", "SEED-A");
        await seedsProvider.ForceAdd("StateKnightB", "SEED-B");
        await seedsProvider.SetReady("StateKnightA", true);
        await seedsProvider.SetReady("StateKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        var response = await _client.GetAsync($"/api/match/{match.Id}/state");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var state = await response.Content.ReadFromJsonAsync<MatchStateDto>(JsonOptions);
        Assert.NotNull(state);
        Assert.Equal(match.Id.ToString(), state.MatchId);
        Assert.Equal("InProgress", state.Status);
        Assert.Equal("StateKnightA", state.Fighter1.Name);
        Assert.Equal("StateKnightB", state.Fighter2.Name);
        Assert.Equal(3, state.Fighter1.HitPoints);
        Assert.Equal(19, state.BoundsMax.X);
        Assert.Equal(2, state.Bonuses.Count);
    }

    [Fact]
    public async Task MatchState_UnknownMatch_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/match/11111111-2222-3333-4444-555555555555/state");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchState_"
```

Expected: **FAIL** — the route does not exist, the response is 404 for the live match too.

- [ ] **Step 3: Add the URL**

In `kf.api/Infrastructure/ApiMap.cs`, inside `public static class Match`:

```csharp
        public const string STATE = $"{API_ROOT}/match/{{id}}/state";
```

- [ ] **Step 4: Add the endpoint**

Create `kf.api/Features/Matches/MatchStateGet.cs`:

```csharp
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Models.Mappers;
using KnightFight.Game.Management;

namespace KnightFight.Api.Features.Matches;

/// <summary>
/// The current state of one match - the board, the two fighters and the bonuses.
/// </summary>
public class MatchStateGet(IGameManager gameManager) : ApiMethod(ApiMap.Match.STATE)
{
    public override void MapEndpoint(WebApplication app)
    {
        app.MapGet(UriPattern, GetState);
    }

    [Tags("Match")]
    [EndpointSummary("Get the state of a match")]
    [EndpointDescription("Provides the full board state of a match by its match ID")]
    private IResult GetState(string id)
    {
        if (!Guid.TryParse(id, out var matchId))
        {
            return Results.NotFound(new { message = $"Match {id} not found." });
        }

        var game = gameManager.GetGame(matchId);
        if (game is null)
        {
            return Results.NotFound(new { message = $"Match {id} not found." });
        }

        return Results.Ok(MatchMapper.ToDto(game.CreateSnapshot()));
    }
}
```

- [ ] **Step 5: Register the DTO in the JSON context**

In `kf.api/Infrastructure/AppJsonContext.cs`, add above the `[JsonSourceGenerationOptions(...)]` attribute:

```csharp
[JsonSerializable(typeof(MatchStateDto))]
[JsonSerializable(typeof(FighterStateDto))]
[JsonSerializable(typeof(BonusStateDto))]
[JsonSerializable(typeof(PositionDto))]
[JsonSerializable(typeof(MatchEventDto))]
[JsonSerializable(typeof(MatchEventFrameDto))]
```

- [ ] **Step 6: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchState_"
```

Expected: **PASS**.

- [ ] **Step 7: Run the whole API test suite**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo
```

Expected: **243 passed, 0 failed** (241 + 2 new).

- [ ] **Step 8: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.api/Infrastructure/ApiMap.cs kf.api/Features/Matches/MatchStateGet.cs kf.api/Infrastructure/AppJsonContext.cs kf.api.Tests/EndpointContractTests.cs
git commit -m "feat(api): expose the live state of a match"
```

---

### Task 4: `GET api/match/{id}/stream`

**Files:**
- Modify: `kf.api/Infrastructure/ApiMap.cs`
- Modify: `kf.api/Infrastructure/EndpointsMethods/StreamEndpoint.cs`
- Modify: `kf.api/Features/Challenger/ChallengerStream.cs`
- Create: `kf.api/Features/Matches/MatchStream.cs`
- Test: `kf.api.Tests/EndpointContractTests.cs`

**Interfaces:**
- Consumes: `MatchEventFrameDto`, `MatchMapper` (Task 1); `IMatchEventBroker.Subscribe` (Task 2); `IGameManager.GetGame(Guid)`.
- Produces: `ApiMap.Match.STREAM` and the route `GET api/match/{id}/stream`. It also changes the shared `StreamEndpoint<TEvent>.ReadEvents` to take the `HttpContext`.

**Why the base class changes:** the match id is a route parameter, and `ReadEvents` had no way to reach the request. The base class already holds the `HttpContext` — it passes it down instead of making the endpoint reach for an ambient accessor.

- [ ] **Step 1: Write the failing contract test**

Add to `kf.api.Tests/EndpointContractTests.cs`:

```csharp
    [Fact]
    public async Task MatchStream_FirstFrameIsTheState()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await seedsProvider.ForceAdd("StreamKnightA", "SEED-A");
        await seedsProvider.ForceAdd("StreamKnightB", "SEED-B");
        await seedsProvider.SetReady("StreamKnightA", true);
        await seedsProvider.SetReady("StreamKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/match/{match.Id}/stream");
        using var response = await _client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellation.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellation.Token));
        var frame = await ReadFrameAsync(reader, cancellation.Token);

        Assert.Equal("state", frame.Kind);
        Assert.Equal(match.Id.ToString(), frame.MatchId);
        Assert.Equal("StreamKnightA", frame.State.Fighter1.Name);
        Assert.Empty(frame.Events);
    }

    [Fact]
    public async Task MatchStream_UnknownMatch_ReturnsNotFound()
    {
        var response = await _client.GetAsync("/api/match/11111111-2222-3333-4444-555555555555/stream");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
```

And add the helper at the bottom of the test class, next to `PostLobbyAsync`:

```csharp
    /// <summary>
    /// Reads the next "data: {json}" frame of a Server-Sent Events response.
    /// </summary>
    private static async Task<MatchEventFrameDto> ReadFrameAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        while (true)
        {
            var line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
            {
                throw new InvalidOperationException("The event stream ended before a frame arrived.");
            }

            if (!line.StartsWith("data: ", StringComparison.Ordinal))
            {
                continue;
            }

            var json = line["data: ".Length..];
            return JsonSerializer.Deserialize<MatchEventFrameDto>(json, JsonOptions)
                   ?? throw new InvalidOperationException("The event frame was not a match frame.");
        }
    }
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchStream_"
```

Expected: **FAIL** — the route does not exist.

- [ ] **Step 3: Give `ReadEvents` the request context**

In `kf.api/Infrastructure/EndpointsMethods/StreamEndpoint.cs`, replace the abstract declaration:

```csharp
    /// <summary>
    /// Produces the events to stream. Implementations must honour the cancellation token.
    /// </summary>
    protected abstract IAsyncEnumerable<TEvent> ReadEvents(HttpContext context, CancellationToken cancellationToken);
```

and the call inside `Stream`:

```csharp
            await foreach (var evt in ReadEvents(context, cancellationToken))
```

In `kf.api/Features/Challenger/ChallengerStream.cs`, replace the `ReadEvents` override:

```csharp
    protected override IAsyncEnumerable<ChallengerNewcomerEvent> ReadEvents(HttpContext context, CancellationToken cancellationToken)
        => notificationService.SubscribeAsync(cancellationToken);
```

- [ ] **Step 4: Add the URL**

In `kf.api/Infrastructure/ApiMap.cs`, inside `public static class Match`:

```csharp
        public const string STREAM = $"{API_ROOT}/match/{{id}}/stream";
```

- [ ] **Step 5: Add the endpoint**

Create `kf.api/Features/Matches/MatchStream.cs`:

```csharp
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;

namespace KnightFight.Api.Features.Matches;

/// <summary>
/// Streams the state of one match and every turn it resolves.
/// </summary>
public class MatchStream(
    IGameManager gameManager,
    IMatchEventBroker broker) : StreamEndpoint<MatchEventFrameDto>(ApiMap.Match.STREAM)
{
    protected override JsonTypeInfo<MatchEventFrameDto> EventTypeInfo =>
        AppJsonContext.Default.MatchEventFrameDto;

    [Tags("Match")]
    [EndpointSummary("Stream the state and the turns of a match")]
    [EndpointDescription("Provides a Server-Sent Events stream of a match by its match ID")]
    public override async Task Stream(IHttpContextAccessor contextAccessor, CancellationToken cancellationToken)
    {
        var context = contextAccessor.HttpContext!;
        var rawId = context.Request.RouteValues["id"]?.ToString();

        if (!Guid.TryParse(rawId, out var matchId) || gameManager.GetGame(matchId) is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new { message = $"Match {rawId} not found." }, cancellationToken);
            return;
        }

        await base.Stream(contextAccessor, cancellationToken);
    }

    protected override async IAsyncEnumerable<MatchEventFrameDto> ReadEvents(
        HttpContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var rawId = context.Request.RouteValues["id"]?.ToString();
        if (!Guid.TryParse(rawId, out var matchId))
        {
            yield break;
        }

        var game = gameManager.GetGame(matchId);
        if (game is null)
        {
            yield break;
        }

        // Subscribe before the snapshot is read: a turn that resolves in between is
        // queued instead of lost.
        var frames = broker.Subscribe(matchId.ToString(), cancellationToken);

        var snapshot = MatchMapper.ToDto(game.CreateSnapshot());
        yield return new MatchEventFrameDto(
            matchId.ToString(),
            "state",
            snapshot.TurnNumber,
            Array.Empty<MatchEventDto>(),
            snapshot);

        await foreach (var frame in frames.WithCancellation(cancellationToken))
        {
            yield return frame;
        }
    }
}
```

- [ ] **Step 6: Register the broker**

The endpoint resolves `IMatchEventBroker`, so the broker has to be in the container
before the endpoint can be constructed. In `kf.api/Program.cs`, next to the other
singletons:

```csharp
builder.Services.AddSingleton<IMatchEventBroker, MatchEventBroker>();
```

- [ ] **Step 7: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchStream_"
```

Expected: **PASS**.

- [ ] **Step 8: Run the whole API test suite**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo
```

Expected: **245 passed, 0 failed** (243 + 2 new).

- [ ] **Step 9: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.api/Infrastructure/ApiMap.cs kf.api/Infrastructure/EndpointsMethods/StreamEndpoint.cs kf.api/Features/Challenger/ChallengerStream.cs kf.api/Features/Matches/MatchStream.cs kf.api/Program.cs kf.api.Tests/EndpointContractTests.cs
git commit -m "feat(api): stream the state and the turns of a match"
```

---

### Task 5: The turn service publishes every resolved turn

**Files:**
- Modify: `kf.api/Infrastructure/Services/TurnService.cs`
- Modify: `kf.api/Program.cs`
- Test: `kf.api.Tests/EndpointContractTests.cs`

**Interfaces:**
- Consumes: `IMatchEventBroker.PublishAsync` (Task 2), `MatchMapper` (Task 1).
- Produces: the live turn frames of the stream. The web UI and the desktop client depend on this task for anything but the first frame.

- [ ] **Step 1: Write the failing contract test**

Add to `kf.api.Tests/EndpointContractTests.cs`:

```csharp
    [Fact]
    public async Task MatchStream_PublishesTheResolvedTurns()
    {
        var seedsProvider = _factory.Services.GetRequiredService<IOtpSeedsProvider>();
        var matchService = _factory.Services.GetRequiredService<ILobbyMatchService>();

        await seedsProvider.ForceAdd("TurnKnightA", "SEED-A");
        await seedsProvider.ForceAdd("TurnKnightB", "SEED-B");
        await seedsProvider.SetReady("TurnKnightA", true);
        await seedsProvider.SetReady("TurnKnightB", true);

        var outcome = await matchService.TryStartMatchesAsync();
        var match = Assert.Single(outcome.StartedMatches);

        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/match/{match.Id}/stream");
        using var response = await _client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellation.Token);

        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellation.Token));

        // The first frame is the state, the next ones are the resolved turns.
        var state = await ReadFrameAsync(reader, cancellation.Token);
        Assert.Equal("state", state.Kind);

        MatchEventFrameDto? turn = null;
        for (var attempt = 0; attempt < 40 && turn is null; attempt++)
        {
            var frame = await ReadFrameAsync(reader, cancellation.Token);
            if (frame.Kind == "turn")
            {
                turn = frame;
            }
        }

        Assert.NotNull(turn);
        Assert.Equal(match.Id.ToString(), turn.MatchId);
        Assert.True(turn.TurnNumber > 0);
        Assert.NotEmpty(turn.Events);
    }
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchStream_PublishesTheResolvedTurns"
```

Expected: **FAIL** — the stream ends after the state frame, so the reader throws when the turn service publishes nothing.

- [ ] **Step 3: Publish the turns**

In `kf.api/Infrastructure/Services/TurnService.cs`:

Add the using:

```csharp
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
```

Add the broker to the constructor:

```csharp
public class TurnService : ITurnService
{
    private readonly IGameManager _gameManager;
    private readonly IMatchEventBroker _matchEvents;
    private readonly ILogger<TurnService> _logger;
```

and to the constructor parameters:

```csharp
    public TurnService(
        IGameManager gameManager,
        IMatchEventBroker matchEvents,
        ILogger<TurnService> logger,
        IConfiguration configuration)
    {
        _gameManager = gameManager;
        _matchEvents = matchEvents;
        _logger = logger;
```

Replace the turn loop:

```csharp
            while (!cancellationToken.IsCancellationRequested)
            {
                await ResolveTurnsAsync();
                await Task.Delay(_turnIntervalMs, cancellationToken);
            }
```

Replace `ResolveTurns` with:

```csharp
    private async Task ResolveTurnsAsync()
    {
        // The manager only ticks in-progress matches; finished ones keep their snapshot
        // so the match endpoints can still report the result.
        foreach (var (gameId, result) in _gameManager.TickAllActiveGames())
        {
            // The events of a resolved turn are the narration of the match - the stream
            // hands them to whoever is watching.
            await _matchEvents.PublishAsync(new MatchEventFrameDto(
                gameId.ToString(),
                "turn",
                result.TurnNumber,
                result.Events.Select(MatchMapper.ToDto).ToList(),
                MatchMapper.ToDto(result.StateAfterTurn)));

            _logger.LogDebug(
                "Match {GameId} turn {TurnNumber}: actions {Action1}/{Action2}, events {Events}, status {Status}",
                gameId,
                result.TurnNumber,
                result.Fighter1Action,
                result.Fighter2Action,
                result.Events.Count,
                result.StateAfterTurn.Status);
        }
    }
```

- [ ] **Step 4: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo --filter "FullyQualifiedName~MatchStream_PublishesTheResolvedTurns"
```

Expected: **PASS**.

- [ ] **Step 5: Run the whole API test suite**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
dotnet test kf.api.Tests --nologo
```

Expected: **246 passed, 0 failed** (245 + 1 new).

- [ ] **Step 6: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.api/Infrastructure/Services/TurnService.cs kf.api.Tests/EndpointContractTests.cs
git commit -m "feat(api): publish every resolved turn to the match stream"
```

---

# Phase 2 — The web UI renderer

### Task 6: The match entity and the `/match/:matchId` route

**Files:**
- Create: `kf.web_ui/src/entities/match/model.ts`
- Create: `kf.web_ui/src/entities/match/api.ts`
- Create: `kf.web_ui/src/entities/match/index.ts`
- Create: `kf.web_ui/src/pages/match/MatchPage.tsx`
- Modify: `kf.web_ui/src/app/App.tsx`
- Modify: `kf.web_ui/package.json`, `kf.web_ui/bun.lock`
- Test: `kf.web_ui/src/pages/match/MatchPage.test.tsx`

**Interfaces:**
- Consumes: `GET api/match/{id}/state` (Task 3).
- Produces: `matchApi.getState(matchId)`, `matchApi.streamUrl(matchId)`, the `MatchState`/`MatchEventFrame` types and the `/match/:matchId` route. Tasks 7–9 consume them.

- [ ] **Step 1: Add the router dependency**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun add react-router-dom
```

Expected: `package.json` gains `"react-router-dom"` and `bun.lock` is updated. **Do not** touch the stale `package-lock.json`.

- [ ] **Step 2: Write the failing page test**

Create `kf.web_ui/src/pages/match/MatchPage.test.tsx`:

```tsx
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { MatchState } from '@/entities/match';

const { getState } = vi.hoisted(() => ({
    getState: vi.fn(),
}));

vi.mock('@/entities/match', () => ({
    matchApi: { getState, streamUrl: (id: string) => `/api/match/${id}/stream` },
}));

import { MatchPage } from './MatchPage';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

async function renderPage(path: string) {
    const container = document.createElement('div');
    document.body.appendChild(container);

    const root = createRoot(container);
    const queryClient = new QueryClient({
        defaultOptions: { queries: { retry: false, gcTime: 0 } },
    });

    await act(async () => {
        root.render(
            <QueryClientProvider client={queryClient}>
                <MemoryRouter initialEntries={[path]}>
                    <Routes>
                        <Route path="/match/:matchId" element={<MatchPage />} />
                    </Routes>
                </MemoryRouter>
            </QueryClientProvider>,
        );
    });

    return { container, root };
}

function fighter(name: string) {
    return {
        id: name,
        name,
        position: { x: 1, y: 1 },
        direction: 'East',
        hitPoints: 3,
        maxHitPoints: 3,
        isAlive: true,
        isShieldActive: false,
        mainWeapon: 'Sword',
        offhandItem: 'Shield',
        activeBonuses: [],
        bufferedMovesCount: 0,
    };
}

function baseState(): MatchState {
    return {
        matchId: 'match-1',
        status: 'InProgress',
        winner: 'None',
        turnNumber: 7,
        boundsMin: { x: 0, y: 0 },
        boundsMax: { x: 19, y: 19 },
        fighter1: fighter('Alice'),
        fighter2: fighter('Bob'),
        bonuses: [],
    };
}

describe('MatchPage', () => {
    beforeEach(() => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        getState.mockReset();
    });

    afterEach(() => {
        document.body.innerHTML = '';
    });

    it('reads the match id from the route and shows the two fighters', async () => {
        getState.mockResolvedValue(baseState());

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            await Promise.resolve();
        });

        expect(getState).toHaveBeenCalledWith('match-1');
        expect(container.textContent).toContain('Alice');
        expect(container.textContent).toContain('Bob');
    });
});
```

- [ ] **Step 3: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **FAIL** — `MatchPage` does not exist.

- [ ] **Step 4: Add the entity**

Create `kf.web_ui/src/entities/match/model.ts`:

```ts
/**
 * The board is 20x20 and shrinks from every side - the renderer always draws the
 * full field and dims what is out of bounds.
 */
export const BOARD_SIZE = 20;

export type Position = {
    x: number;
    y: number;
};

export type FighterState = {
    id: string;
    name: string;
    position: Position;
    direction: string;
    hitPoints: number;
    maxHitPoints: number;
    isAlive: boolean;
    isShieldActive: boolean;
    mainWeapon: string;
    offhandItem: string;
    activeBonuses: string[];
    bufferedMovesCount: number;
};

export type BonusState = {
    id: string;
    type: string;
    position: Position;
    hitPoints: number;
    isCollected: boolean;
    isDestroyed: boolean;
};

export type MatchState = {
    matchId: string;
    status: string;
    winner: string;
    turnNumber: number;
    boundsMin: Position;
    boundsMax: Position;
    fighter1: FighterState;
    fighter2: FighterState;
    bonuses: BonusState[];
};

export type MatchEvent = {
    eventType: string;
    description: string;
    subjectId?: string | null;
    position?: Position | null;
    value?: number | null;
};

export type MatchEventFrame = {
    matchId: string;
    kind: 'state' | 'turn';
    turnNumber: number;
    events: MatchEvent[];
    state: MatchState;
};
```

Create `kf.web_ui/src/entities/match/api.ts`:

```ts
import { apiClient } from '@/shared/api/client';
import type { MatchState } from './model';

export const matchApi = {
    getState: (matchId: string) =>
        apiClient.get(`match/${matchId}/state`).json<MatchState>(),

    streamUrl: (matchId: string) => `/api/match/${matchId}/stream`,
};
```

Create `kf.web_ui/src/entities/match/index.ts`:

```ts
export * from './api';
export * from './model';
```

- [ ] **Step 5: Add the page**

Create `kf.web_ui/src/pages/match/MatchPage.tsx`:

```tsx
import { useQuery } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { matchApi } from '@/entities/match';

export function MatchPage() {
    const { matchId } = useParams<{ matchId: string }>();

    const { data, isLoading, isError } = useQuery({
        queryKey: ['match', matchId],
        queryFn: () => matchApi.getState(matchId ?? ''),
        enabled: Boolean(matchId),
        // The stream is the live source; this poll is the fallback that keeps the
        // board moving when the stream dies - the same pattern the newcomers panel uses.
        // It stops on a failed request and on a finished match, so a dead match id
        // does not turn into an endless loop of failing requests.
        refetchInterval: (query) =>
            query.state.status === 'error' || query.state.data?.status === 'Finished'
                ? false
                : 2_000,
    });

    if (isLoading) {
        return <p className="text-sm text-slate-500">Loading the match…</p>;
    }

    if (isError || !data) {
        return (
            <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-8">
                <p className="text-sm text-rose-600">This match could not be loaded.</p>
                <Link to="/" className="text-sm text-blue-700 underline">
                    Back to the dashboard
                </Link>
            </section>
        );
    }

    return (
        <main className="max-w-7xl mx-auto px-6 py-8">
            <header className="flex items-center justify-between gap-4 mb-6">
                <div>
                    <h1 className="text-xl font-semibold text-slate-900">
                        {data.fighter1.name} vs {data.fighter2.name}
                    </h1>
                    <p className="text-sm text-slate-500">
                        Turn {data.turnNumber} · {data.status}
                    </p>
                </div>
                <Link to="/" className="text-sm text-blue-700 underline">
                    ← Back to the dashboard
                </Link>
            </header>
        </main>
    );
}
```

- [ ] **Step 6: Wire the route**

Replace `kf.web_ui/src/app/App.tsx` with:

```tsx
import { BrowserRouter, Route, Routes } from 'react-router-dom';
import { Providers } from './providers';
import { AppHeader } from './AppHeader';
import { MainPage } from '@/pages/main/MainPage';
import { MatchPage } from '@/pages/match/MatchPage';
import { NewcomersWidget } from '@/widgets/newcomers';

export default function App() {
    return (
        <Providers>
            <BrowserRouter>
                <div className="min-h-screen bg-slate-50">
                    <Routes>
                        <Route path="/match/:matchId" element={<MatchPage />} />
                        <Route
                            path="*"
                            element={
                                <>
                                    <AppHeader />
                                    <MainPage />
                                    <NewcomersWidget />
                                </>
                            }
                        />
                    </Routes>
                </div>
            </BrowserRouter>
        </Providers>
    );
}
```

- [ ] **Step 7: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **PASS**.

- [ ] **Step 8: Type-check, lint and build**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run lint
bun run build
```

Expected: both succeed. `bun run build` runs `tsc -b` first, so a type error fails the build.

- [ ] **Step 9: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.web_ui/package.json kf.web_ui/bun.lock kf.web_ui/src/entities/match kf.web_ui/src/pages/match kf.web_ui/src/app/App.tsx
git commit -m "feat(web): add the match page and its route"
```

---

### Task 7: The board

**Files:**
- Create: `kf.web_ui/src/widgets/match/Board.tsx`
- Create: `kf.web_ui/src/widgets/match/index.ts`
- Test: `kf.web_ui/src/widgets/match/Board.test.tsx`

**Interfaces:**
- Consumes: `MatchState`, `BOARD_SIZE` (Task 6).
- Produces: `Board({ state }: { state: MatchState })` — a pure function of the state.

- [ ] **Step 1: Write the failing widget test**

Create `kf.web_ui/src/widgets/match/Board.test.tsx`:

```tsx
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it } from 'vitest';
import type { MatchState } from '@/entities/match';
import { Board } from './Board';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

async function renderBoard(state: MatchState) {
    const container = document.createElement('div');
    document.body.appendChild(container);

    const root = createRoot(container);

    await act(async () => {
        root.render(<Board state={state} />);
    });

    return container;
}

function fighter(name: string, x: number, y: number, direction = 'East') {
    return {
        id: name,
        name,
        position: { x, y },
        direction,
        hitPoints: 3,
        maxHitPoints: 3,
        isAlive: true,
        isShieldActive: false,
        mainWeapon: 'Sword',
        offhandItem: 'Shield',
        activeBonuses: [],
        bufferedMovesCount: 0,
    };
}

function state(overrides: Partial<MatchState> = {}): MatchState {
    return {
        matchId: 'match-1',
        status: 'InProgress',
        winner: 'None',
        turnNumber: 1,
        boundsMin: { x: 0, y: 0 },
        boundsMax: { x: 19, y: 19 },
        fighter1: fighter('Alice', 1, 1),
        fighter2: fighter('Bob', 18, 18, 'West'),
        bonuses: [],
        ...overrides,
    };
}

describe('Board', () => {
    afterEach(() => {
        document.body.innerHTML = '';
    });

    it('draws a cell for every square of the field', async () => {
        const container = await renderBoard(state());

        expect(container.querySelectorAll('[data-cell]')).toHaveLength(400);
    });

    it('places the fighters on their squares', async () => {
        const container = await renderBoard(state());

        const alice = container.querySelector('[data-cell="1,1"]');
        const bob = container.querySelector('[data-cell="18,18"]');

        expect(alice?.textContent).toContain('A');
        expect(bob?.textContent).toContain('B');
    });

    it('dims the squares outside the current bounds', async () => {
        const container = await renderBoard(
            state({ boundsMin: { x: 2, y: 2 }, boundsMax: { x: 17, y: 17 } }),
        );

        expect(container.querySelector('[data-cell="0,0"]')?.getAttribute('data-outside')).toBe('true');
        expect(container.querySelector('[data-cell="2,2"]')?.getAttribute('data-outside')).toBe('false');
    });
});
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **FAIL** — `Board` does not exist.

- [ ] **Step 3: Add the board**

Create `kf.web_ui/src/widgets/match/Board.tsx`:

```tsx
import { BOARD_SIZE, type BonusState, type FighterState, type MatchState } from '@/entities/match';
import { cn } from '@/shared/lib/cn';

type BoardProps = {
    state: MatchState;
};

/**
 * The battlefield: a 20x20 grid. The squares outside the current bounds stay
 * visible but dimmed - the shrinking field is the point of the game.
 */
export function Board({ state }: BoardProps) {
    const { boundsMin, boundsMax } = state;

    const isInside = (x: number, y: number) =>
        x >= boundsMin.x && x <= boundsMax.x && y >= boundsMin.y && y <= boundsMax.y;

    const fighters: { fighter: FighterState; label: string; tone: string }[] = [
        { fighter: state.fighter1, label: 'A', tone: 'bg-rose-600' },
        { fighter: state.fighter2, label: 'B', tone: 'bg-sky-600' },
    ];

    const bonuses = state.bonuses.filter((bonus) => !bonus.isCollected && !bonus.isDestroyed);

    return (
        <div className="inline-block rounded-lg border border-slate-200 bg-white p-3">
            <div
                className="grid gap-px"
                style={{ gridTemplateColumns: `repeat(${BOARD_SIZE}, minmax(0, 1fr))` }}
                role="grid"
                aria-label="Battlefield"
            >
                {Array.from({ length: BOARD_SIZE * BOARD_SIZE }, (_, index) => {
                    const x = index % BOARD_SIZE;
                    const y = Math.floor(index / BOARD_SIZE);
                    const inside = isInside(x, y);

                    const fighter = fighters.find((entry) => entry.fighter.position.x === x && entry.fighter.position.y === y);
                    const bonus = bonuses.find((entry) => entry.position.x === x && entry.position.y === y);

                    return (
                        <div
                            key={`${x},${y}`}
                            data-cell={`${x},${y}`}
                            data-outside={inside ? 'false' : 'true'}
                            className={cn(
                                'aspect-square w-5 flex items-center justify-center text-[10px] font-bold',
                                inside ? 'bg-slate-100 text-slate-700' : 'bg-slate-50/60 text-slate-300',
                            )}
                        >
                            {fighter ? (
                                <span
                                    className={cn(
                                        'flex h-4 w-4 items-center justify-center rounded-full text-white',
                                        fighter.tone,
                                    )}
                                >
                                    {fighter.label}
                                </span>
                            ) : bonus ? (
                                <span title={bonus.type}>{bonusGlyph(bonus)}</span>
                            ) : null}
                        </div>
                    );
                })}
            </div>
        </div>
    );
}

function bonusGlyph(bonus: BonusState): string {
    switch (bonus.type) {
        case 'Heart':
            return '♥';
        case 'Horse':
            return '♞';
        case 'Ring':
            return '○';
        case 'Reverse':
            return '↺';
        case 'Tp':
            return '⇄';
        case 'Bolt':
            return '⚡';
        case 'Storm':
            return '☁';
        default:
            return '•';
    }
}
```

Create `kf.web_ui/src/widgets/match/index.ts`:

```ts
export * from './Board';
```

- [ ] **Step 4: Run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **PASS**.

- [ ] **Step 5: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.web_ui/src/widgets/match
git commit -m "feat(web): draw the battlefield of a match"
```

---

### Task 8: The fighter cards and the event feed

**Files:**
- Create: `kf.web_ui/src/widgets/match/MatchHud.tsx`
- Create: `kf.web_ui/src/widgets/match/EventFeed.tsx`
- Modify: `kf.web_ui/src/widgets/match/index.ts`
- Modify: `kf.web_ui/src/pages/match/MatchPage.tsx`
- Test: `kf.web_ui/src/widgets/match/MatchHud.test.tsx`
- Test: `kf.web_ui/src/widgets/match/EventFeed.test.tsx`

**Interfaces:**
- Consumes: `MatchState`, `MatchEvent` (Task 6), `Board` (Task 7).
- Produces: `MatchHud({ state })`, `EventFeed({ events })`.

- [ ] **Step 1: Write the failing tests**

Create `kf.web_ui/src/widgets/match/MatchHud.test.tsx`:

```tsx
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it } from 'vitest';
import type { MatchState } from '@/entities/match';
import { MatchHud } from './MatchHud';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

async function renderHud(state: MatchState) {
    const container = document.createElement('div');
    document.body.appendChild(container);
    const root = createRoot(container);

    await act(async () => {
        root.render(<MatchHud state={state} />);
    });

    return container;
}

const state: MatchState = {
    matchId: 'match-1',
    status: 'InProgress',
    winner: 'None',
    turnNumber: 12,
    boundsMin: { x: 0, y: 0 },
    boundsMax: { x: 19, y: 19 },
    fighter1: {
        id: 'Alice',
        name: 'Alice',
        position: { x: 1, y: 1 },
        direction: 'East',
        hitPoints: 2,
        maxHitPoints: 3,
        isAlive: true,
        isShieldActive: false,
        mainWeapon: 'Sword',
        offhandItem: 'Shield',
        activeBonuses: ['Heart'],
        bufferedMovesCount: 1,
    },
    fighter2: {
        id: 'Bob',
        name: 'Bob',
        position: { x: 18, y: 18 },
        direction: 'West',
        hitPoints: 3,
        maxHitPoints: 3,
        isAlive: true,
        isShieldActive: true,
        mainWeapon: 'Spear',
        offhandItem: 'Hammer',
        activeBonuses: [],
        bufferedMovesCount: 0,
    },
    bonuses: [],
};

describe('MatchHud', () => {
    afterEach(() => {
        document.body.innerHTML = '';
    });

    it('shows both fighters with their hit points', async () => {
        const container = await renderHud(state);

        expect(container.textContent).toContain('Alice');
        expect(container.textContent).toContain('Bob');
        expect(container.textContent).toContain('2/3');
        expect(container.textContent).toContain('3/3');
    });

    it('shows the weapon and the active bonuses', async () => {
        const container = await renderHud(state);

        expect(container.textContent).toContain('Sword');
        expect(container.textContent).toContain('Spear');
        expect(container.textContent).toContain('Heart');
    });
});
```

Create `kf.web_ui/src/widgets/match/EventFeed.test.tsx`:

```tsx
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it } from 'vitest';
import type { MatchEvent } from '@/entities/match';
import { EventFeed } from './EventFeed';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

async function renderFeed(events: MatchEvent[]) {
    const container = document.createElement('div');
    document.body.appendChild(container);
    const root = createRoot(container);

    await act(async () => {
        root.render(<EventFeed events={events} />);
    });

    return container;
}

describe('EventFeed', () => {
    afterEach(() => {
        document.body.innerHTML = '';
    });

    it('lists the events with their description', async () => {
        const container = await renderFeed([
            { eventType: 'Moved', description: 'Alice moved to (2, 1)', subjectId: 'Alice', position: { x: 2, y: 1 }, value: 1 },
            { eventType: 'FighterDamaged', description: 'Bob took 1 damage from Alice', subjectId: 'Bob', position: null, value: 1 },
        ]);

        expect(container.textContent).toContain('Alice moved to (2, 1)');
        expect(container.textContent).toContain('Bob took 1 damage from Alice');
    });

    it('says so when nothing happened yet', async () => {
        const container = await renderFeed([]);

        expect(container.textContent).toContain('No events yet');
    });
});
```

- [ ] **Step 2: Run the tests to verify they fail**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **FAIL** — `MatchHud` and `EventFeed` do not exist.

- [ ] **Step 3: Add the fighter cards**

Create `kf.web_ui/src/widgets/match/MatchHud.tsx`:

```tsx
import type { FighterState, MatchState } from '@/entities/match';

type MatchHudProps = {
    state: MatchState;
};

export function MatchHud({ state }: MatchHudProps) {
    return (
        <div className="grid gap-4 sm:grid-cols-2">
            <FighterCard fighter={state.fighter1} tone="rose" />
            <FighterCard fighter={state.fighter2} tone="sky" />
        </div>
    );
}

function FighterCard({ fighter, tone }: { fighter: FighterState; tone: 'rose' | 'sky' }) {
    const percent = fighter.maxHitPoints > 0
        ? Math.round((fighter.hitPoints / fighter.maxHitPoints) * 100)
        : 0;

    return (
        <section className="rounded-xl border border-slate-200 bg-white p-4 shadow-sm">
            <div className="flex items-baseline justify-between gap-2">
                <h2 className="text-sm font-semibold text-slate-900">{fighter.name}</h2>
                <span className="text-xs tabular-nums text-slate-500">
                    {fighter.hitPoints}/{fighter.maxHitPoints}
                </span>
            </div>

            <div className="mt-2 h-2 w-full overflow-hidden rounded-full bg-slate-100">
                <div
                    className={tone === 'rose' ? 'h-full bg-rose-500' : 'h-full bg-sky-500'}
                    style={{ width: `${percent}%` }}
                />
            </div>

            <p className="mt-2 text-xs text-slate-500">
                {fighter.mainWeapon} · {fighter.offhandItem} · facing {fighter.direction}
                {fighter.isShieldActive ? ' · shield up' : ''}
            </p>

            {fighter.activeBonuses.length > 0 && (
                <p className="mt-1 text-xs text-emerald-600">
                    {fighter.activeBonuses.join(', ')}
                </p>
            )}
        </section>
    );
}
```

- [ ] **Step 4: Add the event feed**

Create `kf.web_ui/src/widgets/match/EventFeed.tsx`:

```tsx
import type { MatchEvent } from '@/entities/match';

type EventFeedProps = {
    events: MatchEvent[];
};

export function EventFeed({ events }: EventFeedProps) {
    return (
        <section className="rounded-xl border border-slate-200 bg-white p-4 shadow-sm">
            <h2 className="text-sm font-semibold text-slate-900">Events</h2>

            {events.length === 0 ? (
                <p className="mt-2 text-xs text-slate-500">No events yet.</p>
            ) : (
                <ul className="mt-2 space-y-1">
                    {events.map((event, index) => (
                        <li key={`${event.eventType}-${index}`} className="text-xs text-slate-600">
                            <span className="font-medium text-slate-800">{event.eventType}</span>
                            {' — '}
                            {event.description}
                        </li>
                    ))}
                </ul>
            )}
        </section>
    );
}
```

- [ ] **Step 5: Wire them into the page**

Replace `kf.web_ui/src/widgets/match/index.ts` with:

```ts
export * from './Board';
export * from './EventFeed';
export * from './MatchHud';
```

And in `kf.web_ui/src/pages/match/MatchPage.tsx`, replace the `return` block of the loaded state with:

```tsx
    return (
        <main className="max-w-7xl mx-auto px-6 py-8">
            <header className="flex items-center justify-between gap-4 mb-6">
                <div>
                    <h1 className="text-xl font-semibold text-slate-900">
                        {data.fighter1.name} vs {data.fighter2.name}
                    </h1>
                    <p className="text-sm text-slate-500">
                        Turn {data.turnNumber} · {data.status}
                    </p>
                </div>
                <Link to="/" className="text-sm text-blue-700 underline">
                    ← Back to the dashboard
                </Link>
            </header>

            <div className="grid gap-6 lg:grid-cols-[auto,1fr]">
                <Board state={data} />
                <div className="space-y-4">
                    <MatchHud state={data} />
                    <EventFeed events={[]} />
                </div>
            </div>
        </main>
    );
```

and add the imports:

```tsx
import { Board, EventFeed, MatchHud } from '@/widgets/match';
```

- [ ] **Step 6: Run the tests to verify they pass**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **PASS**.

- [ ] **Step 7: Type-check, lint and build**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run lint
bun run build
```

Expected: both succeed.

- [ ] **Step 8: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.web_ui/src/widgets/match kf.web_ui/src/pages/match/MatchPage.tsx
git commit -m "feat(web): show the fighters and the events of a match"
```

---

### Task 9: The live stream on the match page

**Files:**
- Modify: `kf.web_ui/src/pages/match/MatchPage.tsx`
- Modify: `kf.web_ui/src/widgets/current-matches/CurrentMatchesWidget.tsx`
- Test: `kf.web_ui/src/pages/match/MatchPage.test.tsx`

**Interfaces:**
- Consumes: `GET api/match/{id}/stream` (Task 4), `matchApi.streamUrl` (Task 6).
- Produces: the live board and the live event feed.

- [ ] **Step 1: Extend the failing page test**

In `kf.web_ui/src/pages/match/MatchPage.test.tsx`, **replace** the hoisted mock block with one
that covers the stream as well:

```tsx
const { getState, createSSE } = vi.hoisted(() => ({
    getState: vi.fn(),
    createSSE: vi.fn(),
}));

vi.mock('@/entities/match', () => ({
    // The page renders the real Board, and the Board needs the board size at runtime.
    // Without it the mocked module hands back `undefined` and the grid renders empty.
    BOARD_SIZE: 20,
    matchApi: { getState, streamUrl: (id: string) => `/api/match/${id}/stream` },
}));

vi.mock('@/shared/lib/sse', () => ({
    createSSE: (...args: unknown[]) => createSSE(...args),
}));
```

The `baseState()` and `fighter()` helpers of Task 6 stay as they are. Add this test inside the
existing `describe` block:

```tsx
    it('renders the frame the stream delivers', async () => {
        getState.mockResolvedValue(baseState());

        const frame = {
            matchId: 'match-1',
            kind: 'turn',
            turnNumber: 42,
            events: [
                {
                    eventType: 'Moved',
                    description: 'Alice moved to (2, 1)',
                    subjectId: 'Alice',
                    position: { x: 2, y: 1 },
                    value: 1,
                },
            ],
            state: { ...baseState(), turnNumber: 42 },
        };

        let deliver: ((data: unknown) => void) | undefined;
        createSSE.mockImplementation((_url: string, onMessage: (data: unknown) => void) => {
            deliver = onMessage;
            return () => undefined;
        });

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            deliver?.(frame);
        });

        expect(container.textContent).toContain('Alice moved to (2, 1)');
        expect(container.textContent).toContain('42');

        // The stream URL is built from the route parameter.
        expect(createSSE).toHaveBeenCalledWith(
            expect.stringContaining('/api/match/match-1/stream'),
            expect.any(Function),
        );
    });
```

- [ ] **Step 2: Run the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **FAIL** — the page does not subscribe to the stream yet.

- [ ] **Step 3: Subscribe to the stream**

Replace `kf.web_ui/src/pages/match/MatchPage.tsx` with:

```tsx
import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { matchApi, type MatchEventFrame, type MatchState } from '@/entities/match';
import { API_ORIGIN } from '@/shared/api/client';
import { createSSE } from '@/shared/lib/sse';
import { Board, EventFeed, MatchHud, type MatchFeedEntry } from '@/widgets/match';

/**
 * How many events the feed keeps. The list grows for the whole match, so it needs
 * a ceiling.
 */
const MATCH_FEED_LIMIT = 100;

export function MatchPage() {
    const { matchId } = useParams<{ matchId: string }>();

    const { data, isLoading, isError } = useQuery({
        queryKey: ['match', matchId],
        queryFn: () => matchApi.getState(matchId ?? ''),
        enabled: Boolean(matchId),
        // The stream is the live source; this poll is the fallback that keeps the
        // board moving when the stream dies - the same pattern the newcomers panel uses.
        // It stops on a failed request and on a finished match, so a dead match id
        // does not turn into an endless loop of failing requests.
        refetchInterval: (query) =>
            query.state.status === 'error' || query.state.data?.status === 'Finished'
                ? false
                : 2_000,
    });

    // The live frame and the feed both belong to one match. Tagging them with the
    // match id lets a route change drop the old match's data during render, instead
    // of through a state reset inside the effect (which oxlint rightly flags).
    const [live, setLive] = useState<{ matchId: string; frame: MatchEventFrame | null }>({
        matchId: '',
        frame: null,
    });
    // The feed keeps the events of every turn, newest first. A turn resolves every
    // 500 ms, so a feed that only held the latest turn would be unreadable.
    const [feed, setFeed] = useState<{ matchId: string; entries: MatchFeedEntry[] }>({
        matchId: '',
        entries: [],
    });

    const frame = live.matchId === matchId ? live.frame : null;
    const events = feed.matchId === matchId ? feed.entries : [];

    useEffect(() => {
        if (!matchId) return;

        // The dev proxy buffers the response, so the stream goes straight to the API.
        const unsubscribe = createSSE<MatchEventFrame>(
            `${API_ORIGIN}${matchApi.streamUrl(matchId)}`,
            (next) => {
                setLive({ matchId, frame: next });
                setFeed((previous) => ({
                    matchId,
                    entries: [
                        ...next.events
                            .map((event, index) => ({
                                id: `${next.turnNumber}-${index}`,
                                turnNumber: next.turnNumber,
                                event,
                            }))
                            .reverse(),
                        ...(previous.matchId === matchId ? previous.entries : []),
                    ].slice(0, MATCH_FEED_LIMIT),
                }));
            },
        );

        return unsubscribe;
    }, [matchId]);

    // The stream is the live source and the poll is the fallback. The newer snapshot
    // wins, so a stream that stops delivering hands the board back to the poll
    // instead of freezing it on the last frame.
    const state: MatchState | undefined = newerState(frame?.state, data);

    if (isLoading && !state) {
        return <p className="text-sm text-slate-500">Loading the match…</p>;
    }

    if (isError || !state) {
        return (
            <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-8">
                <p className="text-sm text-rose-600">This match could not be loaded.</p>
                <Link to="/" className="text-sm text-blue-700 underline">
                    Back to the dashboard
                </Link>
            </section>
        );
    }

    return (
        <main className="max-w-7xl mx-auto px-6 py-8">
            <header className="flex items-center justify-between gap-4 mb-6">
                <div>
                    <h1 className="text-xl font-semibold text-slate-900">
                        {state.fighter1.name} vs {state.fighter2.name}
                    </h1>
                    <p className="text-sm text-slate-500">
                        Turn {state.turnNumber} · {state.status}
                    </p>
                </div>
                <Link to="/" className="text-sm text-blue-700 underline">
                    ← Back to the dashboard
                </Link>
            </header>

            <div className="grid gap-6 lg:grid-cols-[auto,1fr]">
                <Board state={state} />
                <div className="space-y-4">
                    <MatchHud state={state} />
                    <EventFeed events={events} />
                </div>
            </div>
        </main>
    );
}

/**
 * The snapshot the board shows: whichever source is further along. The stream
 * usually wins, but when it stops delivering the poll takes over.
 */
function newerState(live: MatchState | undefined, polled: MatchState | undefined): MatchState | undefined {
    if (!live) {
        return polled;
    }

    if (!polled) {
        return live;
    }

    return polled.turnNumber > live.turnNumber ? polled : live;
}
```

- [ ] **Step 3b: Revise the event feed so it is a feed**

The spec (`docs/superpowers/specs/2026-11-21-match-renderer-and-interactive-client-design.md`,
section 6.2) says: *"`EventFeed.tsx` lists the recent events newest-first, each with its turn
number and the engine's own `Description`."* The wire format puts the turn number on the **frame**,
not on the event, so the feed needs an entry type of its own.

In `kf.web_ui/src/widgets/match/EventFeed.tsx`:

```tsx
import type { MatchEvent } from '@/entities/match';

export type MatchFeedEntry = {
    // A stable id: the feed prepends, so an index-based key would change on
    // every frame and React would remount the whole list.
    id: string;
    turnNumber: number;
    event: MatchEvent;
};

type EventFeedProps = {
    events: MatchFeedEntry[];
};

export function EventFeed({ events }: EventFeedProps) {
    return (
        <section className="rounded-xl border border-slate-200 bg-white p-4 shadow-sm">
            <h2 className="text-sm font-semibold text-slate-900">Events</h2>

            {events.length === 0 ? (
                <p className="mt-2 text-xs text-slate-500">No events yet.</p>
            ) : (
                <ul className="mt-2 space-y-1">
                    {events.map((entry) => (
                        <li key={entry.id} className="text-xs text-slate-600">
                            <span className="font-medium text-slate-800">Turn {entry.turnNumber}</span>
                            {' — '}
                            <span className="font-medium text-slate-800">{entry.event.eventType}</span>
                            {' — '}
                            {entry.event.description}
                        </li>
                    ))}
                </ul>
            )}
        </section>
    );
}
```

Update `kf.web_ui/src/widgets/match/EventFeed.test.tsx` for the new entry shape: the fixture
becomes `{ turnNumber: 12, event: { eventType: 'Moved', description: '...' } }`, and the
assertions cover the turn number as well as the description.

- [ ] **Step 3c: Give the board its facing arrows and dimmed bonuses**

The spec (section 6.2) says: *"A fighter is a token with a facing arrow (`↑ → ↓ ←`) and the
fighter's colour"* and *"A bonus is a small glyph, dimmed when collected or destroyed."*

In `kf.web_ui/src/widgets/match/Board.tsx`:

- Draw the fighter's direction as an arrow next to its letter: `North → ↑`, `South → ↓`,
  `East → →`, `West → ←`.
- Draw **every** bonus, not only the live ones - a collected or destroyed bonus is drawn dimmed
  (the glyph stays visible, the cell is muted) instead of disappearing.
- A bonus under a fighter is still drawn: the glyph sits under the fighter's token, so
  stepping onto a bonus does not make it vanish from the board.

The engine's direction values are `North | South | East | West`
(`kf.game/Engine/GameConfig.cs`). Extend `kf.web_ui/src/widgets/match/Board.test.tsx` with the
two cases.

- [ ] **Step 4: Link the match list to the page**

In `kf.web_ui/src/widgets/current-matches/CurrentMatchesWidget.tsx`, add the import:

```tsx
import { Link } from 'react-router-dom';
```

and replace the row markup:

```tsx
                    {matches.map((m) => (
                        <Link
                            key={m.id}
                            to={`/match/${m.id}`}
                            className="p-4 border border-slate-100 rounded-lg flex justify-between items-center hover:border-slate-300 transition-colors"
                        >
                            <span className="font-medium text-slate-800">{m.challenger1} vs {m.challenger2}</span>
                            <span className="text-xs px-2 py-1 bg-slate-100 rounded text-slate-600">{m.status}</span>
                        </Link>
                    ))}
```

- [ ] **Step 5: Run the tests to verify they pass**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run test
```

Expected: **PASS**.

- [ ] **Step 6: Type-check, lint and build**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.web_ui
bun run lint
bun run build
```

Expected: both succeed.

- [ ] **Step 7: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.web_ui/src/pages/match/MatchPage.test.tsx kf.web_ui/src/pages/match/MatchPage.tsx kf.web_ui/src/widgets/current-matches/CurrentMatchesWidget.tsx
git commit -m "feat(web): follow a live match with the event stream"
```

---

# Phase 3 — The desktop client

### Task 10: The client's match models and the text board

**Files:**
- Create: `kf.client/include/models/MatchState.h`
- Create: `kf.client/include/game/BoardRenderer.h`
- Create: `kf.client/src/game/BoardRenderer.cpp`
- Modify: `kf.client/CMakeLists.txt`
- Test: `kf.client/tests/test_board.cpp`

**Interfaces:**
- Consumes: the JSON the API produces (Task 1).
- Produces: `models::MatchState`, `models::MatchEventFrame` (with `from_json`), and `game::renderBoard(const models::MatchState&)`. Tasks 11–13 consume them.

- [ ] **Step 1: Write the failing renderer test**

Create `kf.client/tests/test_board.cpp`:

```cpp
#include "game/BoardRenderer.h"
#include "models/MatchState.h"

#include <iostream>
#include <sstream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

    // The character of the square (x, y) in a rendered board. The grid rows are
    // the lines that carry a '|'; the header and the borders do not.
    char cellAt(const std::string& board, int x, int y) {
        std::istringstream lines(board);
        std::string line;
        int row = -1;
        while (std::getline(lines, line)) {
            const auto bar = line.find('|');
            if (bar == std::string::npos) {
                continue;
            }
            if (++row != y) {
                continue;
            }
            const auto offset = bar + 1 + x * 2;
            if (offset >= line.size()) {
                return '\0';
            }
            return line[offset];
        }
        return '\0';
    }

    models::FighterState fighter(const std::string& name, int x, int y, const std::string& direction) {
        models::FighterState f;
        f.id = name;
        f.name = name;
        f.position.x = x;
        f.position.y = y;
        f.direction = direction;
        f.hitPoints = 3;
        f.maxHitPoints = 3;
        f.isAlive = true;
        f.mainWeapon = "Sword";
        f.offhandItem = "Shield";
        return f;
    }

    models::MatchState state() {
        models::MatchState s;
        s.matchId = "match-1";
        s.status = "InProgress";
        s.winner = "None";
        s.turnNumber = 12;
        s.boundsMin.x = 0;
        s.boundsMin.y = 0;
        s.boundsMax.x = 19;
        s.boundsMax.y = 19;
        s.fighter1 = fighter("Alice", 1, 1, "East");
        s.fighter2 = fighter("Bob", 18, 18, "West");
        return s;
    }

}

int main() {
    const auto board = game::renderBoard(state());

    // The two fighters are on their squares. The assertion looks at the grid, not
    // at the whole board - the header spells the markers out, so a plain
    // find("X") would pass even with an empty grid.
    check(cellAt(board, 1, 1) == 'X', "the first fighter is drawn on its square");
    check(cellAt(board, 18, 18) == 'O', "the second fighter is drawn on its square");

    // The board is 20 rows of 20 cells plus the header and the footer.
    std::size_t rows = 0;
    for (char c : board) {
        if (c == '\n') ++rows;
    }
    check(rows == 25, "the board has 20 rows plus the header and the footer");

    check(board.find("Alice") != std::string::npos, "the header names the fighters");
    check(board.find("3/3") != std::string::npos, "the header shows the hit points");
    check(board.find("turn 12") != std::string::npos, "the footer shows the turn number");
    check(board.find("(0,0)-(19,19)") != std::string::npos, "the footer shows the bounds");

    // A cell outside the bounds is blank, a cell inside is a dot.
    const auto shrunk = state();
    shrunk.boundsMin.x = 2;
    shrunk.boundsMin.y = 2;
    shrunk.boundsMax.x = 17;
    shrunk.boundsMax.y = 17;
    const auto shrunkBoard = game::renderBoard(shrunk);
    check(shrunkBoard.find("(2,2)-(17,17)") != std::string::npos, "the shrunk bounds are shown");
    check(cellAt(shrunkBoard, 0, 0) == ' ', "a square outside the bounds is blank");
    check(cellAt(shrunkBoard, 2, 2) == '.', "a square inside the bounds is a dot");

    // A bonus is drawn on its square, and a collected one is drawn dimmed.
    auto withBonus = state();
    withBonus.bonuses.push_back(models::BonusState{"bonus-1", "Heart", {5, 5}, 1, false, false});
    const auto bonusBoard = game::renderBoard(withBonus);
    check(bonusBoard.find('h') != std::string::npos, "a live bonus is drawn");

    auto collectedBonus = withBonus;
    collectedBonus.bonuses[0].isCollected = true;
    const auto collectedBoard = game::renderBoard(collectedBonus);
    check(collectedBoard.find('h') == std::string::npos, "a collected bonus is dimmed");

    // A fighter standing on a bonus keeps its cell - the fighter wins.
    auto fighterOnBonus = withBonus;
    fighterOnBonus.fighter1.position.x = 5;
    fighterOnBonus.fighter1.position.y = 5;
    const auto fighterBoard = game::renderBoard(fighterOnBonus);
    check(cellAt(fighterBoard, 5, 5) == 'X', "the fighter keeps its cell");

    // A fighter that stands outside the shrunk bounds is still drawn: the engine
    // leaves it alive out there for a turn or two, taking damage.
    auto fighterOutside = shrunk;
    fighterOutside.fighter1.position.x = 0;
    fighterOutside.fighter1.position.y = 0;
    const auto outsideBoard = game::renderBoard(fighterOutside);
    check(cellAt(outsideBoard, 0, 0) == 'X', "a fighter outside the bounds is still drawn");

    if (failures == 0) {
        std::cout << "All board tests passed!\n";
        return 0;
    }
    std::cerr << failures << " board test(s) failed.\n";
    return 1;
}
```

- [ ] **Step 2: Build the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
cmake -S . -B build -DCMAKE_BUILD_TYPE=Release
cmake --build build --target test_board -j
```

Expected: the build fails — `game/BoardRenderer.h` does not exist.

- [ ] **Step 3: Add the models**

Create `kf.client/include/models/MatchState.h`:

```cpp
#ifndef KF_CLIENT_MATCHSTATE_H
#define KF_CLIENT_MATCHSTATE_H

#include <nlohmann/json.hpp>
#include <string>
#include <vector>

namespace models {

    struct Position {
        int x{};
        int y{};
    };

    struct FighterState {
        std::string id;
        std::string name;
        Position position;
        std::string direction;
        int hitPoints{};
        int maxHitPoints{};
        bool isAlive{};
        bool isShieldActive{};
        std::string mainWeapon;
        std::string offhandItem;
        std::vector<std::string> activeBonuses;
        int bufferedMovesCount{};
    };

    struct BonusState {
        std::string id;
        std::string type;
        Position position;
        int hitPoints{};
        bool isCollected{};
        bool isDestroyed{};
    };

    struct MatchState {
        std::string matchId;
        std::string status;
        std::string winner;
        int turnNumber{};
        Position boundsMin;
        Position boundsMax;
        FighterState fighter1;
        FighterState fighter2;
        std::vector<BonusState> bonuses;
    };

    struct MatchEvent {
        std::string eventType;
        std::string description;
        std::string subjectId;
        bool hasPosition{};
        Position position;
        bool hasValue{};
        int value{};
    };

    struct MatchEventFrame {
        std::string matchId;
        std::string kind;
        int turnNumber{};
        std::vector<MatchEvent> events;
        MatchState state;
    };

    inline void from_json(const nlohmann::json& j, Position& p) {
        j.at("x").get_to(p.x);
        j.at("y").get_to(p.y);
    }

    inline void from_json(const nlohmann::json& j, FighterState& f) {
        j.at("id").get_to(f.id);
        j.at("name").get_to(f.name);
        j.at("position").get_to(f.position);
        j.at("direction").get_to(f.direction);
        j.at("hitPoints").get_to(f.hitPoints);
        j.at("maxHitPoints").get_to(f.maxHitPoints);
        j.at("isAlive").get_to(f.isAlive);
        j.at("isShieldActive").get_to(f.isShieldActive);
        j.at("mainWeapon").get_to(f.mainWeapon);
        j.at("offhandItem").get_to(f.offhandItem);
        j.at("activeBonuses").get_to(f.activeBonuses);
        j.at("bufferedMovesCount").get_to(f.bufferedMovesCount);
    }

    inline void from_json(const nlohmann::json& j, BonusState& b) {
        j.at("id").get_to(b.id);
        j.at("type").get_to(b.type);
        j.at("position").get_to(b.position);
        j.at("hitPoints").get_to(b.hitPoints);
        j.at("isCollected").get_to(b.isCollected);
        j.at("isDestroyed").get_to(b.isDestroyed);
    }

    inline void from_json(const nlohmann::json& j, MatchState& s) {
        j.at("matchId").get_to(s.matchId);
        j.at("status").get_to(s.status);
        j.at("winner").get_to(s.winner);
        j.at("turnNumber").get_to(s.turnNumber);
        j.at("boundsMin").get_to(s.boundsMin);
        j.at("boundsMax").get_to(s.boundsMax);
        j.at("fighter1").get_to(s.fighter1);
        j.at("fighter2").get_to(s.fighter2);
        j.at("bonuses").get_to(s.bonuses);
    }

    inline void from_json(const nlohmann::json& j, MatchEvent& e) {
        j.at("eventType").get_to(e.eventType);
        j.at("description").get_to(e.description);
        // The API sends null for the fields an event does not carry.
        if (j.contains("subjectId") && j["subjectId"].is_string()) {
            j["subjectId"].get_to(e.subjectId);
        }
        if (j.contains("position") && j["position"].is_object()) {
            j["position"].get_to(e.position);
            e.hasPosition = true;
        }
        if (j.contains("value") && j["value"].is_number()) {
            j["value"].get_to(e.value);
            e.hasValue = true;
        }
    }

    inline void from_json(const nlohmann::json& j, MatchEventFrame& f) {
        j.at("matchId").get_to(f.matchId);
        j.at("kind").get_to(f.kind);
        j.at("turnNumber").get_to(f.turnNumber);
        j.at("events").get_to(f.events);
        j.at("state").get_to(f.state);
    }

}

#endif //KF_CLIENT_MATCHSTATE_H
```

- [ ] **Step 4: Add the renderer**

Create `kf.client/include/game/BoardRenderer.h`:

```cpp
#ifndef KF_CLIENT_BOARDRENDERER_H
#define KF_CLIENT_BOARDRENDERER_H

#include "models/MatchState.h"

#include <string>

namespace game {

    /// The size of the battlefield - it starts at 20x20 and shrinks from every side.
    inline constexpr int BOARD_SIZE = 20;

    /// Renders the battlefield as text. A pure function: the same state renders the
    /// same board.
    std::string renderBoard(const models::MatchState& state);

    /// The arrow that stands for a direction: North, South, East or West.
    const char* directionArrow(const std::string& direction);

}

#endif //KF_CLIENT_BOARDRENDERER_H
```

Create `kf.client/src/game/BoardRenderer.cpp`:

```cpp
#include "game/BoardRenderer.h"

#include <format>

namespace game {

    namespace {

        bool inside(const models::MatchState& state, int x, int y) {
            return x >= state.boundsMin.x && x <= state.boundsMax.x
                && y >= state.boundsMin.y && y <= state.boundsMax.y;
        }

        char bonusGlyph(const models::BonusState& bonus) {
            if (bonus.isCollected || bonus.isDestroyed) return '.';
            const auto& type = bonus.type;
            if (type == "Heart") return 'h';
            if (type == "Horse") return 'o';
            if (type == "Ring") return 'r';
            if (type == "Reverse") return 'v';
            if (type == "Tp") return 't';
            if (type == "Bolt") return 'b';
            if (type == "Storm") return 's';
            return '*';
        }

    }

    const char* directionArrow(const std::string& direction) {
        if (direction == "North") return "^";
        if (direction == "South") return "v";
        if (direction == "West") return "<";
        if (direction == "East") return ">";
        // An unknown direction claims nothing - the web UI answers '•' here.
        return "?";
    }

    std::string renderBoard(const models::MatchState& state) {
        std::string out;

        out += std::format("  X  {:<16} HP {}/{}  {:<6} {} {}\n",
            state.fighter1.name, state.fighter1.hitPoints, state.fighter1.maxHitPoints,
            state.fighter1.mainWeapon, state.fighter1.direction,
            directionArrow(state.fighter1.direction));
        out += std::format("  O  {:<16} HP {}/{}  {:<6} {} {}\n",
            state.fighter2.name, state.fighter2.hitPoints, state.fighter2.maxHitPoints,
            state.fighter2.mainWeapon, state.fighter2.direction,
            directionArrow(state.fighter2.direction));

        out += std::format("      {}{}\n", std::string(BOARD_SIZE * 2 - 1, '-'), '+');

        for (int y = 0; y < BOARD_SIZE; ++y) {
            out += std::format("{:>3} |", y);
            for (int x = 0; x < BOARD_SIZE; ++x) {
                // The bounds only decide whether an empty square reads as '.' or
                // as blank space. A fighter or a bonus is drawn wherever it stands:
                // the engine leaves a fighter outside the field for a turn or two,
                // still alive and taking damage, and a fighter that vanishes is
                // worse than a hidden bonus.
                char cell = inside(state, x, y) ? '.' : ' ';
                bool fighterHere = false;
                if (state.fighter1.position.x == x && state.fighter1.position.y == y) {
                    cell = 'X';
                    fighterHere = true;
                }
                if (state.fighter2.position.x == x && state.fighter2.position.y == y) {
                    cell = 'O';
                    fighterHere = true;
                }
                // One character can only show one thing, so the fighter keeps the
                // cell and the bonus underneath it is not shown.
                for (const auto& bonus : state.bonuses) {
                    if (bonus.position.x == x && bonus.position.y == y && !fighterHere) {
                        cell = bonusGlyph(bonus);
                    }
                }
                out += std::format("{} ", cell);
            }
            out += "|\n";
        }

        out += std::format("      {}{}\n", std::string(BOARD_SIZE * 2 - 1, '-'), '+');
        out += std::format("  turn {}  bounds ({},{})-({},{})  {}\n",
            state.turnNumber,
            state.boundsMin.x, state.boundsMin.y,
            state.boundsMax.x, state.boundsMax.y,
            state.status);

        return out;
    }

}
```

- [ ] **Step 5: Register the sources and the test target**

In `kf.client/CMakeLists.txt`, add `src/game/BoardRenderer.cpp` to the `kf_client` sources, and add the test target:

```cmake
add_executable(test_board
        tests/test_board.cpp
        src/game/BoardRenderer.cpp
)

target_include_directories(test_board PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_board PRIVATE
        nlohmann_json::nlohmann_json
)
```

- [ ] **Step 5b: Test the models against a real API payload**

`kf.client/include/models/MatchState.h` is the contract with the API. Nothing in the
repository guards the field names, so a renamed API field would break the client
silently. Add a standalone `test_models` target.

Create `kf.client/tests/test_models.cpp`:

```cpp
#include "models/MatchState.h"

#include <iostream>
#include <string>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

    // A frame shaped exactly like the API's: camelCase, nulls where the API sends
    // them, a Guid as a string.
    const char* FRAME = R"({
        "matchId": "11111111-2222-3333-4444-555555555555",
        "kind": "turn",
        "turnNumber": 42,
        "events": [
            {
                "eventType": "Moved",
                "description": "Alice moved to (2, 1)",
                "subjectId": "Alice",
                "position": { "x": 2, "y": 1 },
                "value": 1
            },
            {
                "eventType": "BonusCollected",
                "description": "Bob collected a Heart",
                "subjectId": null,
                "position": null,
                "value": null
            }
        ],
        "state": {
            "matchId": "11111111-2222-3333-4444-555555555555",
            "status": "InProgress",
            "winner": "None",
            "turnNumber": 42,
            "boundsMin": { "x": 0, "y": 0 },
            "boundsMax": { "x": 19, "y": 19 },
            "fighter1": {
                "id": "Alice",
                "name": "Alice",
                "position": { "x": 2, "y": 1 },
                "direction": "East",
                "hitPoints": 2,
                "maxHitPoints": 3,
                "isAlive": true,
                "isShieldActive": false,
                "mainWeapon": "Sword",
                "offhandItem": "Shield",
                "activeBonuses": ["Heart"],
                "bufferedMovesCount": 1
            },
            "fighter2": {
                "id": "Bob",
                "name": "Bob",
                "position": { "x": 18, "y": 18 },
                "direction": "West",
                "hitPoints": 3,
                "maxHitPoints": 3,
                "isAlive": true,
                "isShieldActive": true,
                "mainWeapon": "Spear",
                "offhandItem": "Hammer",
                "activeBonuses": [],
                "bufferedMovesCount": 0
            },
            "bonuses": [
                {
                    "id": "99999999-8888-7777-6666-555555555555",
                    "type": "Heart",
                    "position": { "x": 5, "y": 14 },
                    "hitPoints": 1,
                    "isCollected": false,
                    "isDestroyed": false
                }
            ]
        }
    })";

}

int main() {
    const auto json = nlohmann::json::parse(FRAME);
    const auto frame = json.get<models::MatchEventFrame>();

    check(frame.matchId == "11111111-2222-3333-4444-555555555555", "the frame carries the match id");
    check(frame.kind == "turn", "the frame carries the kind");
    check(frame.turnNumber == 42, "the frame carries the turn number");

    check(frame.events.size() == 2, "the frame carries both events");
    check(frame.events[0].eventType == "Moved", "the event carries its type");
    check(frame.events[0].description == "Alice moved to (2, 1)", "the event carries its description");
    check(frame.events[0].subjectId == "Alice", "the event carries its subject");
    check(frame.events[0].hasPosition && frame.events[0].position.x == 2, "the event carries its position");
    check(frame.events[0].hasValue && frame.events[0].value == 1, "the event carries its value");

    // The API sends null for the fields an event does not carry.
    check(frame.events[1].subjectId.empty(), "a null subject reads as empty");
    check(!frame.events[1].hasPosition, "a null position is not a position");
    check(!frame.events[1].hasValue, "a null value is not a value");

    check(frame.state.fighter1.name == "Alice", "the state carries the first fighter");
    check(frame.state.fighter1.activeBonuses.size() == 1, "the active bonuses are a list of strings");
    check(frame.state.fighter1.activeBonuses[0] == "Heart", "the first bonus is a Heart");
    check(frame.state.fighter1.hitPoints == 2, "the fighter carries its hit points");
    check(frame.state.bonuses.size() == 1, "the state carries the bonuses");
    check(frame.state.bonuses[0].type == "Heart", "the bonus carries its type");
    check(frame.state.boundsMax.x == 19, "the state carries the bounds");

    // A field that is not there at all is an error the caller has to handle.
    bool threw = false;
    try {
        const auto broken = nlohmann::json::parse(R"({"matchId": "x"})").get<models::MatchEventFrame>();
        (void)broken;
    } catch (const std::exception&) {
        threw = true;
    }
    check(threw, "a frame without its fields throws");

    if (failures == 0) {
        std::cout << "All model tests passed!\n";
        return 0;
    }
    std::cerr << failures << " model test(s) failed.\n";
    return 1;
}
```

And in `kf.client/CMakeLists.txt`:

```cmake
add_executable(test_models
        tests/test_models.cpp
)

target_include_directories(test_models PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_models PRIVATE
        nlohmann_json::nlohmann_json
)
```

Give `test_models` the same warning flags as its siblings (both the MSVC branch and the
else branch).

- [ ] **Step 6: Build and run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
# `build-release` is already configured with the fetched dependencies (cpr,
# nlohmann_json); a fresh `-B build` would re-clone them.
cmake -S . -B build-release -DCMAKE_BUILD_TYPE=Release && cmake --build build-release --target test_board test_models -j
./build-release/test_board
./build-release/test_models
```

Expected: **All board tests passed!** and **All model tests passed!**

- [ ] **Step 7: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.client/include/models/MatchState.h kf.client/include/game/BoardRenderer.h kf.client/src/game/BoardRenderer.cpp kf.client/tests/test_board.cpp kf.client/CMakeLists.txt
git commit -m "feat(client): render the battlefield as text"
```

---

### Task 11: The SSE reader

**Files:**
- Create: `kf.client/include/http/SseFrameParser.h`
- Create: `kf.client/src/http/SseFrameParser.cpp`
- Create: `kf.client/include/http/SseClient.h`
- Create: `kf.client/src/http/SseClient.cpp`
- Modify: `kf.client/CMakeLists.txt`
- Test: `kf.client/tests/test_sse.cpp`

**Interfaces:**
- Consumes: `GET api/match/{id}/stream` (Task 4).
- Produces: `http::SseFrameParser::feed(std::string_view) → std::vector<std::string>` (pure) and `http::SseClient` (CPR-backed, blocks until the stream ends). Task 13 consumes both.

- [ ] **Step 1: Write the failing parser test**

Create `kf.client/tests/test_sse.cpp`:

```cpp
#include "http/SseFrameParser.h"

#include <iostream>
#include <string>
#include <vector>

namespace {

    int failures = 0;

    void check(bool condition, const std::string& what) {
        if (!condition) {
            std::cerr << "[FAIL] " << what << "\n";
            ++failures;
        } else {
            std::cout << "[ok] " << what << "\n";
        }
    }

}

int main() {
    {
        http::SseFrameParser parser;
        const auto frames = parser.feed("data: {\"a\":1}\n\n");
        check(frames.size() == 1, "one complete frame is read");
        check(!frames.empty() && frames[0] == "{\"a\":1}", "the payload is the data line");
    }

    {
        // A frame that arrives in two chunks is only read once it is complete.
        http::SseFrameParser parser;
        check(parser.feed("data: {\"a\":").empty(), "an incomplete frame is not read");
        const auto frames = parser.feed("1}\n\n");
        check(frames.size() == 1, "the frame is read once the rest arrives");
    }

    {
        http::SseFrameParser parser;
        const auto frames = parser.feed(": a comment\n\ndata: {\"b\":2}\n\n");
        check(frames.size() == 1, "a comment produces no frame");
        check(!frames.empty() && frames[0] == "{\"b\":2}", "the frame after the comment is read");
    }

    {
        http::SseFrameParser parser;
        const auto frames = parser.feed("data: one\ndata: two\n\n");
        check(frames.size() == 1, "the lines of one frame become one payload");
        check(!frames.empty() && frames[0] == "one\ntwo", "the data lines are joined");
    }

    {
        http::SseFrameParser parser;
        const auto frames = parser.feed("data: {\"c\":3}\n\ndata: {\"d\":4}\n\n");
        check(frames.size() == 2, "two frames in one chunk are both read");
    }

    if (failures == 0) {
        std::cout << "All SSE tests passed!\n";
        return 0;
    }
    std::cerr << failures << " SSE test(s) failed.\n";
    return 1;
}
```

- [ ] **Step 2: Build the test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
# `build-release` is already configured with the fetched dependencies (cpr,
# nlohmann_json); a fresh `-B build` would re-clone them.
cmake -S . -B build-release -DCMAKE_BUILD_TYPE=Release
cmake --build build-release --target test_sse -j
```

Expected: the build fails — `http/SseFrameParser.h` does not exist.

- [ ] **Step 3: Add the parser**

Create `kf.client/include/http/SseFrameParser.h`:

```cpp
#ifndef KF_CLIENT_SSEFRAMEPARSER_H
#define KF_CLIENT_SSEFRAMEPARSER_H

#include <string>
#include <string_view>
#include <vector>

namespace http {

    /// Splits a Server-Sent Events byte stream into the payloads of its frames.
    /// A pure function of the bytes it is fed - the state is only the incomplete
    /// tail of the last chunk.
    class SseFrameParser {
    public:
        /// Feeds a chunk and returns the frames it completed.
        std::vector<std::string> feed(std::string_view chunk);

    private:
        std::string _buffer;
    };

}

#endif //KF_CLIENT_SSEFRAMEPARSER_H
```

Create `kf.client/src/http/SseFrameParser.cpp`:

```cpp
#include "http/SseFrameParser.h"

namespace http {

    namespace {

        /// The payload of one frame: the "data:" lines, joined with newlines.
        std::string payloadOf(std::string_view block) {
            std::string data;
            std::size_t start = 0;

            while (start <= block.size()) {
                auto end = block.find('\n', start);
                const auto line = block.substr(start, end == std::string_view::npos
                    ? std::string_view::npos : end - start);

                if (line.rfind("data:", 0) == 0) {
                    auto value = line.substr(5);
                    if (!value.empty() && value.front() == ' ') {
                        value.remove_prefix(1);
                    }
                    if (!data.empty()) data += '\n';
                    data.append(value);
                }

                if (end == std::string_view::npos) break;
                start = end + 1;
            }

            return data;
        }

    }

    std::vector<std::string> SseFrameParser::feed(std::string_view chunk) {
        _buffer.append(chunk);

        std::vector<std::string> frames;
        while (true) {
            const auto end = _buffer.find("\n\n");
            if (end == std::string::npos) break;

            // The block is read before the buffer is trimmed: a view into the
            // buffer would dangle the moment the erase moves its contents.
            auto payload = payloadOf(std::string_view(_buffer).substr(0, end));
            _buffer.erase(0, end + 2);

            if (!payload.empty()) {
                frames.push_back(std::move(payload));
            }
        }

        return frames;
    }

}
```

- [ ] **Step 4: Add the stream client**

Create `kf.client/include/http/SseClient.h`:

```cpp
#ifndef KF_CLIENT_SSECLIENT_H
#define KF_CLIENT_SSECLIENT_H

#include <functional>
#include <string>
#include <string_view>

namespace http {

    /// Reads a Server-Sent Events stream and hands every frame to a callback.
    class SseClient {
    public:
        using FrameHandler = std::function<void(std::string_view frame)>;

        SseClient(std::string url, FrameHandler handler);

        /// Reads the stream until it ends. It blocks for as long as the server keeps
        /// the connection open, so it belongs on a thread of its own.
        /// Returns the HTTP status the server answered: 200 when the stream ran,
        /// 404 for a match that does not exist, 0 when the server was never reached.
        auto run() -> int;

    private:
        std::string _url;
        FrameHandler _handler;
    };

}

#endif //KF_CLIENT_SSECLIENT_H
```

Create `kf.client/src/http/SseClient.cpp`:

```cpp
#include "http/SseClient.h"
#include "http/SseFrameParser.h"

#include <cpr/cpr.h>

namespace http {

    SseClient::SseClient(std::string url, FrameHandler handler)
        : _url(std::move(url)), _handler(std::move(handler)) {}

    auto SseClient::run() -> int {
        SseFrameParser parser;

        // CPR hands the received chunks to the callback as they arrive. The callback
        // returning false would abort the transfer, so it always returns true.
        const auto response = cpr::Get(
            cpr::Url{_url},
            cpr::Header{{"Accept", "text/event-stream"}},
            cpr::WriteCallback{[&parser, this](std::string data, intptr_t) {
                for (const auto& frame : parser.feed(data)) {
                    _handler(frame);
                }
                return true;
            }},
            cpr::Timeout{0}
        );

        return response.status_code;
    }

}
```

- [ ] **Step 5: Register the sources and the test target**

In `kf.client/CMakeLists.txt`, add `src/http/SseFrameParser.cpp` and `src/http/SseClient.cpp` to the `kf_client` sources, and add the test target:

```cmake
add_executable(test_sse
        tests/test_sse.cpp
        src/http/SseFrameParser.cpp
)

target_include_directories(test_sse PRIVATE
        "${CMAKE_CURRENT_SOURCE_DIR}/include"
        "${CMAKE_CURRENT_SOURCE_DIR}/src/"
)

target_link_libraries(test_sse PRIVATE
        nlohmann_json::nlohmann_json
)
```

Give `test_sse` the same warning flags as its siblings (both the MSVC branch and the
else branch).

- [ ] **Step 6: Build and run the test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
cmake -S . -B build-release -DCMAKE_BUILD_TYPE=Release && cmake --build build-release --target test_sse -j
./build-release/test_sse
```

Expected: **All SSE tests passed!**

- [ ] **Step 7: Build the whole client**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
cmake --build build-release -j
```

Expected: the build succeeds.

- [ ] **Step 8: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.client/include/http/SseFrameParser.h kf.client/include/http/SseClient.h kf.client/src/http/SseFrameParser.cpp kf.client/src/http/SseClient.cpp kf.client/tests/test_sse.cpp kf.client/CMakeLists.txt
git commit -m "feat(client): read the match event stream"
```

---

### Task 12: The `match` and `watch` commands

**Files:**
- Create: `kf.client/include/services/MatchService.h`
- Create: `kf.client/src/services/MatchService.cpp`
- Modify: `kf.client/include/cfg/AppConfig.h`
- Modify: `kf.client/src/cfg/ConfigLoader.cpp`
- Modify: `kf.client/include/cli/CliApp.h`
- Modify: `kf.client/src/cli/CliApp.cpp`
- Modify: `kf.client/CMakeLists.txt`
- Modify: `kf.client/tests/test_config.cpp`

**Interfaces:**
- Consumes: `GET api/match/{id}/state` and `GET api/match/{id}/stream` (Tasks 3 and 4), `models::MatchState` (Task 10), `http::SseClient` (Task 11).
- Produces: `services::MatchService` with `getState(matchId)` and `parseFrame(json)`, the config keys `match-state-url` and `match-stream-url`, and the commands `kf_client match <id>` and `kf_client watch <id>`.

- [ ] **Step 1: Write the failing config test**

In `kf.client/tests/test_config.cpp`, add to the defaults test:

```cpp
    check(app.matchStateUrl == "http://localhost:5000/api/match/{id}/state",
        "the match state URL points at the singular match route");
    check(app.matchStreamUrl == "http://localhost:5000/api/match/{id}/stream",
        "the match stream URL points at the singular match route");
```

- [ ] **Step 2: Build and run the config test to verify it fails**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
cmake --build build-release --target test_config -j
./build-release/test_config
```

Expected: the build fails — `AppConfig` has no `matchStateUrl`.

- [ ] **Step 3: Add the endpoint defaults — both places**

In `kf.client/include/cfg/AppConfig.h`, inside the `AppConfig` struct:

```cpp
        std::string matchStateUrl = baseUrl + "/match/{id}/state";
        std::string matchStreamUrl = baseUrl + "/match/{id}/stream";
```

In `kf.client/src/cfg/ConfigLoader.cpp`, in the `CONFIG_KEYS` table:

```cpp
            {"match-state-url", "/match/{id}/state"},
            {"match-stream-url", "/match/{id}/stream"},
```

and in `assignUrl`:

```cpp
            else if (key == "match-state-url") app.matchStateUrl = value;
            else if (key == "match-stream-url") app.matchStreamUrl = value;
```

- [ ] **Step 4: Run the config test to verify it passes**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
cmake --build build-release --target test_config -j && ./build-release/test_config
```

Expected: **All configuration tests passed!**

- [ ] **Step 5: Add the match service**

Create `kf.client/include/services/MatchService.h`:

```cpp
#ifndef KF_CLIENT_MATCHSERVICE_H
#define KF_CLIENT_MATCHSERVICE_H

#include "cfg/AppConfig.h"
#include "http/IHttpClient.h"
#include "models/MatchState.h"

#include <expected>
#include <memory>
#include <string>

namespace services {

    /// Reads the state of a match and parses the frames of its event stream.
    class MatchService {
    public:
        MatchService(std::shared_ptr<http::IHttpClient> http, cfg::AppConfig cfg);

        /// The current state of a match.
        [[nodiscard]] auto getState(const std::string& matchId)
            -> std::expected<models::MatchState, std::string>;

        /// Parses one frame of the match event stream.
        [[nodiscard]] static auto parseFrame(const std::string& json)
            -> std::expected<models::MatchEventFrame, std::string>;

        /// The URL of the event stream of a match.
        [[nodiscard]] auto streamUrl(const std::string& matchId) const -> std::string;

    private:
        /// Replaces the "{id}" placeholder of an endpoint template.
        [[nodiscard]] static auto withId(std::string url, const std::string& matchId)
            -> std::string;

        std::shared_ptr<http::IHttpClient> http_;
        cfg::AppConfig cfg_;
    };

}

#endif //KF_CLIENT_MATCHSERVICE_H
```

Create `kf.client/src/services/MatchService.cpp`:

```cpp
#include "services/MatchService.h"

#include <format>

namespace services {

    MatchService::MatchService(std::shared_ptr<http::IHttpClient> http, cfg::AppConfig cfg)
        : http_(std::move(http)), cfg_(std::move(cfg)) {}

    auto MatchService::getState(const std::string& matchId)
        -> std::expected<models::MatchState, std::string> {
        auto response = http_->get(withId(cfg_.matchStateUrl, matchId));
        if (!response) return std::unexpected(response.error());

        if (response->status < 200 || response->status >= 300) {
            return std::unexpected(
                std::format("Cannot read the match state (HTTP {}).", response->status));
        }

        try {
            auto parsed = nlohmann::json::parse(response->body);
            models::MatchState state;
            parsed.get_to(state);
            return state;
        } catch (const std::exception& e) {
            return std::unexpected(std::format("The match state is not valid JSON: {}", e.what()));
        }
    }

    auto MatchService::parseFrame(const std::string& json)
        -> std::expected<models::MatchEventFrame, std::string> {
        try {
            auto parsed = nlohmann::json::parse(json);
            models::MatchEventFrame frame;
            parsed.get_to(frame);
            return frame;
        } catch (const std::exception& e) {
            return std::unexpected(std::format("The event frame is not valid JSON: {}", e.what()));
        }
    }

    auto MatchService::streamUrl(const std::string& matchId) const -> std::string {
        return withId(cfg_.matchStreamUrl, matchId);
    }

    auto MatchService::withId(std::string url, const std::string& matchId) -> std::string {
        // The template holds a literal "{id}" - std::format would read that as a
        // named argument and throw, so the placeholder is replaced by hand.
        const auto placeholder = url.find("{id}");
        if (placeholder == std::string::npos) {
            return url;
        }
        url.replace(placeholder, 4, matchId);
        return url;
    }

}
```

- [ ] **Step 6: Add the commands**

In `kf.client/include/cli/CliApp.h`, add the declarations:

```cpp
        int executeMatch(const std::vector<std::string>& args);
        int executeWatch(const std::vector<std::string>& args);
```

In `kf.client/src/cli/CliApp.cpp`, add the dispatch in `run`:

```cpp
        if (command == "match") {
            return executeMatch(cmdArgs);
        }
        if (command == "watch") {
            return executeWatch(cmdArgs);
        }
```

and the two implementations, right after `executeLobby`:

```cpp
    int CliApp::executeMatch(const std::vector<std::string>& args) {
        if (args.empty()) {
            std::cerr << "Error: match requires <match_id>\n";
            std::cerr << "Example: kf_client match 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n";
            return 1;
        }

        auto http = std::make_shared<http::CprHttpClient>();
        services::MatchService matches(http, cfg_);

        auto state = matches.getState(args[0]);
        if (!state) {
            std::cerr << std::format("   [!] {}\n", state.error());
            return 1;
        }

        std::cout << game::renderBoard(*state);
        return 0;
    }

    int CliApp::executeWatch(const std::vector<std::string>& args) {
        if (args.empty()) {
            std::cerr << "Error: watch requires <match_id>\n";
            std::cerr << "Example: kf_client watch 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n";
            return 1;
        }

        auto http = std::make_shared<http::CprHttpClient>();
        services::MatchService matches(http, cfg_);

        http::SseClient stream(matches.streamUrl(args[0]), [&](std::string_view frame) {
            // The handler runs inside a libcurl write callback. An exception
            // unwinding through the C frames is undefined behaviour, so nothing
            // in here is allowed to escape.
            try {
                auto parsed = services::MatchService::parseFrame(std::string(frame));
                if (!parsed) {
                    std::cerr << std::format("   [!] {}\n", parsed.error());
                    return;
                }

                for (const auto& event : parsed->events) {
                    std::cout << std::format("   turn {} · {}: {}\n",
                        parsed->turnNumber, event.eventType, event.description);
                }

                std::cout << game::renderBoard(parsed->state);
                std::cout << std::flush;
            } catch (const std::exception& e) {
                std::cerr << std::format("   [!] The frame could not be shown: {}\n", e.what());
            }
        });

        std::cout << std::format("Watching match {} - press Ctrl-C to stop.\n", args[0]);
        std::cout << std::flush;

        const auto status = stream.run();
        if (status == 404) {
            std::cerr << "   [!] There is no match with that id.\n";
            return 1;
        }
        if (status != 200) {
            std::cerr << std::format("   [!] The stream ended (HTTP {}).\n", status);
            return 1;
        }

        return 0;
    }
```

Add the includes to `kf.client/src/cli/CliApp.cpp`:

```cpp
#include "game/BoardRenderer.h"
#include "http/SseClient.h"
#include "services/MatchService.h"
```

- [ ] **Step 6b: List the new commands in the usage text**

`kf.client/src/cli/CliApp.cpp` — `printUsage` lists every command. Add the two new ones
next to `lobby`:

```cpp
        std::cerr << "  match   <match_id>                            Show a match's board and fighters once\n";
        std::cerr << "  watch   <match_id>                            Follow a match's event stream\n";
```

and two examples next to the `lobby` one:

```cpp
        std::cerr << std::format("  {} match 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n", programName);
        std::cerr << std::format("  {} watch 6f1c2f0e-1a2b-4c3d-8e9f-0a1b2c3d4e5f\n", programName);
```

- [ ] **Step 7: Register the sources**

In `kf.client/CMakeLists.txt`, add `src/services/MatchService.cpp` to the `kf_client` sources.

- [ ] **Step 8: Build the client**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
# `build-release` is already configured with the fetched dependencies (cpr,
# nlohmann_json); a fresh `-B build` would re-clone them.
cmake -S . -B build-release -DCMAKE_BUILD_TYPE=Release && cmake --build build-release -j
```

Expected: the build succeeds.

- [ ] **Step 9: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.client/include/services/MatchService.h kf.client/src/services/MatchService.cpp kf.client/include/cfg/AppConfig.h kf.client/src/cfg/ConfigLoader.cpp kf.client/include/cli/CliApp.h kf.client/src/cli/CliApp.cpp kf.client/CMakeLists.txt kf.client/tests/test_config.cpp
git commit -m "feat(client): show and follow a match"
```

---

### Task 13: The interactive play mode

**Files:**
- Modify: `kf.client/include/cli/CliApp.h`
- Modify: `kf.client/src/cli/CliApp.cpp`
- Modify: `kf.client/readme.md`

**Interfaces:**
- Consumes: `POST api/lobby` (the 60-second wait returns the match id), `services::MatchService` (Task 12), `http::SseClient` (Task 11), `game::renderBoard` (Task 10), the existing UDP path (`services::UdpCommandService`).
- Produces: the command `kf_client play <name> <secret>` and the interactive prompt.

**Why the login result has to carry the OTP seed:** the UDP commands are authenticated with a TOTP derived from the seed the login hands out. `CliApp::authenticate` currently throws the seed away, so it has to keep it.

- [ ] **Step 1: Keep the OTP seed**

In `kf.client/include/cli/CliApp.h`, extend the result:

```cpp
    // The result of a successful login: the challenger's id, its JWT and its OTP seed.
    struct AuthenticatedChallenger {
        long id;
        std::string jwt;
        std::string otpSeed;
    };
```

In `kf.client/src/cli/CliApp.cpp`, in `authenticate`:

```cpp
        return AuthenticatedChallenger{*id, login.jwt, login.otp};
```

- [ ] **Step 2: Add the command**

In `kf.client/include/cli/CliApp.h`:

```cpp
        int executePlay(const std::vector<std::string>& args);
```

In `kf.client/src/cli/CliApp.cpp`, the dispatch in `run`:

```cpp
        if (command == "play") {
            return executePlay(cmdArgs);
        }
```

- [ ] **Step 3: Implement the interactive loop**

Add to `kf.client/src/cli/CliApp.cpp`, after `executeWatch`:

```cpp
    int CliApp::executePlay(const std::vector<std::string>& args) {
        if (args.size() < 2) {
            std::cerr << "Error: play requires <challenger_name> <secret|jwt>\n";
            std::cerr << "Example: kf_client play Alice s3cret\n";
            return 1;
        }

        const std::string name = args[0];
        const std::string secretOrToken = args[1];

        std::cout << std::format("1. Authenticating as '{}'...\n", name);
        auto auth = authenticate(name, secretOrToken);
        if (!auth) {
            std::cerr << std::format("   [!] {}\n", auth.error());
            return 1;
        }
        std::cout << "   [✓] Authenticated.\n";

        // The ready request waits for an opponent and answers with the match id.
        std::cout << "2. Joining the lobby...\n";
        nlohmann::json payload = {
            {"challengerName", name},
            {"isReady", true}
        };

        auto ready = cpr::Post(
            cpr::Url{cfg_.lobbyUrl},
            cpr::Header{
                {"Content-Type", "application/json"},
                {"Authorization", "Bearer " + auth->jwt}
            },
            cpr::Body{payload.dump()},
            cpr::Timeout{std::chrono::seconds{90}}
        );

        if (ready.error.code != cpr::ErrorCode::OK || ready.status_code != 200) {
            std::cerr << std::format("   [!] The lobby refused the ready request (HTTP {}): {}\n",
                ready.status_code, ready.text);
            return 1;
        }

        std::string matchId;
        std::string lobbyMessage;
        try {
            auto body = nlohmann::json::parse(ready.text);
            if (body.contains("message") && body["message"].is_string()) {
                lobbyMessage = body["message"].get<std::string>();
            }
            if (body.contains("matchId") && body["matchId"].is_string()) {
                matchId = body["matchId"].get<std::string>();
            }
        } catch (const nlohmann::json::exception&) {
            // The message below says what is missing.
        }

        if (matchId.empty()) {
            if (!lobbyMessage.empty()) {
                std::cerr << std::format("   [!] {}\n", lobbyMessage);
            }
            std::cerr << "   [!] No opponent showed up - there is no match to play.\n";
            return 1;
        }
        std::cout << std::format("   [✓] Match {}\n", matchId);

        return runMatchPrompt(name, auth->otpSeed, matchId);
    }

    int CliApp::runMatchPrompt(
        const std::string& name,
        const std::string& otpSeed,
        const std::string& matchId) {
        auto http = std::make_shared<http::CprHttpClient>();
        services::MatchService matches(http, cfg_);

        auto udpClient = std::make_shared<udp::UdpClient>();
        services::UdpCommandService udpService(udpClient, cfg_);

        // The shared state outlives this function: the stream thread keeps writing to
        // it until the process ends, so it is held by a shared pointer.
        struct Prompt {
            std::mutex mutex;
            std::condition_variable changed;
            models::MatchState state;
            std::vector<models::MatchEvent> events;
            std::queue<std::string> commands;
            std::size_t printedEvents = 0;
            bool updated = false;
            bool stopping = false;
            // The HTTP status the stream answered. 200 means the stream ran, 404
            // that there is no such match, 0 that the server was never reached.
            int streamStatus = 0;
        };
        auto prompt = std::make_shared<Prompt>();

        // The stream is held by a shared pointer: the reader thread outlives this
        // function, and a reference to a local would dangle the moment the prompt
        // returns.
        auto stream = std::make_shared<http::SseClient>(
            matches.streamUrl(matchId), [prompt](std::string_view frame) {
            auto parsed = services::MatchService::parseFrame(std::string(frame));
            if (!parsed) {
                // A frame the client cannot read must not freeze the board in
                // silence - the watch command says so too.
                std::cerr << std::format("   [!] {}\n", parsed.error());
                return;
            }

            {
                std::lock_guard<std::mutex> lock(prompt->mutex);
                if (prompt->stopping) return;

                prompt->state = parsed->state;
                for (const auto& event : parsed->events) {
                    prompt->events.push_back(event);
                }
                if (prompt->events.size() > 50) {
                    const auto excess = prompt->events.size() - 50;
                    prompt->events.erase(
                        prompt->events.begin(),
                        prompt->events.begin() + static_cast<std::ptrdiff_t>(excess));

                    // The counter counts events, and the list just lost its oldest
                    // ones - without this the new events would never be printed.
                    prompt->printedEvents = prompt->printedEvents > excess
                        ? prompt->printedEvents - excess
                        : 0;
                }
                prompt->updated = true;
            }
            prompt->changed.notify_all();
        });

        // The stream thread owns the connection - cpr::Get blocks for as long as the
        // server keeps it open.
        std::thread reader([stream, prompt]() {
            const auto status = stream->run();
            {
                std::lock_guard<std::mutex> lock(prompt->mutex);
                prompt->streamStatus = status;
                prompt->stopping = true;
            }
            prompt->changed.notify_all();
        });

        // The input thread turns the typed lines into commands.
        std::thread input([prompt]() {
            std::string line;
            while (std::getline(std::cin, line)) {
                {
                    std::lock_guard<std::mutex> lock(prompt->mutex);
                    prompt->commands.push(line);
                }
                prompt->changed.notify_all();
            }
            {
                std::lock_guard<std::mutex> lock(prompt->mutex);
                prompt->stopping = true;
            }
            prompt->changed.notify_all();
        });

        std::cout << "\nCommands: move | hit_main | hit_off | turn left | turn right | state | events | help | quit\n";

        bool running = true;
        while (running) {
            std::vector<std::string> commands;

            {
                std::unique_lock<std::mutex> lock(prompt->mutex);

                // The board is redrawn whenever a frame arrives, not only when the
                // player types something.
                prompt->changed.wait_for(lock, std::chrono::milliseconds(200), [&] {
                    return prompt->updated || !prompt->commands.empty() || prompt->stopping;
                });

                if (prompt->updated) {
                    prompt->updated = false;
                    std::cout << game::renderBoard(prompt->state);

                    for (std::size_t index = prompt->printedEvents; index < prompt->events.size(); ++index) {
                        const auto& event = prompt->events[index];
                        std::cout << std::format("   turn {} · {}: {}\n",
                            prompt->state.turnNumber, event.eventType, event.description);
                    }
                    prompt->printedEvents = prompt->events.size();
                    std::cout << "> " << std::flush;
                }

                while (!prompt->commands.empty()) {
                    commands.push_back(prompt->commands.front());
                    prompt->commands.pop();
                }

                if (prompt->stopping && prompt->commands.empty()) {
                    running = false;
                }
            }

            for (const auto& command : commands) {
                if (command == "quit" || command == "exit") {
                    running = false;
                    break;
                }

                if (command == "help") {
                    std::cout << "  move | hit_main | hit_off | turn left | turn right | state | events | help | quit\n";
                } else if (command == "events") {
                    std::lock_guard<std::mutex> lock(prompt->mutex);
                    for (const auto& event : prompt->events) {
                        std::cout << std::format("   {}: {}\n", event.eventType, event.description);
                    }
                } else if (command == "state") {
                    std::lock_guard<std::mutex> lock(prompt->mutex);
                    std::cout << game::renderBoard(prompt->state);
                } else if (command.empty()) {
                    // An empty line only asks for a redraw.
                } else if (services::UdpCommandService::isStandardGameCommand(command)) {
                    auto sent = udpService.sendCommand(name, otpSeed, command);
                    if (!sent) {
                        std::cerr << std::format("   [!] {}\n", sent.error());
                    }
                } else {
                    std::cerr << "   [!] Unknown command. Type 'help'.\n";
                }
            }
        }

        {
            std::lock_guard<std::mutex> lock(prompt->mutex);
            prompt->stopping = true;
        }
        prompt->changed.notify_all();

        // Both threads are blocked on the network and on stdin; the process ends
        // right after this function returns, so they are left to finish on their own.
        input.detach();
        reader.detach();

        int status = 0;
        {
            std::lock_guard<std::mutex> lock(prompt->mutex);
            status = prompt->streamStatus;
        }

        // A stream that never ran must not look like a successful session.
        if (status != 200) {
            if (status == 404) {
                std::cerr << "   [!] There is no match with that id.\n";
            } else {
                std::cerr << std::format("   [!] The stream ended (HTTP {}).\n", status);
            }
            return 1;
        }

        return 0;
    }
```

Add the declarations to `kf.client/include/cli/CliApp.h`:

```cpp
        int runMatchPrompt(const std::string& name,
                           const std::string& otpSeed,
                           const std::string& matchId);
```

and the includes to `kf.client/src/cli/CliApp.cpp`:

```cpp
#include <condition_variable>
#include <mutex>
#include <queue>
#include <thread>
```

The UDP client is built exactly the way `executeSendCmd` builds it, so the prompt sends over the
same socket as the `send-cmd` command.

- [ ] **Step 3b: List the command in the usage text**

`kf.client/src/cli/CliApp.cpp` — `printUsage` lists every command. Add the new one next to
`watch`:

```cpp
        std::cerr << "  play    <name> <secret|jwt>                    Join the lobby and play from an interactive prompt\n";
```

and an example next to the `watch` one:

```cpp
        std::cerr << std::format("  {} play Alice s3cret\n", programName);
```

- [ ] **Step 4: Document the command**

In `kf.client/readme.md`, add to the command list:

```markdown
- `match <match_id>` — Print the board, the fighters and their hit points of a match
- `watch <match_id>` — Follow a live match: every event is printed and the board is redrawn
- `play <challenger_name> <secret|jwt>` — Join the lobby and play: the board is redrawn live while `move`, `hit_main`, `hit_off`, `turn left` and `turn right` are sent to the match
```

- [ ] **Step 5: Build the client**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
# `build-release` is already configured with the fetched dependencies (cpr,
# nlohmann_json); a fresh `-B build` would re-clone them.
cmake -S . -B build-release -DCMAKE_BUILD_TYPE=Release && cmake --build build-release -j
```

Expected: the build succeeds.

- [ ] **Step 6: Run the client's tests**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight/kf.client
./build-release/test_config && ./build-release/test_otp && ./build-release/test_udp
./build-release/test_board && ./build-release/test_models && ./build-release/test_sse
./build-release/test_match
```

Expected: all of them pass.

- [ ] **Step 7: Commit (only when the user asks)**

```bash
cd /Users/feor/projects/students/TOPAI/knights_fight
git add kf.client/include/cli/CliApp.h kf.client/src/cli/CliApp.cpp kf.client/readme.md
git commit -m "feat(client): play a match from an interactive prompt"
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

# 5. The client builds and its tests pass
cd ../kf.client && cmake -S . -B build-release -DCMAKE_BUILD_TYPE=Release && cmake --build build-release -j
./build-release/test_config && ./build-release/test_otp && ./build-release/test_udp \
    && ./build-release/test_board && ./build-release/test_models \
    && ./build-release/test_sse && ./build-release/test_match
```

Expected: the build succeeds, **28** engine tests pass, **246** API tests pass, the web UI
tests/lint/build are green, and the **seven** client test executables pass.

Then, with the API running, walk the manual scenario:

```bash
# Two challengers fight - the second one starts the match
./kf.client/build-release/kf_client ready Alice s3cret true
./kf.client/build-release/kf_client ready Bob s3cret true

# The board of that match
./kf.client/build-release/kf_client match <match-id>

# The live board and the events
./kf.client/build-release/kf_client watch <match-id>

# The web UI renderer
open http://localhost:5173/match/<match-id>
```

Expected: the board shows both fighters on their squares, the event feed narrates the turns, and
the board shrinks as the match goes on.

## Documentation

Update the two contract documents at the end of the work — they are part of the repository's
"three sources of truth":

- `readme.md`: the *Implemented endpoints* table gains the two new rows, and a **Match state and
  events** section describes the stream and the state endpoint.
- `AGENTS.md`: the *API contract as implemented* table gains the two rows, and the *Web UI* section
  notes that `/match/{id}` is a route of its own.

---

# Fix wave — the whole-branch review findings

The final whole-branch review of this feature returned **Needs fixes**. It reported four Important
findings and a handful of cosmetic ones; the ledger triaged the rest as known-and-accepted. This
section is the requirements for the **single** fix wave that follows. It is part of the plan: the
implementer works from this section, and the plan stays the source of truth.

Every finding below is reproduced from the review. Nothing else is in scope.

## F1 — The camelCase wire contract that both clients depend on is pinned by no test (Important)

The C++ client parses the state case-sensitively (`kf.client/include/models/MatchState.h` reads
`j.at("matchId")`, `j.at("hitPoints")`, …) and the web UI's TypeScript types are compile-time only.
The API's own contract tests deserialize with `PropertyNameCaseInsensitive = true`, so they would
still pass if the API started emitting `MatchId` / `HitPoints`. Nothing asserts the *raw* body, and
the web UI's `MatchPage.test.tsx` mocks the whole `@/entities/match` module — so its URL assertion
checks the mock's literal, not the production one.

**Fix, API side.** Add a test to `kf.api.Tests/EndpointContractTests.cs` that reads the **raw body**
of `GET api/match/{id}/state` and asserts the camelCase spelling is what goes over the wire:
the body contains `"matchId"` and does **not** contain `"MatchId"`. The same assertion must hold for
the first SSE frame of `GET api/match/{id}/stream` — read the raw `data:` line of the first frame
and assert it contains `"matchId"` and not `"MatchId"`.

**Fix, web UI side.** Add `kf.web_ui/src/entities/match/api.test.ts`. It must **not** mock the
`@/entities/match` module — that is exactly the mistake that made the existing assertion vacuous.
It must exercise the real `apiClient` from `@/shared/api/client` and assert the final URL.

The working recipe (verified in this repository — ky 2.x rejects a relative URL under jsdom, because
`new globalThis.Request('/api/...')` has no base outside a browser):

```ts
class FakeRequest {
    url: string;
    constructor(input: unknown, init?: RequestInit) {
        this.url = new URL(String(input), 'http://localhost/').toString();
        this.headers = new Headers(init?.headers);
    }
    clone() {
        return new FakeRequest(this.url);
    }
}
vi.stubGlobal('Request', FakeRequest);
vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify({ matchId: 'x' }), {
    status: 200,
    headers: { 'Content-Type': 'application/json' },
})));
```

With that stub in place, `await matchApi.getState('abc-123')` resolves through the real ky and the
stubbed fetch observes `http://localhost/api/match/abc-123/state`. Assert the URL ends with
`/api/match/<id>/state` and that `matchApi.streamUrl('<id>')` is exactly `/api/match/<id>/stream`.

## F2 — `SseClient::run()` discards cpr's error code, so a broken stream exits 0 and says nothing (Important)

`kf.client/src/http/SseClient.cpp` returns only `response.status_code`. Once the response headers
have arrived, cpr's `status_code` stays **200** even when the transfer is later aborted (libcurl
keeps the last `CURLINFO_RESPONSE_CODE`), and `response.error.message` — which does describe the
reset — is dropped. So a mid-stream reset prints nothing and the command exits **0**, which
contradicts `kf.client/readme.md` ("A stream that ends badly is reported and the command exits with
a non-zero code.").

**Fix.** `SseClient::run()` must report the transport error as well as the status. The suggested
signature is:

```cpp
[[nodiscard]] auto run() -> std::expected<int, std::string>;
```

— the `int` is the HTTP status (200 when the stream ran, 404 when there is no such match, 0 when the
server was never reached) and the `std::string` is the transport error message, empty when there was
none. `run()` becomes `[[nodiscard]]` (it exists for its return value).

cpr 1.10.5 fills `response.error` **only** from a curl error code, never from an HTTP status — a 404
arrives with `error.code == cpr::ErrorCode::OK` and `status_code == 404`. That distinction is what
keeps "no match with that id" apart from "the connection died".

**Failure rule** — in **both** `executeWatch` (`kf.client/src/cli/CliApp.cpp`) and the reader thread
of `runMatchPrompt`:

- status `404` → "There is no match with that id.", exit **1**;
- status other than `200` → "The stream ended (HTTP n)." plus the transport error message when there
  is one, exit **1**;
- status `200` **and** a transport error → the stream died mid-flight → the same error report and
  exit **1**. This is the case the review is about: a 200 that is not a success.

`runMatchPrompt` already tracks `streamEnded` so that a session the player ended with `quit` is not
mistaken for a broken stream — keep that distinction: a *clean* end (the player quit, the stream is
still running) is not a failure, a *transport error* is.

`kf.client/readme.md` must stay true after the change; if its wording no longer matches the
behaviour, fix the readme in the same wave.

## F3 — `play` detaches two threads that are still inside `std::cin` and libcurl when `main` returns (Important)

`kf.client/src/cli/CliApp.cpp` ends the prompt with `input.detach(); reader.detach();` and returns
immediately. At that moment the stdin thread is blocked inside `std::getline(std::cin, line)` and the
reader thread is blocked inside `curl_easy_perform`. `main` then returns, `std::exit` runs the static
destructors — including the `std::ios_base::Init` teardown that destroys `std::cin`'s filebuf and
`std::cout`'s — while the detached threads are still inside them. That is a data race and the
practical symptom is an occasional crash or hang when the player quits.

**Fix.** When the process ends, **no thread may be inside `std::cin`, `std::cout` or libcurl**.
Two acceptable routes:

1. **Terminate without running the static destructors.** Compute the exit code first (including the
   failure rule of F2), flush `std::cout` and `std::cerr`, then end the process with
   `std::quick_exit(code)` or `std::_Exit(code)`. A comment must explain why the destructors are
   skipped.
2. **Join both threads.** Make the stdin thread poll fd 0 with a timeout so it can observe the
   stopping flag and return, and interrupt the curl transfer so the reader thread can return. Then
   both threads are joined before the function returns — `detach()` must be gone.

Route 1 is the cheapest and the one to take unless route 2 is already half-built. Either way
`detach()` on those two threads must not survive the wave.

## F4 — Cosmetic: the defeated card's `bg-slate-50` is dead CSS

`kf.web_ui/src/widgets/match/MatchHud.tsx` puts `bg-slate-50` on the defeated card, but Tailwind v4
emits `bg-slate-50` before `bg-white`, so `bg-white` wins and the class never shows. Drop the dead
class — the defeated state stays visible through `opacity-70`, `border-slate-300` and the
"Defeated" label.

## F5 — Cosmetic: `role="grid"` with 400 direct children is an invalid ARIA grid

`kf.web_ui/src/widgets/match/Board.tsx` marks the grid `role="grid"` but has no `role="row"` and no
`role="gridcell"` — 400 direct children of a grid role. Either build the row structure, or drop the
grid role in favour of `role="img"` with an `aria-label` that describes the board. The `data-cell`
attributes the tests rely on must survive either way.

## F6 — Cosmetic: the bonus glyph under a fighter is invisible

`kf.web_ui/src/widgets/match/Board.tsx` absolutely positions the bonus glyph *behind* the opaque
fighter token, so in the browser the glyph is hidden — the DOM assertions pass, the screen shows
nothing. Render the glyph where it can be seen (beside or over the token, or offset from it) while
keeping the `data-bonus` / `data-dimmed` attributes and the `title` tooltip.

## F7 — A pre-existing clock-dependent flake in the newcomers test

Found while running the fix wave's verification: `bun run test` fails in
`kf.web_ui/src/widgets/newcomers/NewcomersWidget.test.tsx` with

```
expect(container.textContent).not.toContain('Knight_15');
```

The assertion is on the **concatenated** text of the whole panel. Each list item
renders the name and the registration time in two sibling elements
(`kf.web_ui/src/widgets/newcomers/NewcomersList.tsx`), so the text of the item
named `Knight_1` is `Knight_1` followed by the time — and when the local clock
is in the 5 o'clock hour the time starts with `5`, so the concatenation reads
`Knight_15:38:09 AM` and the substring `Knight_15` is found. The test fails
once a day, in the 5 AM and 5 PM hours, and passes the rest of the time.

This has nothing to do with the match feature; it is a pre-existing defect that
only shows up at a certain time of day, and it breaks the "the web UI is green"
gate. Fix it in this wave: assert on the **name element** of each list item
rather than on the concatenated text of the panel, so the assertion cannot see
the time at all.

## Fix-wave verification

```bash
# The API is green
dotnet build knights_fight.slnx
dotnet test kf.api.Tests

# The web UI is green
cd kf.web_ui && bun run test && bun run lint && bun run build

# The client builds and its tests pass
cd ../kf.client && cmake --build build-release -j
./build-release/test_config && ./build-release/test_otp && ./build-release/test_udp \
    && ./build-release/test_board && ./build-release/test_models \
    && ./build-release/test_sse && ./build-release/test_match
```

The engine is not touched by this wave: `kf.game.Tests` stays at **28** passing tests.
