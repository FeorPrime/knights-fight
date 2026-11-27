using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace KnightFight.Api.Tests;

public class MatchHistoryStoreTests
{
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
        await store.SaveTurnAsync(last, start);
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

    private static MatchEventFrameDto Frame(Guid id, int turn, string status)
    {
        var pos = new PositionDto(1, 2);
        FighterStateDto Fighter(string name) => new(name, name, pos, "North", 10, 10, true, false, "Sword", "None", [], 0);
        var state = new MatchStateDto(id.ToString(), status, "None", turn, pos, pos, Fighter("Alice"), Fighter("Bob"), []);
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