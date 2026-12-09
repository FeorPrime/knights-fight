using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Entities;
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
        if (!StatsPeriod.TryResolve(request.Period, out var period, time)) return Results.BadRequest();
        var byPoints = request.Sort == "points" || period.Start is not null;
        if (!RatingService.IsLadder(request.Ladder) || (byPoints && request.Ladder is not (null or "ranked")))
            return Results.BadRequest(new { message = "Use ranked, duels, or 4ffa; points and period filters apply to ranked only." });
        await using var ctx = await factory.CreateDbContextAsync();
        var challengers = await ctx.Challengers.AsNoTracking()
            .Select(c => new { c.Id, c.ChallengerName, c.Wins, c.Loses, c.Draws }).ToListAsync();
        var snapshot = await ratings.ReadAsync(ladder: request.Ladder);
        var periodRecords = period.Start is null ? null : await (
            from match in period.Filter(ctx.Matches.AsNoTracking().Where(match => !match.IsUnranked))
            join result in ctx.MatchResults.AsNoTracking() on match.Id equals result.MatchId
            join player in ctx.MatchParticipants.AsNoTracking() on match.Id equals player.MatchId
            where match.Lifecycle == MatchLifecycle.Finished && player.ChallengerId != null
            group new { result.Outcome, player.Slot } by player.ChallengerId into fighter
            select new
            {
                Id = fighter.Key,
                Wins = fighter.Sum(row => row.Outcome == row.Slot ? 1 : 0),
                Losses = fighter.Sum(row => row.Outcome != 0 && row.Outcome != row.Slot ? 1 : 0),
                Draws = fighter.Sum(row => row.Outcome == 0 ? 1 : 0)
            }).ToDictionaryAsync(row => row.Id!.Value);
        var lobby = (await seeds.GetLobbyUsers()).ToDictionary(user => user.Name, StringComparer.OrdinalIgnoreCase);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var rows = challengers.Select(challenger =>
        {
            var player = snapshot.For(challenger.Id);
            var running = matches.FindRunningMatch(challenger.ChallengerName);
            lobby.TryGetValue(challenger.ChallengerName, out var session);
            var periodRecord = periodRecords?.GetValueOrDefault(challenger.Id);
            var wins = periodRecords is null ? challenger.Wins : periodRecord?.Wins ?? 0;
            var losses = periodRecords is null ? challenger.Loses : periodRecord?.Losses ?? 0;
            var draws = periodRecords is null ? challenger.Draws : periodRecord?.Draws ?? 0;
            if (request.Ladder is "duels" or "4ffa")
            {
                wins = player.Results.Count(result => result.Result == "Win");
                draws = player.Results.Count(result => result.Result == "Draw");
                losses = player.Games - wins - draws;
            }
            var games = wins + losses + draws;
            return new RankedChallengerResponse(challenger.Id, challenger.ChallengerName, null,
                wins, losses, wins * 3 + draws,
                AvatarUrl.For(challenger.Id), draws, games, games == 0 ? 0 : 100d * wins / games,
                RatingService.RatingSnapshot.Display(player.Value), snapshot.Change7Days(player, today),
                player.Games, player.Opponents.Count, snapshot.IsProvisional(player),
                running is not null ? "fighting" : session is null ? "not_in_lobby" : session.IsReady ? "queued" : "connected",
                session?.LastActive, player.Results.LastOrDefault()?.StartedAt, running?.Id,
                player.Results.TakeLast(10).ToArray());
        });
        var ordered = byPoints
            ? rows.OrderByDescending(row => row.Score).ThenByDescending(row => row.Wins).ThenBy(row => row.Id)
            : rows.OrderByDescending(row => row.RatedGames > 0).ThenByDescending(row => snapshot.For(row.Id).Value).ThenBy(row => row.Id);
        var ranked = ordered.Select((row, index) => row with
        {
            Rank = byPoints ? (row.Games > 0 ? index + 1 : null) : (row.RatedGames > 0 ? index + 1 : null)
        });
        if (!string.IsNullOrWhiteSpace(request.Search))
            ranked = ranked.Where(row => row.Name.Contains(request.Search.Trim(), StringComparison.OrdinalIgnoreCase));
        return Results.Ok(ranked.Take(Math.Clamp(request.Limit ?? DEFAULT_LIMIT, MIN_LIMIT, MAX_LIMIT)).ToList());
    }
}
