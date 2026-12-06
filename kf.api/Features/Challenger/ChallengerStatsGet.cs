using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using Microsoft.AspNetCore.Mvc;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Features.Challenger;

public sealed class ChallengerStatsGet(IDbContextFactory<KfContext> factory) : GetFilteredEndpoint<ChallengerStatsRequest>(ApiMap.Challenger.GET_STATS)
{
    private const int PageSize = 20;

    [Tags("Challenger")]
    [EndpointSummary("Get challenger match history, opponent records, and equipment statistics")]
    [ProducesResponseType<ChallengerStatsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public override async Task<IResult> Handler([AsParameters] ChallengerStatsRequest request)
    {
        var (id, page, cancellationToken) = request;
        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var challenger = await db.Challengers.AsNoTracking().Where(c => c.Id == id)
            .Select(c => c.ChallengerName).SingleOrDefaultAsync(cancellationToken);
        if (challenger is null)
            return Results.NotFound();

        var appearances = db.MatchParticipants.AsNoTracking().Where(p => p.ChallengerId == id);
        var opponents =
            from player in appearances
            join opponent in db.MatchParticipants.AsNoTracking() on player.MatchId equals opponent.MatchId
            where opponent.Slot != player.Slot
            select new { player, opponent };

        var records = await (
            from pairing in opponents
            join result in db.MatchResults.AsNoTracking() on pairing.player.MatchId equals result.MatchId
            group new { pairing.player.Slot, result.Outcome } by new
            {
                pairing.opponent.ChallengerId,
                UnknownFighter = pairing.opponent.ChallengerId == null ? pairing.opponent.FighterId : null
            } into opponent
            select new
            {
                Id = opponent.Key.ChallengerId,
                FighterId = opponent.Key.UnknownFighter,
                Wins = opponent.Sum(row => row.Outcome == row.Slot ? 1 : 0),
                Losses = opponent.Sum(row => row.Outcome != 0 && row.Outcome != row.Slot ? 1 : 0),
                Draws = opponent.Sum(row => row.Outcome == 0 ? 1 : 0)
            }).ToListAsync(cancellationToken);

        var best = records.Where(row => row.Wins > 0)
            .OrderByDescending(row => (decimal)row.Wins / (row.Wins + row.Losses + row.Draws))
            .ThenByDescending(row => row.Wins + row.Losses + row.Draws)
            .ThenBy(row => row.Id).ThenBy(row => row.FighterId, StringComparer.Ordinal).FirstOrDefault();
        var toughest = records.Where(row => row.Losses > 0)
            .OrderByDescending(row => (decimal)row.Losses / (row.Wins + row.Losses + row.Draws))
            .ThenByDescending(row => row.Wins + row.Losses + row.Draws)
            .ThenBy(row => row.Id).ThenBy(row => row.FighterId, StringComparer.Ordinal).FirstOrDefault();

        var totalMatches = await opponents.CountAsync(cancellationToken);
        var currentPage = Math.Clamp(page ?? 0, 0, Math.Max(0, (totalMatches - 1) / PageSize));
        var matches = await (
            from pairing in opponents
            join match in db.Matches.AsNoTracking() on pairing.player.MatchId equals match.Id
            join result in db.MatchResults.AsNoTracking() on match.Id equals result.MatchId into results
            from result in results.DefaultIfEmpty()
            orderby match.StartedAt descending, match.Id, pairing.player.Slot
            select new ChallengerMatchDto(match.Id, match.StartedAt, pairing.opponent.ChallengerId,
                pairing.opponent.DisplayName,
                result == null ? (match.Lifecycle == MatchLifecycle.Interrupted ? "Interrupted" : "In progress")
                : result.Outcome == 0 ? "Draw" : result.Outcome == pairing.player.Slot ? "Win" : "Loss"))
            .Skip(currentPage * PageSize).Take(PageSize).ToListAsync(cancellationToken);

        var uses = from use in db.MatchItemUses.AsNoTracking()
                   join player in appearances on new { use.MatchId, Slot = use.FighterSlot }
                       equals new { player.MatchId, player.Slot }
                   select use;
        var equipment = await EquipmentStatsQuery.ReadAsync(db, uses, cancellationToken);
        return Results.Ok(new ChallengerStatsResponse(id, challenger, AvatarUrl.For(id),
            records.Sum(row => row.Wins), records.Sum(row => row.Losses), records.Sum(row => row.Draws),
            best is null ? null : await DescribeOpponent(best.Id, best.FighterId, best.Wins, best.Losses, best.Draws),
            toughest is null ? null : await DescribeOpponent(toughest.Id, toughest.FighterId, toughest.Wins, toughest.Losses, toughest.Draws),
            equipment, matches, totalMatches, currentPage, PageSize));

        async Task<ChallengerOpponentDto> DescribeOpponent(long? opponentId, string? fighterId, int wins, int losses, int draws)
        {
            var name = await opponents
                .Where(pairing => pairing.opponent.ChallengerId == opponentId &&
                    (opponentId != null || pairing.opponent.FighterId == fighterId))
                .OrderBy(pairing => pairing.opponent.MatchId)
                .Select(pairing => pairing.opponent.DisplayName).FirstAsync(cancellationToken);
            return new ChallengerOpponentDto(opponentId, name, wins, losses, draws);
        }
    }
}

public sealed record ChallengerStatsRequest([FromRoute] long Id, [FromQuery] int? Page, CancellationToken CancellationToken);
