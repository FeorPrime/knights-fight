namespace KnightFight.Api.Models.Entities;

public class StoredMatchTurn
{
    public Guid MatchId { get; set; }
    public int TurnNumber { get; set; }
    public DateTime StartedAt { get; set; }
    public string FrameJson { get; set; } = null!;
}