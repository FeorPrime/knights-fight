namespace KnightFight.Api.Models.Responses;

public sealed record OpenDuelResponse(Guid Id, string Challenger, DateTime OpenedAt);
