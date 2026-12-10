using KnightFight.Api.Infrastructure.Services;
using KnightFight.Game.Common;
using KnightFight.Game.Engine;
using KnightFight.Game.Management;
using Xunit;

namespace KnightFight.Api.Tests.Infrastructure.Services;

/// <summary>
/// Behaviour tests for <see cref="LobbyMatchService"/> - the piece that turns the ready
/// set into running matches.
/// </summary>
public class LobbyMatchServiceTests
{
    private readonly IOtpSeedsProvider _seeds = new OtpSeedsProvider(TimeSpan.FromMinutes(5));
    private readonly MutableTimeProvider _time = new(DateTimeOffset.UtcNow);
    private readonly GameManager _games;
    private readonly LobbyMatchService _service;

    public LobbyMatchServiceTests()
    {
        _games = new GameManager(_time);
        _service = new LobbyMatchService(_seeds, new Matchmaker(), _games, timeProvider: _time);
    }

    [Fact]
    public async Task FourPlayerQueueStartsExactlyOnceAndExcludesRanked()
    {
        var names = new[] { "Alice", "Bob", "Carol", "Dan" };
        foreach (var name in names)
            await _seeds.ForceAdd(name, $"SEED-{name}");
        for (var index = 0; index < 3; index++)
        {
            Assert.Equal(202, (await _service.QueueFreeForAllAsync(names[index], true)).Status);
            _time.Advance(TimeSpan.FromSeconds(1));
        }
        Assert.Equal(409, await _service.SetRankedReadyAsync("Alice", true));
        Assert.Empty(_games.GetAllGames());
        var starts = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => _service.QueueFreeForAllAsync("Dan", true)));
        var match = Assert.Single(_games.GetAllGames());
        Assert.All(starts, start => Assert.Equal(match.Id, start.Match?.Id));
        Assert.Equal(names, match.Fighters.Select(fighter => fighter.Id));
    }

    [Fact]
    public async Task TryStartMatches_OneReadyPlayer_StartsNothing()
    {
        await Ready("Alice");

        var outcome = await _service.TryStartMatchesAsync();

        Assert.Empty(outcome.StartedMatches);
        Assert.Empty(_games.GetAllGames());
    }

    [Fact]
    public async Task TryStartMatches_TwoReadyPlayers_StartsOneMatch()
    {
        await Ready("Alice");
        await Ready("Bob");

        var outcome = await _service.TryStartMatchesAsync();

        var match = Assert.Single(outcome.StartedMatches);
        Assert.Equal("Alice", match.Challenger1);
        Assert.Equal("Bob", match.Challenger2);
        Assert.Equal("InProgress", match.Status);
        Assert.Single(_games.GetAllGames());
    }

    [Fact]
    public async Task TryStartMatches_TwoReadyPlayers_PutsThemInTheSameGame()
    {
        await Ready("Alice");
        await Ready("Bob");

        var outcome = await _service.TryStartMatchesAsync();

        var game = Assert.Single(_games.GetAllGames());
        Assert.True(game.HasChallenger("Alice"));
        Assert.True(game.HasChallenger("Bob"));
        Assert.NotNull(outcome.ForPlayer("Alice"));
        Assert.Equal("Bob", outcome.OpponentFor("Alice"));
        Assert.Equal("Alice", outcome.OpponentFor("Bob"));
    }

    [Fact]
    public async Task TryStartMatches_FourReadyPlayers_StartsTwoMatches()
    {
        await Ready("Alice");
        await Ready("Bob");
        await Ready("Carol");
        await Ready("Dave");

        var outcome = await _service.TryStartMatchesAsync();

        Assert.Equal(2, outcome.StartedMatches.Count);
        Assert.Equal(2, _games.GetAllGames().Count);
    }

    [Fact]
    public async Task TryStartMatches_ThreeReadyPlayers_LeavesTheNewestWaiting()
    {
        await Ready("Alice");
        await Ready("Bob");
        await Ready("Carol");

        var outcome = await _service.TryStartMatchesAsync();

        Assert.Single(outcome.StartedMatches);

        var lobby = await _seeds.GetLobbyUsers();
        var stillReady = Assert.Single(lobby, u => u.IsReady);
        Assert.Equal("Carol", stillReady.Name);
    }

    [Fact]
    public async Task TryStartMatches_AfterAMatch_ThePairIsNoLongerReady()
    {
        await Ready("Alice");
        await Ready("Bob");

        await _service.TryStartMatchesAsync();

        var lobby = await _seeds.GetLobbyUsers();
        Assert.DoesNotContain(lobby, u => u.IsReady);
    }

    [Fact]
    public async Task TryStartMatches_CalledAgain_StartsNothingNew()
    {
        await Ready("Alice");
        await Ready("Bob");

        await _service.TryStartMatchesAsync();
        var second = await _service.TryStartMatchesAsync();

        Assert.Empty(second.StartedMatches);
        Assert.Single(_games.GetAllGames());
    }

    [Fact]
    public async Task TryStartMatches_ConcurrentCalls_StartExactlyOneMatch()
    {
        // Two players pressing "ready" at the same moment must not create the same fight twice.
        await Ready("Alice");
        await Ready("Bob");

        var outcomes = await Task.WhenAll(
            Task.Run(() => _service.TryStartMatchesAsync()),
            Task.Run(() => _service.TryStartMatchesAsync()));

        Assert.Single(_games.GetAllGames());
        Assert.Single(outcomes.SelectMany(o => o.StartedMatches));
    }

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

    [Fact]
    public async Task TryStartMatches_DoesNotRematchARecentlyFinishedPlayer()
    {
        var game = _games.CreateGame("Alice", "Bob", config: new GameConfig
        {
            Fighter1StartPosition = new Position(0, 0),
            Fighter2StartPosition = new Position(18, 18),
            InitialBounds = new BoardBounds(0, 1, 0, 1),
            InitialFighterHp = 1
        });
        _games.TickGame(game.Id);
        Assert.Equal(GameStatus.Finished, game.Status);

        await Ready("Alice");
        await Ready("Carol");

        var outcome = await _service.TryStartMatchesAsync();

        Assert.Empty(outcome.StartedMatches);
        Assert.DoesNotContain(_games.GetAllGames(), g => g.Status == GameStatus.InProgress);
        var lobby = await _seeds.GetLobbyUsers();
        Assert.Contains(lobby, u => u.Name == "Alice" && u.IsReady);

        _time.Advance(TimeSpan.FromSeconds(9));
        Assert.Empty((await _service.TryStartMatchesAsync()).StartedMatches);

        var eligibleAt = game.RematchEligibleAt("Alice");
        foreach (var name in new[] { "Alice", "Bob" })
        {
            var deadline = game.RematchEligibleAt(name);
            Assert.NotNull(deadline);
            Assert.InRange(deadline.Value - game.FinishedAt!.Value,
                TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20));
        }
        _time.Advance(eligibleAt!.Value - _time.GetUtcNow().UtcDateTime - TimeSpan.FromTicks(1));
        Assert.Empty((await _service.TryStartMatchesAsync()).StartedMatches);

        _time.Advance(TimeSpan.FromTicks(1));
        var afterCooldown = await _service.TryStartMatchesAsync();
        Assert.Single(afterCooldown.StartedMatches);
    }

    private async Task Ready(string name)
    {
        await _seeds.ForceAdd(name, $"SEED-{name}");
        var result = await _seeds.SetReady(name, true);
        Assert.True(result.IsSuccess);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RankedMatchmaking_WaitsOneMinuteForTheSameOpponent(bool hasAlternative)
    {
        var game = _games.CreateGame("Alice", "Bob", config: new GameConfig
        {
            Fighter1StartPosition = new Position(0, 0),
            Fighter2StartPosition = new Position(18, 18),
            InitialBounds = new BoardBounds(0, 1, 0, 1),
            InitialFighterHp = 1
        });
        _games.TickGame(game.Id);
        Assert.Equal(GameStatus.Finished, game.Status);
        _time.Advance(TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(1));
        await Ready("Alice");
        await Ready("Bob");

        Assert.Empty((await _service.TryStartMatchesAsync()).StartedMatches);
        if (hasAlternative)
        {
            await Ready("Carol");
            Assert.Equal("Carol", (await _service.TryStartMatchesAsync()).OpponentFor("Alice"));
        }
        else
        {
            _time.Advance(TimeSpan.FromTicks(1));
            Assert.Equal("Bob", (await _service.TryStartMatchesAsync()).OpponentFor("Alice"));
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan amount) => _now += amount;
    }
}
