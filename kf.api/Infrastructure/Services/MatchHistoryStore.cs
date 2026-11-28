using System.Text.Json;
using KnightFight.Api.Models.Entities;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Engine;
using Microsoft.EntityFrameworkCore;

namespace KnightFight.Api.Infrastructure.Services;

public class MatchHistoryStore(IDbContextFactory<KfContext> contextFactory)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task SaveTurnAsync(MatchEventFrameDto frame, DateTime startedAt)
    {
        var id = Guid.Parse(frame.MatchId);
        var json = JsonSerializer.Serialize(frame, AppJsonContext.Default.MatchEventFrameDto);
        await _gate.WaitAsync();
        try
        {
            await using var db = await contextFactory.CreateDbContextAsync();
            var existing = await db.StoredMatchTurns.FindAsync(id, frame.TurnNumber);
            if (existing == null)
                db.StoredMatchTurns.Add(new StoredMatchTurn { MatchId = id, TurnNumber = frame.TurnNumber, StartedAt = startedAt, FrameJson = json });
            else
            {
                existing.StartedAt = startedAt;
                existing.FrameJson = json;
            }

            if (frame.State.Status == nameof(GameStatus.Finished))
            {
                var f1 = await db.Challengers.FirstAsync(e => e.ChallengerName == frame.State.Fighter1.Name);
                var f2 = await db.Challengers.FirstAsync(e => e.ChallengerName == frame.State.Fighter2.Name);

                var winner = frame.State.Winner;

                if (winner == nameof(GameWinner.Draw))
                {
                    f1.Draws++;
                    f2.Draws++;
                }

                if (winner == nameof(GameWinner.Fighter1))
                {
                    f1.Wins++;
                    f2.Loses++;
                }

                if (winner == nameof(GameWinner.Fighter2))
                {
                    f1.Loses++;
                    f2.Wins++;
                }
                
            }
            
            await db.SaveChangesAsync();
        }
        finally { _gate.Release(); }
    }

    public async Task<List<MatchEventFrameDto>> GetHistoryAsync(Guid id)
    {
        await using var db = await contextFactory.CreateDbContextAsync();
        var rows = await db.StoredMatchTurns.AsNoTracking().Where(t => t.MatchId == id)
            .OrderBy(t => t.TurnNumber).ToListAsync();
        return rows.Select(t => Deserialize(t.FrameJson)).ToList();
    }

    public async Task<List<MatchDto>> GetMatchesAsync()
    {
        await using var db = await contextFactory.CreateDbContextAsync();
        var rows = await db.StoredMatchTurns.AsNoTracking().GroupBy(t => t.MatchId)
            .Select(g => g.OrderByDescending(t => t.TurnNumber).First()).ToListAsync();
        return rows.Select(ToMatch)
            .OrderByDescending(m => m.StartedAt).ToList();
    }

    public async Task<MatchStateDto?> GetStateAsync(Guid id)
    {
        var row = await GetLatestAsync(id);
        return row == null ? null : Deserialize(row.FrameJson).State;
    }

    public async Task<MatchDto?> GetMatchAsync(Guid id)
    {
        var row = await GetLatestAsync(id);
        return row == null ? null : ToMatch(row);
    }

    private async Task<StoredMatchTurn?> GetLatestAsync(Guid id)
    {
        await using var db = await contextFactory.CreateDbContextAsync();
        return await db.StoredMatchTurns.AsNoTracking().Where(t => t.MatchId == id)
            .OrderByDescending(t => t.TurnNumber).FirstOrDefaultAsync();
    }

    private static MatchEventFrameDto Deserialize(string json) =>
        JsonSerializer.Deserialize(json, AppJsonContext.Default.MatchEventFrameDto)
        ?? throw new InvalidOperationException("Stored match frame is null");

    private static MatchDto ToMatch(StoredMatchTurn row)
    {
        var state = Deserialize(row.FrameJson).State;
        return new MatchDto(row.MatchId.ToString(), state.Fighter1.Name, state.Fighter2.Name, state.Status, row.StartedAt);
    }
}