namespace KnightFight.Api.Models.Responses;

public record MatchDto(
    string Id,
    string Challenger1,
    string Challenger2,
    string Status,
    DateTime StartedAt,
    string Winner = "",
    string? Challenger1AvatarUrl = null,
    string? Challenger2AvatarUrl = null,
    bool IsUnranked = false,
    IReadOnlyList<MatchFighterDto>? Fighters = null
);

public record MatchFighterDto(string Id, string Name, string? AvatarUrl);
