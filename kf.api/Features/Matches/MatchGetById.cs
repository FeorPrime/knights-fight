using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;

namespace KnightFight.Api.Features.Matches;

public class MatchGetById(IGameManager gameManager, MatchHistoryStore history) : ApiMethod(ApiMap.Match.GET_BY_ID)
{
    public override void MapEndpoint(WebApplication app)
    {
        app.MapGet(UriPattern, GetMatch);
    }

    [Tags("Match")]
    [EndpointSummary("Get Match data")]
    [EndpointDescription("Provides match data by match ID")]
    private async Task<IResult> GetMatch(string id)
    {
        if (!Guid.TryParse(id, out var gameId))
        {
            return Results.NotFound(new { message = $"Match {id} not found." });
        }

        var game = gameManager.GetGame(gameId);
        if (game is null)
        {
            var stored = await history.GetMatchAsync(gameId);
            return stored is null ? Results.NotFound(new { message = $"Match {id} not found." }) : Results.Ok(stored);
        }

        return Results.Ok(new MatchDto(
            game.Id.ToString(),
            game.Fighter1.Name,
            game.Fighter2.Name,
            game.Status.ToString(),
            game.StartedAt));
    }
}
