using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;

namespace KnightFight.Api.Features.Matches;

public class MatchHistoryGet(MatchHistoryStore history) : ApiMethod(ApiMap.Match.HISTORY)
{
    public override void MapEndpoint(WebApplication app) => app.MapGet(UriPattern, GetHistory);

    [Tags("Match")]
    [EndpointSummary("Get the turn history of a match")]
    private async Task<IResult> GetHistory(string id, HttpContext context)
    {
        if (!Guid.TryParse(id, out var matchId))
            return Results.NotFound(new { message = $"Match {id} not found." });

        if (await history.GetMatchAsync(matchId, context.Request.Query[ApiMap.Match.ROSTER_QUERY] == "1") is null)
            return Results.NotFound(new { message = $"Match {id} not found." });
        return Results.Ok(await history.GetHistoryAsync(matchId));
    }
}
