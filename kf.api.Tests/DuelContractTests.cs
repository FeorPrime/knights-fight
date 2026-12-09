using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;
using Microsoft.Extensions.DependencyInjection;

namespace KnightFight.Api.Tests;

public class DuelContractTests(CustomWebApplicationFactory factory) : IClassFixture<CustomWebApplicationFactory>
{
    [Fact]
    public async Task ListIsPublicAndWritesRequireAuthentication()
    {
        await using var isolated = new CustomWebApplicationFactory();
        using var client = isolated.CreateClient();
        Assert.Equal("[]", await client.GetStringAsync("/api/duel"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/duel", null)).StatusCode);
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/duel/{id}/join", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/duel/{id}/wait", null)).StatusCode);
    }

    [Fact]
    public async Task TimeoutKeepsDuelOpenAndOnlyOneJoinerGetsAnUnrankedMatch()
    {
        using var host = await ChallengerAsync("DuelHost", 201);
        using var first = await ChallengerAsync("DuelFirst", 202);
        using var second = await ChallengerAsync("DuelSecond", 203);
        using var reader = factory.CreateClient();

        var opened = await OpenAsync(host);
        Assert.Equal(opened, Assert.Single((await reader.GetFromJsonAsync<OpenDuelResponse[]>("/api/duel"))!, row => row.Id == opened.Id));
        Assert.Equal(HttpStatusCode.Conflict, (await host.PostAsync($"/api/duel/{opened.Id}/join", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await host.PostAsJsonAsync("/api/lobby", new { isReady = true })).StatusCode);
        Assert.Equal(HttpStatusCode.RequestTimeout, (await host.PostAsync($"/api/duel/{opened.Id}/wait", null)).StatusCode);
        Assert.Equal(opened, await OpenAsync(host));

        var attempts = await Task.WhenAll(first.PostAsync($"/api/duel/{opened.Id}/join", null),
            second.PostAsync($"/api/duel/{opened.Id}/join", null));
        var accepted = Assert.Single(attempts, response => response.IsSuccessStatusCode);
        Assert.Single(attempts, response => response.StatusCode == HttpStatusCode.NotFound);
        var joined = (await accepted.Content.ReadFromJsonAsync<LobbyJoinResponse>())!;
        Assert.Equal("DuelHost", joined.Opponent);
        using var wait = await host.PostAsync($"/api/duel/{opened.Id}/wait", null);
        Assert.Equal(joined.MatchId, (await wait.Content.ReadFromJsonAsync<LobbyJoinResponse>())!.MatchId);
        Assert.DoesNotContain((await reader.GetFromJsonAsync<OpenDuelResponse[]>("/api/duel"))!, row => row.Id == opened.Id);
        var stored = await reader.GetFromJsonAsync<MatchDto>($"/api/match/{joined.MatchId}");
        Assert.True(stored!.IsUnranked);
        Assert.Single((await reader.GetFromJsonAsync<MatchDto[]>("/api/match"))!, row => row.Challenger1 == "DuelHost");

    }

    [Fact]
    public async Task RemovedSessionMakesTheDuelUnavailable()
    {
        using var host = await ChallengerAsync("ExpiredHost", 221);
        using var guest = await ChallengerAsync("ExpiredGuest", 222);
        var opened = await OpenAsync(host);
        await factory.Services.GetRequiredService<IOtpSeedsProvider>().Remove(opened.Challenger);
        Assert.DoesNotContain((await guest.GetFromJsonAsync<OpenDuelResponse[]>("/api/duel"))!, row => row.Id == opened.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.PostAsync($"/api/duel/{opened.Id}/join", null)).StatusCode);
    }

    [Fact]
    public async Task JoiningAndQueueingAtTheSameTimeCannotDoubleBookTheGuest()
    {
        await using var isolated = new CustomWebApplicationFactory();
        var matcher = isolated.Services.GetRequiredService<LobbyMatchService>();
        var seeds = isolated.Services.GetRequiredService<IOtpSeedsProvider>();
        foreach (var name in new[] { "RaceHost", "RaceGuest", "RankedOpponent" })
            await seeds.ForceAdd(name, "test-seed");
        var (_, duel) = await matcher.OpenDuelAsync("RaceHost");
        Assert.Equal(200, await matcher.SetRankedReadyAsync("RankedOpponent", true));

        var duelAttempt = Task.Run(() => matcher.JoinDuelAsync("RaceGuest", duel!.Id));
        var rankedAttempt = Task.Run(async () =>
        {
            if (await matcher.SetRankedReadyAsync("RaceGuest", true) != 200) return null;
            return (await matcher.TryStartMatchesAsync()).ForPlayer("RaceGuest");
        });
        var (_, duelMatch) = await duelAttempt;
        var rankedMatch = await rankedAttempt;
        Assert.True((duelMatch is null) != (rankedMatch is null));
        Assert.Single(isolated.Services.GetRequiredService<IGameManager>().GetGamesByChallenger("RaceGuest"));
    }

    [Fact]
    public async Task CompletedDuelCountsOnlyAsUnranked()
    {
        using var host = await ChallengerAsync("ScoreHost", 211);
        using var guest = await ChallengerAsync("ScoreGuest", 212);
        using var reader = factory.CreateClient();
        var game = new GameManager().CreateGame("ScoreHost", "ScoreGuest");
        var history = factory.Services.GetRequiredService<MatchHistoryStore>();
        var initial = MatchMapper.ToDto(game.CreateSnapshot());
        await history.StartMatchAsync(initial, game.StartedAt, isUnranked: true);
        var state = initial with { Status = "Finished", Winner = "Fighter1" };
        await history.SaveTurnAsync(new MatchEventFrameDto(game.Id.ToString(), "turn", 1, [], state), game.StartedAt);
        var stats = await reader.GetFromJsonAsync<ChallengerStatsResponse>("/api/challenger/211/stats");
        Assert.Equal(1, stats!.UnrankedWins);
        Assert.Equal(0, stats.Wins);
        Assert.True(Assert.Single(stats.Matches).IsUnranked);
        var rating = await reader.GetFromJsonAsync<RatingHistoryResponse>("/api/challenger/211/rating");
        Assert.Equal(0, rating!.RatedGames);
        foreach (var path in new[] { "/api/leaderboard?sort=points", "/api/leaderboard?sort=points&period=7d" })
        {
            var rows = (await reader.GetFromJsonAsync<RankedChallengerResponse[]>(path))!;
            Assert.Equal(0, Assert.Single(rows, row => row.Id == 211).Wins);
        }
    }

    private async Task<HttpClient> ChallengerAsync(string name, long id)
    {
        var client = factory.CreateClient();
        await factory.Services.GetRequiredService<IOtpSeedsProvider>().ForceAdd(name, "test-seed");
        var challenger = new ChallengerModel
        {
            Id = id, ChallengerName = name, Secret = "test-secret"
        };
        await factory.SeedDatabaseAsync(db => db.Challengers.Add(challenger));
        var token = factory.Services.GetRequiredService<IAuthService>().GenerateToken(challenger);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static async Task<OpenDuelResponse> OpenAsync(HttpClient client)
    {
        using var response = await client.PostAsync("/api/duel", null);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OpenDuelResponse>())!;
    }
}
