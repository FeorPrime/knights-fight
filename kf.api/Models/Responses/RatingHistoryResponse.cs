namespace KnightFight.Api.Models.Responses;

public sealed record RatingResultDto(Guid MatchId, DateTime StartedAt, string Result);
public sealed record DailyRatingDto(DateOnly Date, int Rating, int Change, int Games);
public sealed record RatingHistoryResponse(
    long Id, string Name, int Rating, int Change7Days, int RatedGames, int UniqueOpponents,
    bool IsProvisional, int InitialRating, int PlacementMatches, int PlacementOpponents,
    string Timezone, string DateBasis, List<DailyRatingDto> Days);
