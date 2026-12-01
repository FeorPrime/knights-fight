using KnightFight.Api.Infrastructure;
using KnightFight.Api.Infrastructure.EndpointsMethods;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Features.Stats;

public class EquipmentStatsGet(IDbContextFactory<KfContext> factory)
    : GetEndpoint(ApiMap.Stats.GET_EQUIPMENT)
{
    [Tags("Stats")]
    [EndpointSummary("Get global equipment win rates")]
    [EndpointDescription("Observed win rates and sample counts for weapons, off-hand items, and collected bonuses")]
    public override async Task<IResult> Handler()
    {
        await using var db = await factory.CreateDbContextAsync();
        var aggregates = await (
            from use in db.MatchItemUses.AsNoTracking()
            join result in db.MatchResults.AsNoTracking() on use.MatchId equals result.MatchId
            group new { use, result } by new { use.Category, use.ItemName } into items
            select new
            {
                items.Key.Category,
                items.Key.ItemName,
                Appearances = items.Count(),
                Wins = items.Sum(row => row.result.Outcome == row.use.FighterSlot ? 1 : 0),
                Draws = items.Sum(row => row.result.Outcome == 0 ? 1 : 0)
            }).ToListAsync();

        return Results.Ok(new EquipmentStatsResponse(
            ToItems(MatchItemCategory.Weapon),
            ToItems(MatchItemCategory.Offhand),
            ToItems(MatchItemCategory.Bonus)));

        List<EquipmentWinRateDto> ToItems(MatchItemCategory category) => aggregates
            .Where(item => item.Category == category)
            .OrderByDescending(item => (decimal)item.Wins / item.Appearances)
            .ThenByDescending(item => item.Appearances)
            .ThenBy(item => item.ItemName, StringComparer.Ordinal)
            .Select(item => new EquipmentWinRateDto(
                item.ItemName,
                item.Appearances,
                item.Wins,
                item.Draws,
                Math.Round((decimal)item.Wins / item.Appearances * 100m, 2, MidpointRounding.AwayFromZero)))
            .ToList();
    }
}