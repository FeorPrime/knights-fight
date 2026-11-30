using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;

namespace KnightFight.Api.Features.Matches;

public class MatchGetAll(MatchHistoryStore history) : GetEndpoint(ApiMap.Match.GET_ALL)
{
    
    [Tags("Match")]
    [EndpointSummary("Get Matches data")]
    [EndpointDescription("Provides all matches")]
    public override async Task<IResult> Handler() =>
        Results.Ok(await history.GetMatchesAsync());
}
