using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;

namespace KnightFight.Api.Features.Matches;

public class MatchGetAll(IGameManager gameManager, MatchHistoryStore history) : GetEndpoint(ApiMap.Match.GET_ALL)
{
    
    [Tags("Match")]
    [EndpointSummary("Get Matches data")]
    [EndpointDescription("Provides all matches")]
    public override async Task<IResult> Handler()
    {
        var liveMatches = gameManager.GetAllGames()
            .Select(g => new MatchDto(
                g.Id.ToString(),
                g.Fighter1.Name,
                g.Fighter2.Name,
                g.Status.ToString(),
                g.StartedAt))
            .ToList();

        var liveIds = liveMatches.Select(m => m.Id).ToHashSet();
        var matches = liveMatches.Concat((await history.GetMatchesAsync()).Where(m => !liveIds.Contains(m.Id)))
            .OrderByDescending(m => m.StartedAt).ToList();
        return Results.Ok(matches);
    }
}
