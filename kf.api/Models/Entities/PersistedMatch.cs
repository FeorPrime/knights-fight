namespace KnightFight.Api.Models.Entities;

public enum MatchLifecycle
{
    Active,
    Finished,
    Interrupted
}

public sealed class PersistedMatch
{
    public Guid Id { get; set; }
    public bool IsUnranked { get; set; }
    public string? AdditionalLadder { get; set; }
    public DateTime StartedAt { get; set; }
    public MatchLifecycle Lifecycle { get; set; }
    public int? LatestTurnNumber { get; set; }
    public string? InitialSnapshotJson { get; set; }
}

public sealed class MatchParticipant
{
    public Guid MatchId { get; set; }
    public int Slot { get; set; }
    public required string FighterId { get; set; }
    public required string DisplayName { get; set; }
    public long? ChallengerId { get; set; }
}

public sealed class MatchTurn
{
    public Guid MatchId { get; set; }
    public int TurnNumber { get; set; }
    public int PayloadVersion { get; set; }
    public required string PayloadJson { get; set; }
}

public sealed class MatchResult
{
    public Guid MatchId { get; set; }
    public int TerminalTurnNumber { get; set; }
    // Zero represents a draw. One and two identify the winning slot.
    public int Outcome { get; set; }
    public long? Fighter1CreditedId { get; set; }
    public long? Fighter2CreditedId { get; set; }
}
