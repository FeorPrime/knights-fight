using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Infrastructure;

internal static class EquipmentStatsQuery
{
    internal static async Task<EquipmentStatsResponse> ReadAsync(KfContext db, IQueryable<MatchItemUse> uses,
        CancellationToken cancellationToken = default, StatsPeriod? period = null)
    {
        var matches = db.Matches.AsNoTracking().Where(match => match.Lifecycle == MatchLifecycle.Finished);
        if (period is not null) matches = period.Filter(matches);
        var aggregates = await (
            from use in uses
            join result in db.MatchResults.AsNoTracking() on use.MatchId equals result.MatchId
            join match in matches on use.MatchId equals match.Id
            group new { use, result } by new { use.Category, use.ItemName, Date = match.StartedAt.Date } into items
            select new
            {
                items.Key.Category,
                items.Key.ItemName,
                items.Key.Date,
                Appearances = items.Count(),
                Wins = items.Sum(row => row.result.Outcome == row.use.FighterSlot ? 1 : 0),
                Draws = items.Sum(row => row.result.Outcome == 0 ? 1 : 0)
            }).ToListAsync(cancellationToken);
        var firstRecorded = aggregates.Count == 0 ? (DateTime?)null : aggregates.Min(row => row.Date);

        return new EquipmentStatsResponse(
            ToItems(MatchItemCategory.Weapon),
            ToItems(MatchItemCategory.Offhand),
            ToItems(MatchItemCategory.Bonus),
            period?.Describe(firstRecorded));

        List<EquipmentWinRateDto> ToItems(MatchItemCategory category)
        {
            var observations = aggregates.Where(item => item.Category == category).ToList();
            if (observations.Count == 0) return [];
            var categoryCoverage = observations.Min(row => row.Date);
            return observations
            .GroupBy(item => item.ItemName)
            .Select(items =>
            {
                var appearances = items.Sum(item => item.Appearances);
                var wins = items.Sum(item => item.Wins);
                var trend = period is null ? null : items.GroupBy(item => period.Bucket(item.Date))
                    .ToDictionary(bucket => bucket.Key, bucket => new ItemTrendPoint(bucket.Key,
                        bucket.Sum(item => item.Appearances), Rate(bucket.Sum(item => item.Wins), bucket.Sum(item => item.Appearances))));
                return new EquipmentWinRateDto(items.Key, appearances, wins, items.Sum(item => item.Draws), Rate(wins, appearances),
                    period is null || trend is null ? null : period.Buckets(categoryCoverage)
                        .Select(date => trend.GetValueOrDefault(date) ?? new ItemTrendPoint(date, 0, null)).ToArray());
            })
            .OrderByDescending(item => (decimal)item.Wins / item.Appearances)
            .ThenByDescending(item => item.Appearances)
            .ThenBy(item => item.ItemName, StringComparer.Ordinal)
            .ToList();
        }

        static decimal Rate(int wins, int appearances) =>
            Math.Round((decimal)wins / appearances * 100m, 2, MidpointRounding.AwayFromZero);
    }
}
