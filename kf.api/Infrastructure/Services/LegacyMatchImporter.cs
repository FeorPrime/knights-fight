using System.Text.Json;
using System.Text.Json.Nodes;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Infrastructure.Services;

public sealed class LegacyMatchImporter(DbContextOptions<KfContext> options, TextWriter report)
{
    public async Task<int> RunAsync(bool apply, CancellationToken cancellationToken = default, bool includeImported = true)
    {
        await using var inventory = new KfContext(options);
        var source = inventory.StoredMatchTurns.AsQueryable();
        if (!includeImported)
            source = source.Where(row => !inventory.MatchTurns.Any(t =>
                t.MatchId == row.MatchId && t.TurnNumber == row.TurnNumber));
        var ids = await source.Select(row => row.MatchId)
            .Distinct().OrderBy(id => id).ToListAsync(cancellationToken);

        var baseline = await ReadCountersAsync(inventory, cancellationToken);
        var attributable = new Dictionary<long, (int Wins, int Losses, int Draws)>();
        var rejected = 0;
        var acceptedTurns = 0;

        foreach (var id in ids)
        {
            await using var db = new KfContext(options);
            try
            {
                var (turnCount, outcome, first, second) = await ImportMatchAsync(db, id, apply, cancellationToken);
                acceptedTurns += turnCount;
                if (outcome is int result && first is long firstId && second is long secondId && firstId != secondId)
                {
                    Count(firstId, result, 1);
                    Count(secondId, result, 2);
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException)
            {
                rejected++;
                await report.WriteLineAsync($"{id}: rejected: {ex.Message}");
            }
        }

        var (itemUseFacts, itemUseRejected) = await BackfillItemUsesAsync(apply, cancellationToken);
        await report.WriteLineAsync(
            $"{(apply ? "Backfill" : "Inventory")}: {ids.Count - rejected}/{ids.Count} matches accepted, {acceptedTurns} turns accepted, {rejected} matches rejected.");
        await report.WriteLineAsync(
            $"{(apply ? "Backfilled" : "Found")} {itemUseFacts} match item-use facts; {itemUseRejected} matches rejected.");
        foreach (var counter in baseline)
        {
            var observed = attributable.GetValueOrDefault(counter.Id);
            if (includeImported && observed != (counter.Wins, counter.Loses, counter.Draws))
                await report.WriteLineAsync(
                    $"Challenger {counter.Id}: counters {(counter.Wins, counter.Loses, counter.Draws)}, attributable history {observed} (wins, losses, draws).");
        }

        if (!baseline.SequenceEqual(await ReadCountersAsync(inventory, cancellationToken)))
        {
            await report.WriteLineAsync("Challenger counters changed during the run. Verify no other writer is running.");
            return 1;
        }

        return rejected == 0 && itemUseRejected == 0 ? 0 : 1;

        void Count(long id, int outcome, int slot)
        {
            var (wins, losses, draws) = attributable.GetValueOrDefault(id);
            attributable[id] = outcome switch
            {
                0 => (wins, losses, draws + 1),
                _ when outcome == slot => (wins + 1, losses, draws),
                _ => (wins, losses + 1, draws)
            };
        }
    }

    private async Task<(int FactCount, int Rejected)> BackfillItemUsesAsync(bool apply, CancellationToken ct)
    {
        await using var inventory = new KfContext(options);
        var ids = await inventory.MatchResults.AsNoTracking()
            .Where(result => !inventory.MatchItemUses.Any(use => use.MatchId == result.MatchId))
            .Select(result => result.MatchId).OrderBy(id => id).ToListAsync(ct);
        var factCount = 0;
        var rejected = 0;

        foreach (var id in ids)
        {
            await using var db = new KfContext(options);
            try
            {
                await using var transaction = apply && db.Database.IsRelational()
                    ? await db.Database.BeginTransactionAsync(ct) : null;
                if (transaction is not null)
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"SELECT 1 FROM \"Matches\" WHERE \"Id\" = {id} FOR UPDATE", ct);

                var result = await db.MatchResults.AsNoTracking().SingleOrDefaultAsync(row => row.MatchId == id, ct);
                if (result is null || await db.MatchItemUses.AnyAsync(use => use.MatchId == id, ct))
                    continue;

                var turns = await db.MatchTurns.AsNoTracking()
                    .Where(row => row.MatchId == id && row.TurnNumber <= result.TerminalTurnNumber)
                    .OrderBy(row => row.TurnNumber).ToListAsync(ct);
                if (turns.LastOrDefault()?.TurnNumber != result.TerminalTurnNumber)
                    throw new InvalidDataException($"Match {id} is missing its terminal turn.");
                var participants = await db.MatchParticipants.AsNoTracking().Where(p => p.MatchId == id)
                    .OrderBy(p => p.Slot).ToListAsync(ct);
                if (participants.Count != 2 || participants[0].Slot != 1 || participants[1].Slot != 2)
                    throw new InvalidDataException($"Match {id} does not have two ordered participants.");

                var frame = RestoreFrame(turns[^1], participants[0], participants[1]);
                var outcome = frame.State.Winner switch
                {
                    "Draw" => 0,
                    "Fighter1" => 1,
                    "Fighter2" => 2,
                    _ => -1
                };
                if (frame.State.Status != "Finished" || outcome != result.Outcome ||
                    !ValidFighter(frame.State.Fighter1) || !ValidFighter(frame.State.Fighter2))
                    throw new InvalidDataException($"Match {id} terminal turn does not agree with its result.");

                var frames = turns.SkipLast(1).Select(turn => RestoreFrame(turn, participants[0], participants[1])).Append(frame);
                var facts = MatchItemUseRecorder.CreateFacts(id, frame.State, frames);
                if (apply)
                {
                    db.MatchItemUses.AddRange(facts);
                    await db.SaveChangesAsync(ct);
                    if (transaction is not null)
                        await transaction.CommitAsync(ct);
                }

                factCount += facts.Count;
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException)
            {
                rejected++;
                await report.WriteLineAsync($"{id}: item-use facts rejected: {ex.Message}");
            }
        }

        return (factCount, rejected);
    }

    private sealed record Counters(long Id, int Wins, int Loses, int Draws);

    private static Task<List<Counters>> ReadCountersAsync(KfContext db, CancellationToken ct) =>
        db.Challengers.OrderBy(c => c.Id)
            .Select(c => new Counters(c.Id, c.Wins, c.Loses, c.Draws)).ToListAsync(ct);

    private async Task<(int TurnCount, int? Outcome, long? First, long? Second)> ImportMatchAsync(KfContext db, Guid id, bool apply, CancellationToken ct)
    {
        await using var transaction = apply && db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(ct) : null;
        var rows = await db.StoredMatchTurns.AsNoTracking().Where(row => row.MatchId == id)
            .OrderBy(row => row.TurnNumber).ToListAsync(ct);
        var frames = rows.Select(Parse).ToList();
        var first = frames[0].State;
        var last = frames[^1].State;
        var start = rows[0].StartedAt;

        if (frames.Take(frames.Count - 1).Any(frame => frame.State.Status == "Finished"))
            throw new InvalidDataException("A finished turn precedes another recorded turn.");

        if (rows.Any(row => row.StartedAt != start) || frames.Any(frame =>
                Identity(frame.State.Fighter1) != Identity(first.Fighter1) ||
                Identity(frame.State.Fighter2) != Identity(first.Fighter2)))
            throw new InvalidDataException("Start time or participant identity changes across turns.");

        if (rows.Zip(rows.Skip(1)).Any(pair => (long)pair.Second.TurnNumber - pair.First.TurnNumber != 1))
            await report.WriteLineAsync($"{id}: turn gaps preserved.");

        var participants = new[]
        {
            await ParticipantAsync(db, id, 1, first.Fighter1, start, ct),
            await ParticipantAsync(db, id, 2, first.Fighter2, start, ct)
        };
        var turns = frames.Select(frame => new MatchTurn
        {
            MatchId = id,
            TurnNumber = frame.TurnNumber,
            PayloadVersion = 1,
            PayloadJson = Encode(frame)
        }).ToList();

        for (var index = 0; index < turns.Count; index++)
        {
            var restored = RestoreFrame(turns[index], participants[0], participants[1]);
            if (!JsonNode.DeepEquals(JsonSerializer.SerializeToNode(frames[index], AppJsonContext.Default.MatchEventFrameDto),
                    JsonSerializer.SerializeToNode(restored, AppJsonContext.Default.MatchEventFrameDto)))
                throw new InvalidDataException($"Turn {turns[index].TurnNumber} does not round-trip.");
        }

        var outcome = last.Winner switch
        {
            "Draw" => 0,
            "Fighter1" => 1,
            "Fighter2" => 2,
            _ => (int?)null
        };
        var imported = (rows.Count, outcome, participants[0].ChallengerId, participants[1].ChallengerId);
        var lifecycle = outcome.HasValue ? MatchLifecycle.Finished : MatchLifecycle.Interrupted;
        var existing = await db.Matches.FindAsync([id], ct);
        if (existing is not null)
        {
            var storedParticipants = await db.MatchParticipants.Where(p => p.MatchId == id)
                .OrderBy(p => p.Slot).ToListAsync(ct);
            var storedTurns = await db.MatchTurns.Where(t => t.MatchId == id)
                .OrderBy(t => t.TurnNumber).ToListAsync(ct);
            var storedResult = await db.MatchResults.FindAsync([id], ct);

            if (existing.StartedAt != start || existing.LatestTurnNumber != last.TurnNumber ||
                existing.Lifecycle != lifecycle || existing.InitialSnapshotJson is not null ||
                !storedParticipants.Select(p => (p.Slot, p.FighterId, p.DisplayName, p.ChallengerId))
                    .SequenceEqual(participants.Select(p => (p.Slot, p.FighterId, p.DisplayName, p.ChallengerId))) ||
                storedTurns.Count != turns.Count || storedTurns.Zip(turns).Any(pair =>
                    pair.First.TurnNumber != pair.Second.TurnNumber ||
                    pair.First.PayloadVersion != pair.Second.PayloadVersion ||
                    !JsonNode.DeepEquals(JsonNode.Parse(pair.First.PayloadJson), JsonNode.Parse(pair.Second.PayloadJson))) ||
                (outcome.HasValue
                    ? storedResult is null || storedResult.Outcome != outcome.Value ||
                      storedResult.TerminalTurnNumber != last.TurnNumber ||
                      storedResult.Fighter1CreditedId is not null || storedResult.Fighter2CreditedId is not null
                    : storedResult is not null))
                throw new InvalidDataException("Existing normalized data differs from the expected import.");

            return imported;
        }

        if (!apply)
            return imported;

        var match = new PersistedMatch { Id = id, StartedAt = start, Lifecycle = lifecycle };
        db.Matches.Add(match);
        db.MatchParticipants.AddRange(participants);
        db.MatchTurns.AddRange(turns);
        await db.SaveChangesAsync(ct);

        match.LatestTurnNumber = last.TurnNumber;
        if (outcome is int result)
        {
            db.MatchResults.Add(new MatchResult
            {
                MatchId = id,
                TerminalTurnNumber = last.TurnNumber,
                Outcome = result
            });
        }

        await db.SaveChangesAsync(ct);
        if (transaction is not null)
            await transaction.CommitAsync(ct);
        return imported;
    }

    private async Task<MatchParticipant> ParticipantAsync(
        KfContext db, Guid matchId, int slot, FighterStateDto fighter, DateTime start, CancellationToken ct)
    {
        var candidates = await db.Challengers.Where(c => c.ChallengerName == fighter.Name)
            .Select(c => new { c.Id, c.ChallengerName, c.CreatedAt }).ToListAsync(ct);
        var exact = candidates.Where(c => c.ChallengerName == fighter.Name).ToList();
        long? challengerId = exact.Count == 1 && exact[0].CreatedAt <= start && fighter.Id == fighter.Name
            ? exact[0].Id : null;
        if (challengerId is null)
            await report.WriteLineAsync($"{matchId}: slot {slot} has no verified challenger link.");

        return new MatchParticipant
        {
            MatchId = matchId,
            Slot = slot,
            FighterId = fighter.Id,
            DisplayName = fighter.Name,
            ChallengerId = challengerId
        };
    }

    private static (string Id, string Name) Identity(FighterStateDto fighter) => (fighter.Id, fighter.Name);

    private static MatchEventFrameDto Parse(StoredMatchTurn row)
    {
        var typeInfo = AppJsonContext.Default.MatchEventFrameDto;
        var frame = JsonSerializer.Deserialize(row.FrameJson, typeInfo);
        if (frame is null || frame.State is null ||
            !JsonNode.DeepEquals(JsonNode.Parse(row.FrameJson), JsonSerializer.SerializeToNode(frame, typeInfo)) ||
            frame.Kind != "turn" || row.MatchId == Guid.Empty || row.TurnNumber < 0 ||
            !Guid.TryParse(frame.MatchId, out var frameId) || frameId != row.MatchId ||
            !Guid.TryParse(frame.State.MatchId, out var stateId) || stateId != row.MatchId ||
            frame.TurnNumber != row.TurnNumber || frame.State.TurnNumber != row.TurnNumber ||
            row.StartedAt.Kind != DateTimeKind.Utc)
            throw new InvalidDataException($"Turn {row.TurnNumber} has an invalid shape or identity.");

        var state = frame.State;
        var validOutcome = state.Status switch
        {
            "Finished" => state.Winner is "Draw" or "Fighter1" or "Fighter2",
            "InProgress" => state.Winner == "None",
            _ => false
        };
        if (!validOutcome || !ValidFighter(state.Fighter1) || !ValidFighter(state.Fighter2) ||
            state.BoundsMin is null || state.BoundsMax is null ||
            state.Bonuses is null || state.Bonuses.Any(b => b?.Position is null || string.IsNullOrEmpty(b.Type)) ||
            frame.Events is null || frame.Events.Any(e => e is null || string.IsNullOrEmpty(e.EventType) || e.Description is null))
            throw new InvalidDataException($"Turn {row.TurnNumber} has invalid state or events.");

        return frame;
    }

    private static bool ValidFighter(FighterStateDto? fighter) =>
        fighter is not null && !string.IsNullOrWhiteSpace(fighter.Id) && !string.IsNullOrWhiteSpace(fighter.Name) &&
        fighter.Position is not null && fighter.ActiveBonuses is not null &&
        fighter.ActiveBonuses.All(b => !string.IsNullOrEmpty(b)) &&
        !string.IsNullOrEmpty(fighter.Direction) && !string.IsNullOrEmpty(fighter.MainWeapon) &&
        !string.IsNullOrEmpty(fighter.OffhandItem);

    public static MatchEventFrameDto RestoreFrame(MatchTurn turn, MatchParticipant first, MatchParticipant second)
    {
        if (turn.PayloadVersion != 1)
            throw new InvalidDataException($"Unsupported turn payload version {turn.PayloadVersion}.");

        var payload = JsonNode.Parse(turn.PayloadJson)!.AsObject();
        payload["matchId"] = turn.MatchId.ToString();
        payload["turnNumber"] = turn.TurnNumber;
        payload["kind"] = "turn";
        var state = payload["state"]!.AsObject();
        state["matchId"] = turn.MatchId.ToString();
        state["turnNumber"] = turn.TurnNumber;
        RestoreIdentity(state["fighter1"]!.AsObject(), first);
        RestoreIdentity(state["fighter2"]!.AsObject(), second);
        return payload.Deserialize(AppJsonContext.Default.MatchEventFrameDto)
            ?? throw new InvalidDataException("Normalized turn payload is null.");
    }

    private static void RestoreIdentity(JsonObject fighter, MatchParticipant participant)
    {
        fighter["id"] = participant.FighterId;
        fighter["name"] = participant.DisplayName;
    }

    internal static string Encode(MatchEventFrameDto frame)
    {
        var payload = JsonSerializer.SerializeToNode(frame, AppJsonContext.Default.MatchEventFrameDto)!.AsObject();
        payload.Remove("matchId");
        payload.Remove("turnNumber");
        payload.Remove("kind");
        var state = payload["state"]!.AsObject();
        state.Remove("matchId");
        state.Remove("turnNumber");
        foreach (var slot in new[] { "fighter1", "fighter2" })
        {
            var fighter = state[slot]!.AsObject();
            fighter.Remove("id");
            fighter.Remove("name");
        }

        return payload.ToJsonString();
    }
}
