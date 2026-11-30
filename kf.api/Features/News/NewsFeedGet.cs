using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Requests;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace KnightFight.Api.Features.News;

public class NewsFeedGet(MatchHistoryStore history) : GetFilteredEndpoint<GetNewsRequest>(ApiMap.News.GET_FEED)
{
    private const int DEFAULT_LIMIT = 20;
    private const int MIN_LIMIT = 1;
    private const int MAX_LIMIT = 100;

    [Tags("News")]
    [EndpointSummary("Get the news feed")]
    [EndpointDescription("The most recent finished fights — who defeated who, newest first")]
    public override async Task<IResult> Handler([AsParameters] GetNewsRequest request)
    {
        var limit = Math.Clamp(request.Limit ?? DEFAULT_LIMIT, MIN_LIMIT, MAX_LIMIT);
        return Results.Ok(await history.GetRecentResultsAsync(limit));
    }
}
