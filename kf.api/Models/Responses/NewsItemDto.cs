namespace KnightFight.Api.Models.Responses;

/// <summary>
/// One finished fight for the news feed. <see cref="Outcome"/> is
/// "fighter1" or "fighter2" when the fight had a winner, "draw" otherwise.
/// </summary>
public record NewsItemDto(
    Guid MatchId,
    string Fighter1,
    string Fighter2,
    string Outcome,
    DateTime StartedAt);
