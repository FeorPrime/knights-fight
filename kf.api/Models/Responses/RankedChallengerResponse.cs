namespace KnightFight.Api.Models.Responses;

public record RankedChallengerResponse(
    long Id,
    string Name,
    int? Rank,
    int Wins,
    int Losses,
    int Score,
    string? AvatarUrl = null,
    int Draws = 0,
    int Games = 0,
    double WinRate = 0,
    int Rating = 1000,
    int Change7Days = 0,
    int RatedGames = 0,
    int UniqueOpponents = 0,
    bool IsProvisional = true,
    string Status = "not_in_lobby",
    DateTime? LastActive = null,
    DateTime? LastPlayedAt = null,
    Guid? MatchId = null,
    IReadOnlyList<RatingResultDto>? RecentResults = null
);
