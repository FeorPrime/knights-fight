namespace KnightFight.Api.Infrastructure.Services;

/// <summary>
/// A match that has just been created.
/// </summary>
public sealed record StartedMatch(
    Guid Id,
    string Challenger1,
    string Challenger2,
    string Status,
    DateTime StartedAt,
    IReadOnlyList<string>? Fighters = null)
{
    /// <summary>
    /// The opponent of the given player, or null when they are not part of this match.
    /// </summary>
    public string? OpponentFor(string playerName) =>
        Fighters is not null ? null : string.Equals(Challenger1, playerName, StringComparison.OrdinalIgnoreCase) ? Challenger2
        : string.Equals(Challenger2, playerName, StringComparison.OrdinalIgnoreCase) ? Challenger1
        : null;
}

/// <summary>
/// The result of a match-start attempt.
/// </summary>
public sealed record MatchStartOutcome(IReadOnlyList<StartedMatch> StartedMatches)
{
    /// <summary>
    /// The match the given player was placed in, or null when they are still waiting.
    /// </summary>
    public StartedMatch? ForPlayer(string playerName) =>
        StartedMatches.FirstOrDefault(m =>
            string.Equals(m.Challenger1, playerName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(m.Challenger2, playerName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The opponent of the given player, or null when they are still waiting.
    /// </summary>
    public string? OpponentFor(string playerName) => ForPlayer(playerName)?.OpponentFor(playerName);
}

/// <summary>
/// Turns the ready challengers in the lobby into running matches.
/// </summary>
public interface ILobbyMatchService
{
    /// <summary>
    /// Pairs every ready challenger into a match and starts it. Challengers without a
    /// partner keep waiting.
    /// </summary>
    Task<MatchStartOutcome> TryStartMatchesAsync();

    /// <summary>
    /// The match the challenger is currently fighting, or null when they are not in a
    /// running match. Matchmaking separately enforces a short cooldown after a match ends.
    /// </summary>
    StartedMatch? FindRunningMatch(string challengerName);
}
