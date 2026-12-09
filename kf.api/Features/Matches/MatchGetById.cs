using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;

namespace KnightFight.Api.Features.Matches;

public class MatchGetById(MatchHistoryStore history) : ApiMethod(ApiMap.Match.GET_BY_ID)
{
    public override void MapEndpoint(WebApplication app)
    {
        app.MapGet(UriPattern, GetMatch);
    }

    [Tags("Match")]
    [EndpointSummary("Get Match data")]
    [EndpointDescription("Provides match data by match ID")]
    private async Task<IResult> GetMatch(string id, HttpContext context)
    {
        if (!Guid.TryParse(id, out var gameId))
        {
            return Results.NotFound(new { message = $"Match {id} not found." });
        }

        var stored = await history.GetMatchAsync(gameId, context.Request.Query[ApiMap.Match.ROSTER_QUERY] == "1");
        return stored is null ? Results.NotFound(new { message = $"Match {id} not found." }) : Results.Ok(stored);
    }
}
