using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Features.Lobby;

public class LobbyStatus(
    IOtpSeedsProvider seedsProvider,
    IDbContextFactory<KfContext> factory,
    LobbyMatchService matchService,
    IConfiguration configuration) : GetEndpoint(ApiMap.Lobby.STATUS)
{
    public override void MapEndpoint(WebApplication app)
    {
        app.MapGet(UriPattern, Handler);
        app.MapGet(ApiMap.Lobby.JOIN, Handler); // alias GET /api/lobby
    }

    [Tags("Lobby")]
    [EndpointSummary("Get Lobby data")]
    [EndpointDescription("Shows all players, registred in lobby, also queued for match and their's count")]
    public override async Task<IResult> Handler()
    {
        var users = await seedsProvider.GetLobbyUsers();
        var names = users.Select(u => u.Name).ToList();

        await using var ctx = await factory.CreateDbContextAsync();
        var avatars = await ctx.Challengers
            .AsNoTracking()
            .Where(c => names.Contains(c.ChallengerName))
            .Select(c => new { c.Id, c.ChallengerName })
            .ToDictionaryAsync(c => c.ChallengerName, c => AvatarUrl.For(c.Id));

        var players = users.Select(u =>
        {
            // The lobby reports only a game that is still running; matchmaking separately
            // enforces a cooldown before a finished player's next match.
            var running = matchService.FindRunningMatch(u.Name);

            return new LobbyPlayerDto(
                u.Name,
                u.IsReady,
                running is null ? u.Status : "in_game",
                u.LastActive,
                u.ReadySince,
                avatars.GetValueOrDefault(u.Name),
                running?.Id,
                running?.OpponentFor(u.Name));
        }).ToList();

        var queue = players.Select(p => p.Name).ToList();
        var response = new LobbyStatusResponse(players.Count, queue, players,
            await matchService.ReadFreeForAllQueueAsync(), configuration.GetValue<bool>("Lobby:FreeForAllEnabled"));
        return Results.Ok(response);
    }
}
