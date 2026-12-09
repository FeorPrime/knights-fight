using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.ApiMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;

namespace KnightFight.Api.Features.Lobby;

public sealed class DuelEndpoints(LobbyMatchService matches, IConfiguration configuration)
    : ApiMethod(ApiMap.Duel.COLLECTION)
{
    public override void MapEndpoint(WebApplication app)
    {
        app.MapGet(UriPattern, async () => Results.Ok(await matches.ListDuelsAsync()));
        app.MapPost(UriPattern, (Delegate)OpenAsync).RequireAuthorization();
        app.MapPost(ApiMap.Duel.JOIN, JoinAsync).RequireAuthorization();
        app.MapPost(ApiMap.Duel.WAIT, WaitAsync).RequireAuthorization();
    }

    private async Task<IResult> OpenAsync(HttpContext http)
    {
        if (Challenger(http) is not { Length: > 0 } name) return Results.Unauthorized();
        var (status, duel) = await matches.OpenDuelAsync(name);
        return duel is not null ? Results.Ok(duel) : Failure(status);
    }

    private async Task<IResult> JoinAsync(Guid id, HttpContext http)
    {
        if (Challenger(http) is not { Length: > 0 } name) return Results.Unauthorized();
        var (status, match) = await matches.JoinDuelAsync(name, id);
        return match is not null ? Started(match, name) : Failure(status);
    }

    private async Task<IResult> WaitAsync(Guid id, HttpContext http)
    {
        if (Challenger(http) is not { Length: > 0 } name) return Results.Unauthorized();
        var timeout = TimeSpan.FromSeconds(configuration.GetValue("Lobby:WaitSeconds", (double)LobbyJoin.DefaultWaitSeconds));
        var interval = TimeSpan.FromMilliseconds(configuration.GetValue("Lobby:PollIntervalMs", (double)LobbyJoin.DefaultPollIntervalMs));
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var (status, match) = await matches.WaitForDuelAsync(name, id);
            if (match is not null) return Started(match, name);
            if (status != 202) return Failure(status);
            if (clock.Elapsed >= timeout) return Failure(408);
            await Task.Delay(interval, http.RequestAborted);
        }
    }

    private static string? Challenger(HttpContext http) => http.User.FindFirst(JwtRegisteredClaimNames.UniqueName)?.Value
        ?? http.User.FindFirst(ClaimTypes.Name)?.Value;

    private static IResult Started(StartedMatch match, string name) =>
        Results.Ok(new LobbyJoinResponse(true, "Duel started.", match.Id, match.OpponentFor(name)));

    private static IResult Failure(int status) => Results.Json(new LobbyJoinResponse(false, status switch
    {
        408 => "No opponent joined; the duel is still open.",
        409 => "A challenger is already queued, fighting, or on cooldown.",
        _ => "Duel or lobby session not found."
    }), statusCode: status);
}
