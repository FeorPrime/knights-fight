using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;

namespace KnightFight.Api.Features.Matches;

/// <summary>
/// Streams the state of one match and every turn it resolves.
/// </summary>
public class MatchStream(
    IGameManager gameManager,
    IMatchEventBroker broker,
    MatchHistoryStore history) : StreamEndpoint<MatchEventFrameDto>(ApiMap.Match.STREAM)
{
    protected override JsonTypeInfo<MatchEventFrameDto> EventTypeInfo =>
        AppJsonContext.Default.MatchEventFrameDto;

    [Tags("Match")]
    [EndpointSummary("Stream the state and the turns of a match")]
    [EndpointDescription("Provides a Server-Sent Events stream of a match by its match ID")]
    public override async Task Stream(HttpContext context, CancellationToken cancellationToken)
    {
        var rawId = context.Request.RouteValues["id"]?.ToString();

        if (!Guid.TryParse(rawId, out var matchId) || gameManager.GetGame(matchId) is not { } game ||
            (game.Fighters.Count == 4 && context.Request.Query[ApiMap.Match.ROSTER_QUERY] != "1"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new { message = $"Match {rawId} not found." }, cancellationToken);
            return;
        }

        await base.Stream(context, cancellationToken);
    }

    protected override async IAsyncEnumerable<MatchEventFrameDto> ReadEvents(
        HttpContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var rawId = context.Request.RouteValues["id"]?.ToString();
        if (!Guid.TryParse(rawId, out var matchId))
        {
            yield break;
        }

        var game = gameManager.GetGame(matchId);
        if (game is null)
        {
            yield break;
        }

        // Subscribe before the snapshot is read: a turn that resolves in between is
        // queued instead of lost.
        var frames = broker.Subscribe(matchId.ToString(), cancellationToken);

        var snapshot = await history.GetStateAsync(matchId);
        if (snapshot is null)
            yield break;
        yield return new MatchEventFrameDto(
            matchId.ToString(),
            "state",
            snapshot.TurnNumber,
            Array.Empty<MatchEventDto>(),
            snapshot);

        await foreach (var frame in frames.WithCancellation(cancellationToken))
        {
            if (frame.TurnNumber > snapshot.TurnNumber)
                yield return frame;
        }
    }
}
