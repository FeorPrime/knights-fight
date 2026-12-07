using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Requests;
using KnightFight.Api.Models.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Features.Leaderboard;

public class LeaderboardGet(IDbContextFactory<KfContext> factory, RatingService ratings,
    IOtpSeedsProvider seeds, ILobbyMatchService matches, TimeProvider time)
    : GetFilteredEndpoint<GetLeaderboardRequest>(ApiMap.Leaderboard.GET_TOP)
{
    private const int DEFAULT_LIMIT = 20;
    private const int MIN_LIMIT = 1;
    private const int MAX_LIMIT = 100;

    [Tags("Leaderboard")]
    [EndpointSummary("Get the Elo skill ladder or lifetime points leaderboard")]
    public override async Task<IResult> Handler([AsParameters] GetLeaderboardRequest request)
    {
        if (request.Sort is not (null or "rating" or "points"))
            return Results.BadRequest(new { message = "sort must be rating or points." });
        await using var ctx = await factory.CreateDbContextAsync();
        var challengers = await ctx.Challengers.AsNoTracking()
            .Select(c => new { c.Id, c.ChallengerName, c.Wins, c.Loses, c.Draws }).ToListAsync();
        var snapshot = await ratings.ReadAsync();
        var lobby = (await seeds.GetLobbyUsers()).ToDictionary(user => user.Name, StringComparer.OrdinalIgnoreCase);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var rows = challengers.Select(challenger =>
        {
            var player = snapshot.For(challenger.Id);
            var running = matches.FindRunningMatch(challenger.ChallengerName);
            lobby.TryGetValue(challenger.ChallengerName, out var session);
            var games = challenger.Wins + challenger.Loses + challenger.Draws;
            return new RankedChallengerResponse(challenger.Id, challenger.ChallengerName, null,
                challenger.Wins, challenger.Loses, challenger.Wins * 3 + challenger.Draws,
                AvatarUrl.For(challenger.Id), challenger.Draws, games, games == 0 ? 0 : 100d * challenger.Wins / games,
                RatingService.RatingSnapshot.Display(player.Value), snapshot.Change7Days(player, today),
                player.Games, player.Opponents.Count, snapshot.IsProvisional(player),
                running is not null ? "fighting" : session is null ? "not_in_lobby" : session.IsReady ? "queued" : "connected",
                session?.LastActive, player.Results.LastOrDefault()?.StartedAt, running?.Id,
                player.Results.TakeLast(10).ToArray());
        });
        var ordered = request.Sort == "points"
            ? rows.OrderByDescending(row => row.Score).ThenByDescending(row => row.Wins).ThenBy(row => row.Id)
            : rows.OrderByDescending(row => row.RatedGames > 0).ThenByDescending(row => snapshot.For(row.Id).Value).ThenBy(row => row.Id);
        var ranked = ordered.Select((row, index) => row with
        {
            Rank = request.Sort == "points" ? (row.Games > 0 ? index + 1 : null) : (row.RatedGames > 0 ? index + 1 : null)
        });
        if (!string.IsNullOrWhiteSpace(request.Search))
            ranked = ranked.Where(row => row.Name.Contains(request.Search.Trim(), StringComparison.OrdinalIgnoreCase));
        return Results.Ok(ranked.Take(Math.Clamp(request.Limit ?? DEFAULT_LIMIT, MIN_LIMIT, MAX_LIMIT)).ToList());
    }
}
