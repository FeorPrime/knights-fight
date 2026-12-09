using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Infrastructure.ApiMethods;

namespace KnightFight.Api.Features.Matches;

public class MatchGetAll(MatchHistoryStore history) : ApiMethod(ApiMap.Match.GET_ALL)
{
    
    [Tags("Match")]
    [EndpointSummary("Get Matches data")]
    [EndpointDescription("Provides all matches")]
    public override void MapEndpoint(WebApplication app) => app.MapGet(UriPattern, (Delegate)Handler);

    private async Task<IResult> Handler(HttpContext context) =>
        Results.Ok(await history.GetMatchesAsync(includeRoster: context.Request.Query[ApiMap.Match.ROSTER_QUERY] == "1"));
}
