using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace KnightFight.Api.Features.Lobby;

/// <summary>
/// Marks the caller ready in the lobby and - when they are ready - holds the request
/// until an opponent shows up.
/// </summary>
/// <remarks>
/// The caller is the token, not the body: the JWT already carries the challenger name in
/// its "unique_name" claim. The body may repeat that name, never name somebody else.
/// </remarks>
public class LobbyJoin(
    IOtpSeedsProvider seedsProvider,
    ILobbyMatchService matchService,
    IConfiguration configuration,
    LobbyMatchService duelCoordinator) : ApiMethod(ApiMap.Lobby.JOIN)
{
    /// <summary>
    /// How long a ready challenger waits for an opponent before the request gives up.
    /// </summary>
    public const int DefaultWaitSeconds = 60;

    /// <summary>
    /// How often the waiting request looks for a new match.
    /// </summary>
    public const int DefaultPollIntervalMs = 250;

    private readonly TimeSpan _waitTimeout = TimeSpan.FromSeconds(
        configuration.GetValue("Lobby:WaitSeconds", (double)DefaultWaitSeconds));

    private readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(
        configuration.GetValue("Lobby:PollIntervalMs", (double)DefaultPollIntervalMs));

    public override void MapEndpoint(WebApplication app)
    {
        // RequireAuthorization is explicit as well as the attribute, so the requirement never
        // depends on metadata inference.
        app.MapPost(UriPattern, Handler).RequireAuthorization();
    }

    [Authorize]
    [Tags("Lobby")]
    [EndpointSummary("Join to the Lobby")]
    [EndpointDescription("Reg player to lobby")]
    public async Task<IResult> Handler([FromBody] LobbyJoinRequest request, HttpContext http)
    {
        // The caller is the token, not the body. The default inbound claim mapping rewrites
        // "unique_name" to ClaimTypes.Name, so both spellings are tried.
        var callerName = http.User.FindFirst(JwtRegisteredClaimNames.UniqueName)?.Value
                         ?? http.User.FindFirst(ClaimTypes.Name)?.Value;

        if (string.IsNullOrWhiteSpace(callerName))
        {
            return Results.Json(
                new LobbyJoinResponse(false, "The access token does not identify a challenger."),
                statusCode: StatusCodes.Status401Unauthorized);
        }

        // The body may name the caller. It may never name somebody else.
        if (!string.IsNullOrWhiteSpace(request.ChallengerName)
            && !string.Equals(request.ChallengerName, callerName, StringComparison.OrdinalIgnoreCase))
        {
            return Results.Json(
                new LobbyJoinResponse(false, "The token does not match the requested challenger."),
                statusCode: StatusCodes.Status403Forbidden);
        }

        if (request.Mode == "4ffa") return await JoinFreeForAllAsync(callerName, request.IsReady, http.RequestAborted);
        if (request.Mode is not (null or "ranked")) return Results.BadRequest(new LobbyJoinResponse(false, "Unknown queue mode."));
        var status = await duelCoordinator.SetRankedReadyAsync(callerName, request.IsReady);
        if (status == StatusCodes.Status409Conflict)
        {
            var live = matchService.FindRunningMatch(callerName);
            return Results.Conflict(new LobbyJoinResponse(false, live is null
                ? "You are already in another queue or hosting a duel." : $"You are already in match {live.Id}."));
        }
        if (status == StatusCodes.Status404NotFound)
        {
            return Results.NotFound(new LobbyJoinResponse(false, $"Challenger '{callerName}' is not logged in or session expired."));
        }

        if (!request.IsReady)
        {
            return Results.Ok(new LobbyJoinResponse(true, $"Challenger {callerName} status updated to unready."));
        }

        // The challenger is ready and waiting for an opponent. The request is held until a
        // match shows up or the wait runs out.
        var clock = Stopwatch.StartNew();

        while (true)
        {
            // Two ready challengers are enough to start a match.
            var outcome = await matchService.TryStartMatchesAsync();
            var myMatch = outcome.ForPlayer(callerName);
            if (myMatch is not null)
            {
                var opponent = myMatch.OpponentFor(callerName);
                return Results.Ok(new LobbyJoinResponse(
                    true,
                    $"Match {myMatch.Id} started: {callerName} vs {opponent}.",
                    myMatch.Id,
                    opponent));
            }

            // A match that somebody else's request started lands here.
            var running = matchService.FindRunningMatch(callerName);
            if (running is { Fighters: null })
            {
                var opponent = running.OpponentFor(callerName);
                return Results.Ok(new LobbyJoinResponse(
                    true,
                    $"Match {running.Id} started: {callerName} vs {opponent}.",
                    running.Id,
                    opponent));
            }

            if (clock.Elapsed >= _waitTimeout)
            {
                break;
            }

            await Task.Delay(_pollInterval, http.RequestAborted);

            // The lobby session expires after a minute of inactivity - the wait keeps it alive.
            await seedsProvider.Touch(callerName);
        }

        return Results.Json(
            new LobbyJoinResponse(false, $"No opponent found within {_waitTimeout.TotalSeconds:0} seconds."),
            statusCode: StatusCodes.Status408RequestTimeout);
    }

    private async Task<IResult> JoinFreeForAllAsync(string name, bool ready, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        Guid? ticket = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await duelCoordinator.QueueFreeForAllAsync(name, ready,
                configuration.GetValue<bool>("Lobby:FreeForAllEnabled"), ticket);
            if (result.Status == 200)
                return Results.Ok(new LobbyJoinResponse(true, result.Match is null ? "Left the 4FFA queue." : "4FFA match started.",
                    result.Match?.Id, Fighters: result.Match?.Fighters));
            if (result.Status != 202)
                return Results.Json(new LobbyJoinResponse(false, result.Status switch
                {
                    503 => "The 4FFA queue is disabled.",
                    404 => "Lobby session not found.",
                    _ => "The queue entry was canceled or the challenger is busy."
                }), statusCode: result.Status);
            if (clock.Elapsed >= _waitTimeout)
                return Results.Json(new LobbyJoinResponse(false, "Waiting for four eligible fighters."), statusCode: 408);
            ticket = result.Ticket;
            await Task.Delay(_pollInterval, cancellationToken);
        }
    }
}
