using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Features.Stats;

public class EquipmentStatsGet(IDbContextFactory<KfContext> factory, TimeProvider time)
    : GetFilteredEndpoint<EquipmentStatsRequest>(ApiMap.Stats.GET_EQUIPMENT)
{
    [Tags("Stats")]
    [EndpointSummary("Get global equipment win rates")]
    [EndpointDescription("Observed win rates and sample counts for weapons, off-hand items, and collected bonuses")]
    public override async Task<IResult> Handler([AsParameters] EquipmentStatsRequest request)
    {
        if (!StatsPeriod.TryResolve(request.Period, out var period, time)) return Results.BadRequest();
        await using var db = await factory.CreateDbContextAsync();
        return Results.Ok(await EquipmentStatsQuery.ReadAsync(db, db.MatchItemUses.AsNoTracking(),
            period: request.Period is null ? null : period));
    }
}

public sealed record EquipmentStatsRequest([FromQuery] string? Period);
