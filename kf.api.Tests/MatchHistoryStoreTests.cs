using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;
using KnightFight.Game.Engine;
using KnightFight.Game.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace KnightFight.Api.Tests;

public class MatchHistoryStoreTests
{
    [Fact]
    public async Task PersistsFourFighterFramesAndWinningSlotWithoutDuelCredit()
    {
        var options = new DbContextOptionsBuilder<KfContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var factory = new Factory(options);
        var store = new MatchHistoryStore(factory);
        var game = new Game.Engine.Game([new("Alice"), new("Bob"), new("Carol"), new("Dan")],
            config: new GameConfig { TurnsPerShrink = 1, InitialFighterHp = 1 });
        await store.StartMatchAsync(MatchMapper.ToDto(game.CreateSnapshot()), game.StartedAt);
        Assert.Equal(4, (await store.GetStateAsync(game.Id))!.Fighters!.Count);
        for (var slot = 0; slot < 3; slot++) game.Fighters[slot].Position = new Position(0, slot);
        var turn = game.CalculateTurn();
        var state = MatchMapper.ToDto(turn.StateAfterTurn);
        var frame = new MatchEventFrameDto(state.MatchId, "turn", state.TurnNumber, turn.Events.Select(MatchMapper.ToDto).ToArray(), state);
        await store.SaveTurnAsync(frame, game.StartedAt);
        await store.SaveTurnAsync(frame, game.StartedAt);
        var replay = Assert.Single(await store.GetHistoryAsync(game.Id));
        Assert.Equal("Dan", replay.State.WinnerId);
        Assert.Equal(new[] { 2, 2, 2, 1 }, replay.State.Placements!.Select(placement => placement.Place));
        await using var db = factory.CreateDbContext();
        Assert.Equal(4, await db.MatchParticipants.CountAsync());
        var result = await db.MatchResults.SingleAsync();
        Assert.Equal(4, result.Outcome);
        Assert.Null(result.Fighter1CreditedId);
    }

    [Fact]
    public async Task TurnClockRetriesFailedWritesAndKeepsTicking()
    {
        var options = new DbContextOptionsBuilder<KfContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var factory = new FailingFactory(options);
        var store = new MatchHistoryStore(factory);
        var manager = new GameManager();
        var game = manager.CreateGame("alice", "bob");
        using var clock = new TurnService(manager, new MatchEventBroker(), store,
            NullLogger<TurnService>.Instance, new ConfigurationBuilder().AddInMemoryCollection(
                new Dictionary<string, string?> { ["TurnSettings:IntervalMs"] = "50" }).Build());
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var running = clock.RunTurnsAsync(cts.Token);
        try
        {
            while ((await store.GetHistoryAsync(game.Id)).Count < 2)
                await Task.Delay(20, cts.Token);
            Assert.True(factory.Failed);
            Assert.Equal(1, (await store.GetHistoryAsync(game.Id))[0].TurnNumber);
        }
        finally
        {
            cts.Cancel();
            await running;
        }
    }
    [Fact]
    public async Task StoresOrderedFramesAndRecoversLatestMatchAcrossInstances()
    {
        var options = new DbContextOptionsBuilder<KfContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var factory = new Factory(options);
        var store = new MatchHistoryStore(factory);
        var id = Guid.NewGuid();
        var start = DateTime.UtcNow;
        var first = Frame(id, 1, "InProgress");
        var last = Frame(id, 2, "Finished");
        await store.SaveTurnAsync(first, start);
        await store.SaveTurnAsync(last, start);

        var recovered = new MatchHistoryStore(factory);
        var history = await recovered.GetHistoryAsync(id);
        Assert.Equal(new[] { 1, 2 }, history.Select(f => f.TurnNumber));
        Assert.Equal("hit", history[1].Events[0].Description);
        Assert.Equal("Finished", (await recovered.GetStateAsync(id))!.Status);
        var match = await recovered.GetMatchAsync(id);
        Assert.Equal("Alice", match!.Challenger1);
        Assert.Equal("Bob", match.Challenger2);
        Assert.Equal(start, match.StartedAt);
        Assert.Equal("Finished", Assert.Single(await recovered.GetMatchesAsync()).Status);
        Assert.Empty(await recovered.GetHistoryAsync(Guid.NewGuid()));
        Assert.Null(await recovered.GetMatchAsync(Guid.NewGuid()));
        Assert.Null(await recovered.GetStateAsync(Guid.NewGuid()));
    }

    [Theory]
    [InlineData("Fighter1", 1)]
    [InlineData("Fighter2", 2)]
    [InlineData("Draw", 0)]
    public async Task FinishedFrameUpdatesChallengersAndRecordsItemsExactlyOnce(string winner, int outcome)
    {
        var options = new DbContextOptionsBuilder<KfContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var factory = new Factory(options);
        await using (var seed = factory.CreateDbContext())
        {
            seed.Challengers.AddRange(
                new ChallengerModel { ChallengerName = "Alice", Secret = "a" },
                new ChallengerModel { ChallengerName = "Bob", Secret = "b" });
            await seed.SaveChangesAsync();
        }

        var store = new MatchHistoryStore(factory);
        var id = Guid.NewGuid();
        var pos = new PositionDto(1, 2);
        FighterStateDto Fighter(string name, string weapon, string offhand, params string[] bonuses) =>
            new(name, name, pos, "North", 10, 10, true, false, weapon, offhand, bonuses, 0);
        var state = new MatchStateDto(id.ToString(), "Finished", winner, 1, pos, pos,
            Fighter("Alice", "Sword", "Shield", "Haste", "Haste"),
            Fighter("Bob", "Axe", "None", "Poison"), []);
        var frame = new MatchEventFrameDto(id.ToString(), "turn", 1, [new MatchEventDto("Attack", "hit", "Alice", pos, 3)], state);

        // The same final frame is written twice: a retry must not score the fight twice.
        await store.SaveTurnAsync(frame, DateTime.UtcNow);
        await store.SaveTurnAsync(frame, DateTime.UtcNow);

        await using var read = factory.CreateDbContext();
        var alice = await read.Challengers.SingleAsync(c => c.ChallengerName == "Alice");
        var bob = await read.Challengers.SingleAsync(c => c.ChallengerName == "Bob");
        Assert.Equal(outcome == 1 ? 1 : 0, alice.Wins);
        Assert.Equal(outcome == 2 ? 1 : 0, alice.Loses);
        Assert.Equal(outcome == 0 ? 1 : 0, alice.Draws);
        Assert.Equal(outcome == 2 ? 1 : 0, bob.Wins);
        Assert.Equal(outcome == 1 ? 1 : 0, bob.Loses);
        Assert.Equal(outcome == 0 ? 1 : 0, bob.Draws);
        Assert.Equal(outcome, (await read.MatchResults.SingleAsync()).Outcome);

        var uses = await read.MatchItemUses.OrderBy(use => use.FighterSlot)
            .ThenBy(use => use.Category).ThenBy(use => use.ItemName).ToListAsync();
        Assert.Equal(6, uses.Count);
        Assert.Contains(uses, use => use.FighterSlot == 1 && use.Category == MatchItemCategory.Weapon && use.ItemName == "Sword");
        Assert.Contains(uses, use => use.FighterSlot == 1 && use.Category == MatchItemCategory.Offhand && use.ItemName == "Shield");
        Assert.Contains(uses, use => use.FighterSlot == 1 && use.Category == MatchItemCategory.Bonus && use.ItemName == "Haste");
        Assert.Contains(uses, use => use.FighterSlot == 2 && use.Category == MatchItemCategory.Weapon && use.ItemName == "Axe");
        Assert.Contains(uses, use => use.FighterSlot == 2 && use.Category == MatchItemCategory.Offhand && use.ItemName == "None");
        Assert.Contains(uses, use => use.FighterSlot == 2 && use.Category == MatchItemCategory.Bonus && use.ItemName == "Poison");
    }

    [Fact]
    public async Task CompletedMatchCountsEveryCollectedBonusForItsCollector()
    {
        var options = new DbContextOptionsBuilder<KfContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var factory = new Factory(options);
        var store = new MatchHistoryStore(factory);
        var id = Guid.NewGuid();
        var start = DateTime.UtcNow;
        var firstTurn = Frame(id, 1, "InProgress");
        var types = Enum.GetNames<KnightFight.Game.Bonuses.BonusType>();
        var bonuses = types.Select((type, index) =>
            new BonusStateDto(Guid.NewGuid(), type, new PositionDto(index, 2), 1, true, false)).ToArray();
        var pickups = bonuses.Select(bonus => new MatchEventDto(
            "BonusCollected", $"Alice picked up {bonus.Type}", "Alice", bonus.Position, null)).ToArray();
        await store.SaveTurnAsync(firstTurn with
        {
            State = firstTurn.State with { Bonuses = bonuses },
            Events = [.. pickups, new("BonusBoltApplied", "Bob struck by bolt", "Bob", null, 1)]
        }, start);

        var finalTurn = Frame(id, 2, "Finished");
        await store.SaveTurnAsync(finalTurn with
        {
            State = finalTurn.State with
            {
                Bonuses = bonuses,
                Fighter1 = finalTurn.State.Fighter1 with { ActiveBonuses = ["Horse", "Reverse", "Ring"] }
            },
            Events = [pickups[0]]
        }, start);

        await using var db = factory.CreateDbContext();
        var uses = await db.MatchItemUses.Where(use => use.Category == MatchItemCategory.Bonus).ToListAsync();
        Assert.All(uses, use => Assert.Equal(1, use.FighterSlot));
        Assert.Equal(types.Order(), uses.Select(use => use.ItemName).Order());
    }

    [Fact]
    public async Task StartupImportPreservesHistoryAndScoresAcrossRuns()
    {
        var options = new DbContextOptionsBuilder<KfContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var factory = new Factory(options);
        var id = Guid.NewGuid();
        var start = DateTime.UtcNow;
        await using (var db = factory.CreateDbContext())
        {
            db.Challengers.Add(new ChallengerModel { ChallengerName = "Alice", Secret = "fixture", Wins = 7 });
            foreach (var frame in new[] { Frame(id, 1, "InProgress"), Frame(id, 3, "Finished") })
            {
                db.StoredMatchTurns.Add(new StoredMatchTurn
                {
                    MatchId = id,
                    TurnNumber = frame.TurnNumber,
                    StartedAt = start,
                    FrameJson = System.Text.Json.JsonSerializer.Serialize(frame, AppJsonContext.Default.MatchEventFrameDto)
                });
            }

            await db.SaveChangesAsync();
        }

        var importer = new LegacyMatchImporter(options, TextWriter.Null);
        Assert.Equal(0, await importer.RunAsync(true, includeImported: false));
        Assert.Equal(0, await importer.RunAsync(true, includeImported: false));

        var history = new MatchHistoryStore(factory);
        Assert.Equal(new[] { 1, 3 }, (await history.GetHistoryAsync(id)).Select(frame => frame.TurnNumber));
        Assert.Equal("draw", Assert.Single(await history.GetRecentResultsAsync(10)).Outcome);
        await using var read = factory.CreateDbContext();
        Assert.Equal(7, (await read.Challengers.SingleAsync()).Wins);
        Assert.Single(read.MatchResults);
        Assert.Equal(4, read.MatchItemUses.Count());
        Assert.Equal(2, read.StoredMatchTurns.Count());
    }

    [Fact]
    public async Task StartupImportBackfillsExistingNormalizedMatchesIdempotently()
    {
        var options = new DbContextOptionsBuilder<KfContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var factory = new Factory(options);
        var id = Guid.NewGuid();
        var start = DateTime.UtcNow;
        var frame = Frame(id, 1, "Finished");
        await using (var seed = factory.CreateDbContext())
        {
            seed.Matches.Add(new PersistedMatch
            {
                Id = id,
                StartedAt = start,
                Lifecycle = MatchLifecycle.Finished,
                LatestTurnNumber = 1
            });
            seed.MatchParticipants.AddRange(
                new MatchParticipant { MatchId = id, Slot = 1, FighterId = "Alice", DisplayName = "Alice" },
                new MatchParticipant { MatchId = id, Slot = 2, FighterId = "Bob", DisplayName = "Bob" });
            seed.MatchTurns.Add(new MatchTurn
            {
                MatchId = id,
                TurnNumber = 1,
                PayloadVersion = 1,
                PayloadJson = LegacyMatchImporter.Encode(frame)
            });
            seed.MatchResults.Add(new MatchResult { MatchId = id, TerminalTurnNumber = 1, Outcome = 0 });
            await seed.SaveChangesAsync();
        }

        var importer = new LegacyMatchImporter(options, TextWriter.Null);
        Assert.Equal(0, await importer.RunAsync(true, includeImported: false));
        await using (var read = factory.CreateDbContext())
            Assert.Equal(4, await read.MatchItemUses.CountAsync());
        Assert.Equal(0, await importer.RunAsync(true, includeImported: false));
        await using (var read = factory.CreateDbContext())
            Assert.Equal(4, await read.MatchItemUses.CountAsync());
    }

    [Fact]
    public async Task ConflictingRetryDoesNotReplaceCommittedTurn()
    {
        var options = new DbContextOptionsBuilder<KfContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var store = new MatchHistoryStore(new Factory(options));
        var id = Guid.NewGuid();
        var start = DateTime.UtcNow;
        var frame = Frame(id, 1, "InProgress");
        await store.SaveTurnAsync(frame, start);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.SaveTurnAsync(frame with { Events = [] }, start));
        Assert.Single(Assert.Single(await store.GetHistoryAsync(id)).Events);
    }

    private static MatchEventFrameDto Frame(Guid id, int turn, string status)
    {
        var pos = new PositionDto(1, 2);
        FighterStateDto Fighter(string name) => new(name, name, pos, "North", 10, 10, true, false, "Sword", "None", [], 0);
        var state = new MatchStateDto(id.ToString(), status, status == "Finished" ? "Draw" : "None", turn, pos, pos, Fighter("Alice"), Fighter("Bob"), []);
        return new MatchEventFrameDto(id.ToString(), "turn", turn, [new MatchEventDto("Attack", "hit", "Alice", pos, 3)], state);
    }

    private sealed class Factory(DbContextOptions<KfContext> options) : IDbContextFactory<KfContext>
    {
        public KfContext CreateDbContext() => new(options);
    }

    private sealed class FailingFactory(DbContextOptions<KfContext> options) : IDbContextFactory<KfContext>
    {
        public bool Failed { get; private set; }
        public KfContext CreateDbContext() => new FailingContext(options, this);

        private sealed class FailingContext(DbContextOptions<KfContext> options, FailingFactory owner) : KfContext(options)
        {
            public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            {
                if (!owner.Failed)
                {
                    owner.Failed = true;
                    throw new InvalidOperationException("Transient database failure");
                }
                return base.SaveChangesAsync(cancellationToken);
            }
        }
    }
}
