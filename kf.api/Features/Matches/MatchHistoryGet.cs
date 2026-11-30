using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;

namespace KnightFight.Api.Features.Matches;

public class MatchHistoryGet(MatchHistoryStore history) : ApiMethod(ApiMap.Match.HISTORY)
{
    public override void MapEndpoint(WebApplication app) => app.MapGet(UriPattern, GetHistory);

    [Tags("Match")]
    [EndpointSummary("Get the turn history of a match")]
    private async Task<IResult> GetHistory(string id)
    {
        if (!Guid.TryParse(id, out var matchId))
            return Results.NotFound(new { message = $"Match {id} not found." });

        var frames = await history.GetHistoryAsync(matchId);
        if (frames.Count == 0 && await history.GetMatchAsync(matchId) is null)
            return Results.NotFound(new { message = $"Match {id} not found." });
        return Results.Ok(frames);
    }
}