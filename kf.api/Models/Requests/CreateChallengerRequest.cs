namespace KnightFight.Api.Models.Requests;

public record CreateChallengerRequest(string ChallengerName, string Secret);

/*
 * {
 *  "ChallengerName" : "Your bot name",
 *  "Secret" : "password"
 * }
 */