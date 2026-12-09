using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;

namespace KnightFight.Api.Features.Matches;

/// <summary>
/// The current state of one match - the board, the two fighters and the bonuses.
/// </summary>
public class MatchStateGet(MatchHistoryStore history) : ApiMethod(ApiMap.Match.STATE)
{
    public override void MapEndpoint(WebApplication app)
    {
        app.MapGet(UriPattern, GetState);
    }

    [Tags("Match")]
    [EndpointSummary("Get the state of a match")]
    [EndpointDescription("Provides the full board state of a match by its match ID")]
    private async Task<IResult> GetState(string id, HttpContext context)
    {
        if (!Guid.TryParse(id, out var matchId))
        {
            return Results.NotFound(new { message = $"Match {id} not found." });
        }

        var stored = await history.GetStateAsync(matchId);
        return stored is null || (stored.Fighters is not null && context.Request.Query[ApiMap.Match.ROSTER_QUERY] != "1")
            ? Results.NotFound(new { message = $"Match {id} not found." }) : Results.Ok(stored);
    }
}
