using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Mappers;
using KnightFight.Game.Management;

namespace KnightFight.Api.Features.Matches;

/// <summary>
/// The current state of one match - the board, the two fighters and the bonuses.
/// </summary>
public class MatchStateGet(IGameManager gameManager, MatchHistoryStore history) : ApiMethod(ApiMap.Match.STATE)
{
    public override void MapEndpoint(WebApplication app)
    {
        app.MapGet(UriPattern, GetState);
    }

    [Tags("Match")]
    [EndpointSummary("Get the state of a match")]
    [EndpointDescription("Provides the full board state of a match by its match ID")]
    private async Task<IResult> GetState(string id)
    {
        if (!Guid.TryParse(id, out var matchId))
        {
            return Results.NotFound(new { message = $"Match {id} not found." });
        }

        var game = gameManager.GetGame(matchId);
        if (game is null)
        {
            var stored = await history.GetStateAsync(matchId);
            return stored is null ? Results.NotFound(new { message = $"Match {id} not found." }) : Results.Ok(stored);
        }

        return Results.Ok(MatchMapper.ToDto(game.CreateSnapshot()));
    }
}
