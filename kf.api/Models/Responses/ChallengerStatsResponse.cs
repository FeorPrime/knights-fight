namespace KnightFight.Api.Models.Responses;

public sealed record ChallengerStatsResponse(
    long Id, string Name, string AvatarUrl, int Wins, int Losses, int Draws,
    ChallengerOpponentDto? BestOpponent, ChallengerOpponentDto? ToughestOpponent,
    EquipmentStatsResponse Equipment, List<ChallengerMatchDto> Matches, int TotalMatches, int Page, int PageSize,
    StatsRange? Period = null, IReadOnlyList<ResultTrendPoint>? Trend = null,
    int UnrankedWins = 0, int UnrankedLosses = 0, int UnrankedDraws = 0);

public sealed record ChallengerOpponentDto(long? Id, string Name, int Wins, int Losses, int Draws)
{
    public string? AvatarUrl => Id is long id ? Mappers.AvatarUrl.For(id) : null;
}

public sealed record ChallengerMatchDto(
    Guid Id, DateTime StartedAt, long? OpponentId, string OpponentName, string Result, bool IsUnranked = false)
{
    public string? OpponentAvatarUrl => OpponentId is long id ? Mappers.AvatarUrl.For(id) : null;
}
