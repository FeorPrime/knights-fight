using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace KnightFight.Api.Infrastructure.Services;

public sealed class RatingOptions
{
    public double InitialRating { get; set; } = 1000;
    public double KFactor { get; set; } = 32;
    public int PlacementMatches { get; set; } = 20;
    public int PlacementOpponents { get; set; } = 3;
}

public sealed class RatingService(
    IDbContextFactory<KfContext> factory, IOptions<RatingOptions> options, TimeProvider time)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private RatingSnapshot? _cached;
    private DateTimeOffset _expires;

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

    public async Task<RatingSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_cached is not null && time.GetUtcNow() < _expires) return _cached;
            await using var db = await factory.CreateDbContextAsync(cancellationToken);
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
            _cached = new RatingSnapshot(players, options.Value);
            _expires = time.GetUtcNow().AddSeconds(5);
            return _cached;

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

    public sealed record RatedMatch(Guid Id, DateTime StartedAt, long First, long Second, int Outcome);

    public sealed class PlayerRating(long id, double initialRating)
    {
        public long Id { get; } = id;
        public double Value { get; private set; } = initialRating;
        public int Games { get; private set; }
        public HashSet<long> Opponents { get; } = [];
        public List<RatingResultDto> Results { get; } = [];
        public SortedDictionary<DateOnly, double> Days { get; } = [];

        public void Record(RatedMatch match, long opponent, double change, double actual)
        {
            Value += change;
            Games++;
            Opponents.Add(opponent);
            Results.Add(new RatingResultDto(match.Id, match.StartedAt,
                actual == 1 ? "Win" : actual == 0.5 ? "Draw" : "Loss"));
            Days[DateOnly.FromDateTime(match.StartedAt)] = Value;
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
