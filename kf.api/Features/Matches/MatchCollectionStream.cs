using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Engine;
using KnightFight.Game.Management;

namespace KnightFight.Api.Features.Matches;

public class MatchCollectionStream(IGameManager gameManager)
    : StreamEndpoint<MatchDto[]>(ApiMap.Match.COLLECTION_STREAM)
{
    protected override JsonTypeInfo<MatchDto[]> EventTypeInfo => AppJsonContext.Default.MatchDtoArray;

    [Tags("Match")]
    [EndpointSummary("Stream currently active matches")]
    [EndpointDescription("Provides full snapshots of the in-progress match collection")]
    public override Task Stream(HttpContext context, CancellationToken cancellationToken) =>
        base.Stream(context, cancellationToken);

    protected override async IAsyncEnumerable<MatchDto[]> ReadEvents(
        HttpContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        MatchDto[]? previous = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var matches = gameManager.GetAllGames()
                .Select(game => (Game: game, Snapshot: game.CreateSnapshot()))
                .Where(item => item.Snapshot.Status == GameStatus.InProgress)
                .Select(item => new MatchDto(
                    item.Snapshot.GameId.ToString(),
                    item.Snapshot.Fighter1.Name,
                    item.Snapshot.Fighter2.Name,
                    item.Snapshot.Status.ToString(),
                    item.Game.StartedAt))
                .OrderBy(match => match.Id, StringComparer.Ordinal)
                .ToArray();

            if (previous is null || !previous.SequenceEqual(matches))
            {
                previous = matches;
                yield return matches;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }
}