using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KnightFight.Api.Infrastructure.Services;

public sealed class RatingOptions
{
    public double InitialRating { get; set; } = 1000;
    public double KFactor { get; set; } = 32;
    public int PlacementMatches { get; set; } = 20;
    public int PlacementOpponents { get; set; } = 3;
    public RatingOptions? Duels { get; set; }
    public RatingOptions? FreeForAll { get; set; }
    public int RatedDuelsPerPairPerDay { get; set; } = 3;
}

public sealed class RatingService(
    IDbContextFactory<KfContext> factory, IOptions<RatingOptions> options, TimeProvider time)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (RatingSnapshot Snapshot, DateTimeOffset Expires)> _cache = [];

    public static bool IsLadder(string? ladder) => ladder is null or "ranked" or "duels" or "4ffa";

    public async Task<IReadOnlyDictionary<string, double>> ReadByNameAsync(string[] names)
    {
        var snapshot = await ReadAsync();
        await using var db = await factory.CreateDbContextAsync();
        var challengers = await db.Challengers.AsNoTracking()
            .Where(challenger => names.Contains(challenger.ChallengerName))
            .Select(challenger => new { challenger.ChallengerName, challenger.Id })
            .ToDictionaryAsync(challenger => challenger.ChallengerName, challenger => challenger.Id);

        return names.ToDictionary(name => name, name => challengers.TryGetValue(name, out var id)
            ? snapshot.For(id).Value
            : snapshot.Options.InitialRating);
    }

    public async Task<RatingSnapshot> ReadAsync(CancellationToken cancellationToken = default, string? ladder = null)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var key = ladder ?? "ranked";
            if (_cache.TryGetValue(key, out var cached) && time.GetUtcNow() < cached.Expires) return cached.Snapshot;
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
            if (key != "ranked")
            {
                var snapshot = await ReadAdditionalAsync(db, key, cancellationToken);
                _cache[key] = (snapshot, time.GetUtcNow().AddSeconds(5));
                return snapshot;
            }
            var matches = await (
                from result in db.MatchResults.AsNoTracking()
                join match in db.Matches.AsNoTracking() on result.MatchId equals match.Id
                join first in db.MatchParticipants.AsNoTracking().Where(p => p.Slot == 1)
                    on match.Id equals first.MatchId
                join second in db.MatchParticipants.AsNoTracking().Where(p => p.Slot == 2)
                    on match.Id equals second.MatchId
                where !match.IsUnranked && match.Lifecycle == MatchLifecycle.Finished &&
                    first.ChallengerId != null && second.ChallengerId != null &&
                    first.ChallengerId != second.ChallengerId
                orderby match.StartedAt, match.Id
                select new RatedMatch(match.Id, match.StartedAt, first.ChallengerId!.Value,
                    second.ChallengerId!.Value, result.Outcome))
                .ToListAsync(cancellationToken);
            var players = new Dictionary<long, PlayerRating>();
            foreach (var match in matches)
            {
                var first = GetPlayer(match.First);
                var second = GetPlayer(match.Second);
                var expected = 1 / (1 + Math.Pow(10, (second.Value - first.Value) / 400));
                var actual = match.Outcome == 0 ? 0.5 : match.Outcome == 1 ? 1 : 0;
                var change = options.Value.KFactor * (actual - expected);
                first.Record(match, second.Id, change, actual);
                second.Record(match, first.Id, -change, 1 - actual);
            }
            var ranked = new RatingSnapshot(players, options.Value);
            _cache[key] = (ranked, time.GetUtcNow().AddSeconds(5));
            return ranked;

            PlayerRating GetPlayer(long id)
            {
                if (!players.TryGetValue(id, out var player))
                    players[id] = player = new PlayerRating(id, options.Value.InitialRating);
                return player;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<RatingSnapshot> ReadAdditionalAsync(KfContext db, string ladder, CancellationToken cancellationToken)
    {
        var policy = (ladder == "duels" ? options.Value.Duels : options.Value.FreeForAll) ?? new RatingOptions();
        var matches = await (from match in db.Matches.AsNoTracking()
            join result in db.MatchResults.AsNoTracking() on match.Id equals result.MatchId
            where match.AdditionalLadder == ladder && match.Lifecycle == MatchLifecycle.Finished
            orderby match.StartedAt, match.Id
            select new { match.Id, match.StartedAt, result.Outcome, result.TerminalTurnNumber }).ToListAsync(cancellationToken);
        var participants = await (from match in db.Matches.AsNoTracking()
            join fighter in db.MatchParticipants.AsNoTracking() on match.Id equals fighter.MatchId
            where match.AdditionalLadder == ladder && match.Lifecycle == MatchLifecycle.Finished
            select fighter).ToListAsync(cancellationToken);
        var rosters = participants.ToLookup(fighter => fighter.MatchId);
        var terminalPayloads = ladder == "4ffa" ? await (from match in db.Matches.AsNoTracking()
            join result in db.MatchResults.AsNoTracking() on match.Id equals result.MatchId
            join turn in db.MatchTurns.AsNoTracking() on new { MatchId = match.Id, TurnNumber = result.TerminalTurnNumber }
                equals new { turn.MatchId, turn.TurnNumber }
            where match.AdditionalLadder == ladder && match.Lifecycle == MatchLifecycle.Finished && turn.PayloadVersion == 2
            select new { turn.MatchId, turn.PayloadJson }).ToDictionaryAsync(turn => turn.MatchId, turn => turn.PayloadJson, cancellationToken)
            : new Dictionary<Guid, string>();
        var players = new Dictionary<long, PlayerRating>();
        var pairCounts = new Dictionary<(long, long, DateOnly), int>();
        foreach (var match in matches)
        {
            var roster = rosters[match.Id].OrderBy(fighter => fighter.Slot).ToArray();
            if (roster.Length != (ladder == "duels" ? 2 : 4) || roster.Any(fighter => fighter.ChallengerId is null)) continue;
            var ids = roster.Select(fighter => fighter.ChallengerId!.Value).ToArray();
            if (ids.Distinct().Count() != ids.Length) continue;
            int[] places;
            if (ladder == "duels")
            {
                var pair = (Math.Min(ids[0], ids[1]), Math.Max(ids[0], ids[1]), DateOnly.FromDateTime(match.StartedAt));
                var count = pairCounts.GetValueOrDefault(pair);
                if (count >= policy.RatedDuelsPerPairPerDay) continue;
                pairCounts[pair] = count + 1;
                places = roster.Select(fighter => match.Outcome == 0 || match.Outcome == fighter.Slot ? 1 : 2).ToArray();
            }
            else
            {
                var payload = terminalPayloads.GetValueOrDefault(match.Id);
                var placements = payload is null ? null : JsonSerializer.Deserialize(payload, AppJsonContext.Default.MatchEventFrameDto)?.State.Placements;
                if (placements?.Count != roster.Length) continue;
                places = roster.Select(fighter => placements.FirstOrDefault(placement => placement.FighterId == fighter.FighterId)?.Place ?? 0).ToArray();
                if (places.Any(place => place is < 1 or > 4)) continue;
            }

            var ratings = ids.Select(id => players.TryGetValue(id, out var player) ? player : players[id] = new PlayerRating(id, policy.InitialRating)).ToArray();
            var before = ratings.Select(player => player.Value).ToArray();
            for (var slot = 0; slot < ratings.Length; slot++)
            {
                var opponents = Enumerable.Range(0, ratings.Length).Where(other => other != slot).ToArray();
                var delta = opponents.Average(other =>
                {
                    var expected = 1 / (1 + Math.Pow(10, (before[other] - before[slot]) / 400));
                    var actual = places[slot] < places[other] ? 1 : places[slot] == places[other] ? 0.5 : 0;
                    return policy.KFactor * (actual - expected);
                });
                var result = places[slot] != 1 ? "Loss" : places.Count(place => place == 1) > 1 ? "Draw" : "Win";
                ratings[slot].Record(match.Id, match.StartedAt, opponents.Select(other => ids[other]), delta, result);
            }
        }
        return new RatingSnapshot(players, policy);
    }

    public sealed record RatedMatch(Guid Id, DateTime StartedAt, long First, long Second, int Outcome);

    public sealed class PlayerRating(long id, double initialRating)
    {
        public long Id { get; } = id;
        public double Value { get; private set; } = initialRating;
        public int Games { get; private set; }
        public HashSet<long> Opponents { get; } = [];
        public List<RatingResultDto> Results { get; } = [];
        public SortedDictionary<DateOnly, double> Days { get; } = [];

        public void Record(RatedMatch match, long opponent, double change, double actual) =>
            Record(match.Id, match.StartedAt, [opponent], change, actual == 1 ? "Win" : actual == 0.5 ? "Draw" : "Loss");

        public void Record(Guid id, DateTime startedAt, IEnumerable<long> opponents, double change, string result)
        {
            Value += change;
            Games++;
            Opponents.UnionWith(opponents);
            Results.Add(new RatingResultDto(id, startedAt, result));
            Days[DateOnly.FromDateTime(startedAt)] = Value;
        }
    }

    public sealed record RatingSnapshot(IReadOnlyDictionary<long, PlayerRating> Players, RatingOptions Options)
    {
        public PlayerRating For(long id) => Players.GetValueOrDefault(id) ?? new PlayerRating(id, Options.InitialRating);
        public bool IsProvisional(PlayerRating player) =>
            player.Games < Options.PlacementMatches || player.Opponents.Count < Options.PlacementOpponents;
        public double Before(PlayerRating player, DateOnly date) =>
            player.Days.LastOrDefault(day => day.Key < date, new KeyValuePair<DateOnly, double>(date, Options.InitialRating)).Value;
        public int Change7Days(PlayerRating player, DateOnly today) =>
            Display(player.Value) - Display(Before(player, today.AddDays(-6)));
        public static int Display(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
    }
}
