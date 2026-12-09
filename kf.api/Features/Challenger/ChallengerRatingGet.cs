using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Infrastructure.Services;
using KnightFight.Api.Models.Responses;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Features.Challenger;

public sealed class ChallengerRatingGet(
    IDbContextFactory<KfContext> factory, RatingService ratings, TimeProvider time)
    : GetFilteredEndpoint<ChallengerRatingRequest>(ApiMap.Challenger.RATING)
{
    [Tags("Challenger")]
    [EndpointSummary("Get Elo rating and daily UTC history based on recorded match start dates")]
    public override async Task<IResult> Handler([AsParameters] ChallengerRatingRequest request)
    {
        if (!RatingService.IsLadder(request.Ladder)) return Results.BadRequest();
        await using var db = await factory.CreateDbContextAsync(request.CancellationToken);
        var name = await db.Challengers.AsNoTracking().Where(c => c.Id == request.Id)
            .Select(c => c.ChallengerName).SingleOrDefaultAsync(request.CancellationToken);
        if (name is null) return Results.NotFound();
        var snapshot = await ratings.ReadAsync(request.CancellationToken, request.Ladder);
        var player = snapshot.For(request.Id);
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var start = today.AddDays(1 - Math.Clamp(request.Days ?? 30, 1, 365));
        var previous = RatingService.RatingSnapshot.Display(snapshot.Before(player, start));
        var games = player.Results.GroupBy(result => DateOnly.FromDateTime(result.StartedAt))
            .ToDictionary(group => group.Key, group => group.Count());
        var days = new List<DailyRatingDto>();
        var current = previous;
        for (var date = start; date <= today; date = date.AddDays(1))
        {
            if (player.Days.TryGetValue(date, out var value)) current = RatingService.RatingSnapshot.Display(value);
            days.Add(new DailyRatingDto(date, current, current - previous, games.GetValueOrDefault(date)));
            previous = current;
        }
        return Results.Ok(new RatingHistoryResponse(request.Id, name,
            RatingService.RatingSnapshot.Display(player.Value), snapshot.Change7Days(player, today),
            player.Games, player.Opponents.Count, snapshot.IsProvisional(player),
            RatingService.RatingSnapshot.Display(snapshot.Options.InitialRating), snapshot.Options.PlacementMatches,
            snapshot.Options.PlacementOpponents, "UTC", "matchStartedAt", days));
    }
}

public sealed record ChallengerRatingRequest(
    [FromRoute] long Id, [FromQuery] int? Days, CancellationToken CancellationToken, [FromQuery] string? Ladder = null);
