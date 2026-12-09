using System.Runtime.CompilerServices;
using System.Text.Json.Serialization.Metadata;
using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Models.Responses;
using KnightFight.Api.Infrastructure.Services;

namespace KnightFight.Api.Features.Matches;

public class MatchCollectionStream(MatchHistoryStore history)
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
            var matches = (await history.GetMatchesAsync(activeOnly: true, includeRoster: context.Request.Query[ApiMap.Match.ROSTER_QUERY] == "1"))
                .OrderBy(match => match.Id, StringComparer.Ordinal).ToArray();

            if (previous is null || !previous.Select(match => match with { Fighters = null })
                .SequenceEqual(matches.Select(match => match with { Fighters = null })))
            {
                previous = matches;
                yield return matches;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);
        }
    }
}
