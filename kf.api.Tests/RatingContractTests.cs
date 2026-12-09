using System.Net;
using System.Net.Http.Json;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KnightFight.Api.Tests;

public sealed class RatingContractTests
{
    private static readonly DateTime Today = new(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task AdditionalLaddersDoNotUseRankedHistory()
    {
        await using var factory = new RatingFactory();
        using var client = factory.CreateClient();
        await Seed(factory);
        foreach (var ladder in new[] { "duels", "4ffa" })
        {
            var history = await client.GetFromJsonAsync<RatingHistoryResponse>($"/api/challenger/1/rating?ladder={ladder}");
            Assert.Equal(1000, history!.Rating);
            Assert.Equal(0, history.RatedGames);
            var leaderboard = await client.GetFromJsonAsync<List<RankedChallengerResponse>>($"/api/leaderboard?ladder={ladder}");
            Assert.All(leaderboard!, row => Assert.Null(row.Rank));
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/leaderboard?ladder=invalid")).StatusCode);
    }

    [Fact]
    public async Task MatchmakingUsesRecordedEloAndStartingRatingForNewcomers()
    {
        await using var factory = new RatingFactory();
        using var client = factory.CreateClient();
        await Seed(factory);

        var seeds = factory.Services.GetRequiredService<IOtpSeedsProvider>();
        foreach (var name in new[] { "Alpha", "Beta", "Fresh" })
        {
            await seeds.ForceAdd(name, $"SEED-{name}");
            Assert.True((await seeds.SetReady(name, true)).IsSuccess);
        }

        var matchmaking = factory.Services.GetRequiredService<ILobbyMatchService>();
        var outcome = await matchmaking.TryStartMatchesAsync();

        Assert.Single(outcome.StartedMatches);
        Assert.NotNull(outcome.OpponentFor("Fresh"));
    }

    [Fact]
    public async Task NewResultRefreshesCachedRatingsAndCombinesMatchesOnTheSameUtcDay()
    {
        await using var factory = new RatingFactory();
        using var client = factory.CreateClient();
        await Seed(factory);
        var initial = await client.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/1/rating?days=5");
        Assert.Equal(1016, initial!.Rating);
        await factory.SeedDatabaseAsync(db => AddMatch(db, Today.AddDays(-3).AddHours(1), 1, 2, 2));
        factory.Services.GetRequiredService<FixedTime>().Advance(TimeSpan.FromSeconds(6));
        var refreshed = await client.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/1/rating?days=5");
        Assert.Equal(2, refreshed!.RatedGames);
        Assert.Equal(999, refreshed.Rating);
        Assert.Equal(2, refreshed.Days[1].Games);
        Assert.Equal(-1, refreshed.Days[1].Change);
        Assert.Equal(999, refreshed.Days[^1].Rating);
        var rows = await client.GetFromJsonAsync<List<RankedChallengerResponse>>("/api/leaderboard");
        Assert.Equal(refreshed.Rating, rows!.Single(row => row.Id == 1).Rating);
    }

    [Fact]
    public async Task EloRanksResultsInsteadOfLifetimeVolumeAndPreservesPointsView()
    {
        await using var factory = new RatingFactory();
        using var client = factory.CreateClient();
        await Seed(factory);
        var rows = await client.GetFromJsonAsync<List<RankedChallengerResponse>>("/api/leaderboard");
        Assert.NotNull(rows);
        Assert.Equal(new[] { "Alpha", "Beta", "Fresh" }, rows.Select(row => row.Name));
        Assert.Equal(1016, rows[0].Rating);
        Assert.Equal(984, rows[1].Rating);
        Assert.Equal(16, rows[0].Change7Days);
        Assert.True(rows[0].IsProvisional);
        Assert.Equal(1, rows[0].UniqueOpponents);
        Assert.Null(rows[2].Rank);
        Assert.Equal(1000, rows[2].Rating);
        Assert.Equal("Win", Assert.Single(rows[0].RecentResults!).Result);
        Assert.Equal("Loss", Assert.Single(rows[1].RecentResults!).Result);
        Assert.Equal(1, rows[0].Rank);
        Assert.Equal(2, rows[1].Rank);
        var points = await client.GetFromJsonAsync<List<RankedChallengerResponse>>("/api/leaderboard?sort=points");
        Assert.Equal("Beta", points![0].Name);
        Assert.Equal(300, points[0].Score);
        var search = await client.GetFromJsonAsync<List<RankedChallengerResponse>>("/api/leaderboard?search=bEt&limit=1");
        Assert.Equal(2, Assert.Single(search!).Rank);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/leaderboard?sort=invalid")).StatusCode);
    }

    [Fact]
    public async Task DailyHistoryCarriesRatingsAcrossIdleDaysAndAgreesWithLeaderboard()
    {
        await using var factory = new RatingFactory();
        using var client = factory.CreateClient();
        await Seed(factory);
        var history = await client.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/1/rating?days=5");
        Assert.NotNull(history);
        Assert.Equal("UTC", history.Timezone);
        Assert.Equal("matchStartedAt", history.DateBasis);
        Assert.Equal(new[] { 1000, 1016, 1016, 1016, 1016 }, history.Days.Select(day => day.Rating));
        Assert.Equal(new[] { 0, 16, 0, 0, 0 }, history.Days.Select(day => day.Change));
        Assert.Equal(new[] { 0, 1, 0, 0, 0 }, history.Days.Select(day => day.Games));
        Assert.Equal(new DateOnly(2026, 12, 7), history.Days[^1].Date);
        Assert.Equal(history.Rating, history.Days[^1].Rating);
        var narrow = await client.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/1/rating?days=1");
        Assert.Equal(new DailyRatingDto(new DateOnly(2026, 12, 7), 1016, 0, 0), Assert.Single(narrow!.Days));
        var newcomer = await client.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/3/rating?days=0");
        Assert.Equal(1000, Assert.Single(newcomer!.Days).Rating);
        Assert.Equal(0, newcomer.RatedGames);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/challenger/999/rating")).StatusCode);
    }

    [Fact]
    public async Task DrawAgainstStrongerOpponentTransfersRatingAndCompletesConfiguredPlacements()
    {
        await using var factory = new RatingFactory();
        using var client = factory.CreateClient();
        await Seed(factory, addDraw: true);
        var first = await client.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/1/rating?days=5");
        var second = await client.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/2/rating?days=5");
        Assert.Equal(1015, first!.Rating);
        Assert.Equal(985, second!.Rating);
        Assert.Equal(-1, first.Days[^2].Change);
        Assert.Equal(1, second.Days[^2].Change);
        Assert.False(first.IsProvisional);
        Assert.Equal(2, first.RatedGames);
        Assert.Equal(2, first.PlacementMatches);
        Assert.Equal(1, first.PlacementOpponents);
        Assert.Equal(2000, first.Rating + second.Rating);
    }

    private static Task Seed(CustomWebApplicationFactory factory, bool addDraw = false) => factory.SeedDatabaseAsync(db =>
    {
        db.Challengers.AddRange(
            new ChallengerModel { Id = 1, ChallengerName = "Alpha", Secret = "hash", Wins = 1 },
            new ChallengerModel { Id = 2, ChallengerName = "Beta", Secret = "hash", Wins = 100 },
            new ChallengerModel { Id = 3, ChallengerName = "Fresh", Secret = "hash" });
        AddMatch(db, Today.AddDays(-3), 1, 2, 1);
        if (addDraw) AddMatch(db, Today.AddDays(-1), 1, 2, 0);
        AddMatch(db, Today.AddDays(-2), 1, 2, 2, MatchLifecycle.Interrupted);
        AddMatch(db, Today.AddDays(-2), 1, null, 2);
        AddMatch(db, Today.AddDays(-2), 1, 1, 2);
    });

    [Fact]
    public async Task NewDuelsHaveIndependentRatingsAndADailyPairCap()
    {
        await using var factory = new RatingFactory();
        using var client = factory.CreateClient();
        await Seed(factory);
        await factory.SeedDatabaseAsync(db =>
        {
            for (var index = 0; index < 4; index++)
                AddMatch(db, Today.AddDays(-2).AddHours(index), 1, 2, 1, ladder: "duels");
        });
        var rows = await client.GetFromJsonAsync<List<RankedChallengerResponse>>("/api/leaderboard?ladder=duels");
        Assert.Equal(1, rows!.Single(row => row.Id == 1).Rank);
        Assert.Equal(3, rows!.Single(row => row.Id == 1).RatedGames);
        Assert.Equal(3, rows!.Single(row => row.Id == 2).RatedGames);
        var ranked = await client.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/1/rating");
        Assert.Equal(1, ranked!.RatedGames);
        Assert.Equal(1016, ranked.Rating);
    }

    private static void AddMatch(KfContext db, DateTime date, long first, long? second, int outcome,
        MatchLifecycle lifecycle = MatchLifecycle.Finished, string? ladder = null)
    {
        var matchId = Guid.NewGuid();
        db.Matches.Add(new PersistedMatch { Id = matchId, StartedAt = date, Lifecycle = lifecycle,
            IsUnranked = ladder is not null, AdditionalLadder = ladder });
        db.MatchParticipants.AddRange(
            new MatchParticipant { MatchId = matchId, Slot = 1, ChallengerId = first, FighterId = "first", DisplayName = "First" },
            new MatchParticipant { MatchId = matchId, Slot = 2, ChallengerId = second, FighterId = "second", DisplayName = "Second" });
        db.MatchTurns.Add(new MatchTurn { MatchId = matchId, TurnNumber = 1, PayloadVersion = 1, PayloadJson = "{}" });
        db.MatchResults.Add(new MatchResult { MatchId = matchId, TerminalTurnNumber = 1, Outcome = outcome });
    }

    private sealed class RatingFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Rating:PlacementMatches"] = "2", ["Rating:PlacementOpponents"] = "1"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<FixedTime>();
                services.AddSingleton<TimeProvider>(provider => provider.GetRequiredService<FixedTime>());
            });
        }
    }

    private sealed class FixedTime : TimeProvider
    {
        private DateTimeOffset _now = new(Today);
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now += duration;
    }
}
