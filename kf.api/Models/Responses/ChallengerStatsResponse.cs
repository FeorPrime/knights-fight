namespace KnightFight.Api.Models.Responses;

public sealed record ChallengerStatsResponse(
    long Id, string Name, string AvatarUrl, int Wins, int Losses, int Draws,
    ChallengerOpponentDto? BestOpponent, ChallengerOpponentDto? ToughestOpponent,
    EquipmentStatsResponse Equipment, List<ChallengerMatchDto> Matches, int TotalMatches, int Page, int PageSize);

public sealed record ChallengerOpponentDto(long? Id, string Name, int Wins, int Losses, int Draws);

public sealed record ChallengerMatchDto(
    Guid Id, DateTime StartedAt, long? OpponentId, string OpponentName, string Result);
