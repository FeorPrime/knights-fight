using System.Text.Json;
using System.Text.Json.Nodes;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Infrastructure.Services;

public class MatchHistoryStore(IDbContextFactory<KfContext> contextFactory)
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> _preparing = new();

    internal bool IsPreparingTurn(Guid id) => _preparing.ContainsKey(id);
    internal void BeginTurn(Guid id) => _preparing.TryAdd(id, 0);
    internal void EndTurn(Guid id) => _preparing.TryRemove(id, out _);

    public async Task StartMatchAsync(MatchStateDto state, DateTime startedAt, bool isUnranked = false, bool rateDuel = false)
    {
        var id = Guid.Parse(state.MatchId);
        await using var db = await contextFactory.CreateDbContextAsync();
        if (await db.Matches.AnyAsync(match => match.Id == id))
            return;

        var match = await AddMatchAsync(db, id, state, startedAt,
            new JsonObject
            {
                ["version"] = Version(state),
                ["state"] = JsonSerializer.SerializeToNode(state, AppJsonContext.Default.MatchStateDto)
            }.ToJsonString());
        match.IsUnranked = isUnranked || Version(state) == 2;
        if (rateDuel && isUnranked && Version(state) == 1) match.AdditionalLadder = "duels";
        await db.SaveChangesAsync();
    }

    private static async Task<PersistedMatch> AddMatchAsync(
        KfContext db, Guid id, MatchStateDto state, DateTime startedAt, string? initialSnapshot)
    {
        var match = new PersistedMatch { Id = id, StartedAt = startedAt, InitialSnapshotJson = initialSnapshot,
            IsUnranked = Version(state) == 2, AdditionalLadder = Version(state) == 2 ? "4ffa" : null };
        db.Matches.Add(match);
        var fighters = state.Fighters ?? [state.Fighter1, state.Fighter2];
        for (var index = 0; index < fighters.Count; index++)
        {
            var fighter = fighters[index];
            var ids = await db.Challengers.Where(c => c.ChallengerName == fighter.Id)
                .Select(c => c.Id).Take(2).ToListAsync();
            db.MatchParticipants.Add(new MatchParticipant
            {
                MatchId = id,
                Slot = index + 1,
                FighterId = fighter.Id,
                DisplayName = fighter.Name,
                ChallengerId = ids.Count == 1 ? ids[0] : null
            });
        }

        return match;
    }

    public async Task SaveTurnAsync(MatchEventFrameDto frame, DateTime startedAt)
    {
        var id = Guid.Parse(frame.MatchId);
        var version = Version(frame.State);
        var payload = version == 1 ? LegacyMatchImporter.Encode(frame)
            : JsonSerializer.Serialize(frame, AppJsonContext.Default.MatchEventFrameDto);
        await using var db = await contextFactory.CreateDbContextAsync();
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync() : null;
            if (transaction is not null)
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"SELECT 1 FROM \"Matches\" WHERE \"Id\" = {id} FOR UPDATE");

            var existing = await db.MatchTurns.FindAsync(id, frame.TurnNumber);
            if (existing is not null)
            {
                if (existing.PayloadVersion != version ||
                    !JsonNode.DeepEquals(JsonNode.Parse(existing.PayloadJson), JsonNode.Parse(payload)))
                    throw new InvalidDataException($"Conflicting match {id} turn {frame.TurnNumber}.");
                return;
            }

            var match = await db.Matches.FindAsync(id)
                ?? await AddMatchAsync(db, id, frame.State, startedAt, null);
            if (match.Lifecycle != MatchLifecycle.Active ||
                (match.LatestTurnNumber is int head && frame.TurnNumber != head + 1) ||
                (match.LatestTurnNumber is null && match.InitialSnapshotJson is not null && frame.TurnNumber != 1))
                throw new InvalidDataException($"Match {id} cannot append turn {frame.TurnNumber}.");

            await db.SaveChangesAsync();
            db.MatchTurns.Add(new MatchTurn
            {
                MatchId = id, TurnNumber = frame.TurnNumber, PayloadVersion = version, PayloadJson = payload
            });
            if (version == 1) db.StoredMatchTurns.Add(new StoredMatchTurn
            {
                MatchId = id, TurnNumber = frame.TurnNumber, StartedAt = match.StartedAt,
                FrameJson = JsonSerializer.Serialize(frame, AppJsonContext.Default.MatchEventFrameDto)
            });
            await db.SaveChangesAsync();
            match.LatestTurnNumber = frame.TurnNumber;
            if (frame.State.Status == "Finished")
            {
                match.Lifecycle = MatchLifecycle.Finished;
                await RecordResultAsync(db, id, frame, match.IsUnranked);
            }

            await db.SaveChangesAsync();
            if (transaction is not null)
                await transaction.CommitAsync();
        });
    }

    private static async Task RecordResultAsync(KfContext db, Guid id, MatchEventFrameDto frame, bool isUnranked)
    {
        var outcome = frame.State.Winner switch
        {
            "Draw" => 0, "Fighter1" => 1, "Fighter2" => 2,
            "Fighter3" when frame.State.Fighters?.Count == 4 => 3,
            "Fighter4" when frame.State.Fighters?.Count == 4 => 4,
            _ => throw new InvalidDataException($"Match {id} finished without an outcome.")
        };
        var slots = await Participants(db, id);
        var result = new MatchResult { MatchId = id, TerminalTurnNumber = frame.TurnNumber, Outcome = outcome };
        db.MatchResults.Add(result);
        var turns = await db.MatchTurns.AsNoTracking().Where(turn => turn.MatchId == id &&
            turn.TurnNumber < frame.TurnNumber).ToListAsync();
        var frames = turns.Select(turn => RestoreFrame(turn, slots)).Append(frame);
        db.MatchItemUses.AddRange(MatchItemUseRecorder.CreateFacts(id, frame.State, frames));
        if (slots.Count != 2) return;
        if (slots[0].ChallengerId is not long first || slots[1].ChallengerId is not long second || first == second)
            return;

        // Lock and update in challenger ID order for concurrent transactions.
        var credits = new[] { (Id: first, Slot: 1), (Id: second, Slot: 2) }.OrderBy(c => c.Id);
        if (db.Database.IsRelational())
        {
            foreach (var credit in credits)
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Challengers\" WHERE \"Id\" = {credit.Id} FOR UPDATE");
        }

        var challengers = await db.Challengers.Where(c => c.Id == first || c.Id == second)
            .OrderBy(c => c.Id).ToListAsync();
        if (challengers.Count != 2)
            return;

        result.Fighter1CreditedId = first;
        result.Fighter2CreditedId = second;
        if (isUnranked) return;
        foreach (var challenger in challengers)
        {
            var slot = challenger.Id == first ? 1 : 2;
            if (outcome == 0) challenger.Draws++;
            else if (outcome == slot) challenger.Wins++;
            else challenger.Loses++;
        }
    }

    public async Task<List<MatchEventFrameDto>> GetHistoryAsync(Guid id)
    {
        await using var db = await contextFactory.CreateDbContextAsync();
        var rows = await db.MatchTurns.AsNoTracking().Where(t => t.MatchId == id)
            .OrderBy(t => t.TurnNumber).ToListAsync();
        if (rows.Count == 0)
            return [];

        var slots = await Participants(db, id);
        return rows.Select(turn => RestoreFrame(turn, slots)).ToList();
    }

    private static int Version(MatchStateDto state) => state.Fighters?.Count == 4 ? 2 : 1;

    private static MatchEventFrameDto RestoreFrame(MatchTurn turn, IReadOnlyList<MatchParticipant> slots) =>
        turn.PayloadVersion switch
        {
            1 => LegacyMatchImporter.RestoreFrame(turn, slots[0], slots[1]),
            2 => JsonSerializer.Deserialize(turn.PayloadJson, AppJsonContext.Default.MatchEventFrameDto)
                ?? throw new InvalidDataException("Four-fighter frame is missing."),
            _ => throw new InvalidDataException($"Unsupported turn payload version {turn.PayloadVersion}.")
        };

    private static Task<List<MatchParticipant>> Participants(KfContext db, Guid id) =>
        db.MatchParticipants.AsNoTracking().Where(p => p.MatchId == id).OrderBy(p => p.Slot).ToListAsync();

    private static IQueryable<MatchSummary> Summaries(KfContext db) =>
        from match in db.Matches
        join first in db.MatchParticipants.Where(p => p.Slot == 1) on match.Id equals first.MatchId
        join second in db.MatchParticipants.Where(p => p.Slot == 2) on match.Id equals second.MatchId
        select new MatchSummary
        {
            Id = match.Id, StartedAt = match.StartedAt, Lifecycle = match.Lifecycle, IsUnranked = match.IsUnranked,
            IsFreeForAll = match.AdditionalLadder == "4ffa",
            First = first.DisplayName, Second = second.DisplayName,
            FirstId = first.ChallengerId, SecondId = second.ChallengerId
        };

    private sealed class MatchSummary
    {
        public Guid Id { get; init; }
        public DateTime StartedAt { get; init; }
        public MatchLifecycle Lifecycle { get; init; }
        public bool IsUnranked { get; init; }
        public bool IsFreeForAll { get; init; }
        public required string First { get; init; }
        public required string Second { get; init; }
        public long? FirstId { get; init; }
        public long? SecondId { get; init; }
        public int? Outcome { get; set; }

        public MatchDto ToDto(IEnumerable<MatchParticipant>? slots = null) => new(Id.ToString(), First, Second,
            Lifecycle == MatchLifecycle.Finished ? "Finished" : "InProgress", StartedAt,
            Outcome == 0 ? "Draw" : Outcome is int slot ? $"Fighter{slot}" : "",
            FirstId is long firstId ? AvatarUrl.For(firstId) : null,
            SecondId is long secondId ? AvatarUrl.For(secondId) : null, IsUnranked,
            slots?.OrderBy(fighter => fighter.Slot).Select(fighter => new MatchFighterDto(fighter.FighterId,
                fighter.DisplayName, fighter.ChallengerId is long id ? AvatarUrl.For(id) : null)).ToArray());
    }

    public async Task<List<MatchDto>> GetMatchesAsync(bool activeOnly = false, bool includeRoster = false)
    {
        await using var db = await contextFactory.CreateDbContextAsync();
        var query = Summaries(db);
        if (!includeRoster) query = query.Where(match => !match.IsFreeForAll);
        if (activeOnly)
            query = query.Where(m => m.Lifecycle == MatchLifecycle.Active);
        var matches = await query.OrderByDescending(m => m.StartedAt).ThenBy(m => m.Id).ToListAsync();
        var results = await db.MatchResults.AsNoTracking().ToDictionaryAsync(result => result.MatchId, result => result.Outcome);
        foreach (var match in matches)
            if (results.TryGetValue(match.Id, out var outcome)) match.Outcome = outcome;
        var rosterIds = matches.Where(match => match.IsFreeForAll).Select(match => match.Id).ToArray();
        var slots = (await db.MatchParticipants.AsNoTracking().Where(fighter => rosterIds.Contains(fighter.MatchId))
            .ToListAsync()).ToLookup(fighter => fighter.MatchId);
        return matches.Select(match => match.ToDto(match.IsFreeForAll ? slots[match.Id] : null)).ToList();
    }

    public async Task<List<NewsItemDto>> GetRecentResultsAsync(int limit)
    {
        await using var db = await contextFactory.CreateDbContextAsync();
        return await (from match in Summaries(db)
                      join result in db.MatchResults on match.Id equals result.MatchId
                      where !match.IsFreeForAll
                      orderby match.StartedAt descending, match.Id
                      select new NewsItemDto(match.Id, match.First, match.Second,
                          result.Outcome == 0 ? "draw" : result.Outcome == 1 ? "fighter1" : "fighter2",
                          match.StartedAt)).Take(limit).ToListAsync();
    }

    public async Task<MatchStateDto?> GetStateAsync(Guid id)
    {
        await using var db = await contextFactory.CreateDbContextAsync();
        var match = await db.Matches.FindAsync(id);
        if (match is null)
            return null;

        MatchStateDto? state;
        if (match.LatestTurnNumber is not int head)
        {
            state = match.InitialSnapshotJson is string initial ? ReadInitialSnapshot(initial) : null;
        }
        else
        {
            var turn = await db.MatchTurns.FindAsync(id, head)
                ?? throw new InvalidDataException($"Match {id} head is missing.");
            var turnParticipants = await Participants(db, id);
            state = RestoreFrame(turn, turnParticipants).State;
        }

        var slots = await Participants(db, id);
        return state is null ? null : state with
        {
            Fighter1AvatarUrl = slots.ElementAtOrDefault(0)?.ChallengerId is long firstId ? AvatarUrl.For(firstId) : null,
            Fighter2AvatarUrl = slots.ElementAtOrDefault(1)?.ChallengerId is long secondId ? AvatarUrl.For(secondId) : null
        };
    }

    private static MatchStateDto ReadInitialSnapshot(string json)
    {
        var snapshot = JsonNode.Parse(json);
        if (snapshot?["version"]?.GetValue<int>() is not (1 or 2))
            throw new InvalidDataException("Unsupported initial match snapshot version.");

        return snapshot["state"].Deserialize(AppJsonContext.Default.MatchStateDto)
            ?? throw new InvalidDataException("Initial match snapshot is missing.");
    }

    public async Task<MatchDto?> GetMatchAsync(Guid id, bool includeRoster = false)
    {
        await using var db = await contextFactory.CreateDbContextAsync();
        var summary = await Summaries(db).SingleOrDefaultAsync(m => m.Id == id);
        if (summary is null || (summary.IsFreeForAll && !includeRoster)) return null;
        summary.Outcome = await db.MatchResults.AsNoTracking().Where(result => result.MatchId == id)
            .Select(result => (int?)result.Outcome).SingleOrDefaultAsync();
        return summary.ToDto(summary.IsFreeForAll ? await Participants(db, id) : null);
    }
}
