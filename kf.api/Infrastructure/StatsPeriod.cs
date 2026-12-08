using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;

namespace KnightFight.Api.Infrastructure;

internal sealed record StatsPeriod(DateTime? Start, DateTime End, int DaysPerBucket)
{
    public static bool TryResolve(string? value, out StatsPeriod period, TimeProvider? time = null)
    {
        var end = (time ?? TimeProvider.System).GetUtcNow().UtcDateTime.Date.AddDays(1);
        period = value switch
        {
            "7d" => new(end.AddDays(-7), end, 1),
            "30d" => new(end.AddDays(-30), end, 1),
            "90d" => new(end.AddDays(-90), end, 7),
            _ => new(null, end, 0)
        };
        return value is null or "all" or "7d" or "30d" or "90d";
    }

    public IQueryable<PersistedMatch> Filter(IQueryable<PersistedMatch> matches) =>
        Start is DateTime start ? matches.Where(match => match.StartedAt >= start && match.StartedAt < End) : matches;

    public DateTime Bucket(DateTime date) => Start is DateTime start
        ? start.AddDays((date.Date - start).Days / DaysPerBucket * DaysPerBucket)
        : new DateTime(date.Year, date.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    public IEnumerable<DateTime> Buckets(DateTime firstCovered)
    {
        for (var date = Bucket(firstCovered); date < End;
             date = DaysPerBucket == 0 ? date.AddMonths(1) : date.AddDays(DaysPerBucket))
            yield return date;
    }

    public StatsRange Describe(DateTime? firstCovered) => new(Start, End, firstCovered);
}
