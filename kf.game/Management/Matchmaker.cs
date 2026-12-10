namespace KnightFight.Game.Management;

/// <summary>
/// A challenger who has declared themselves ready to fight.
/// </summary>
/// <param name="Id">Stable identifier. In the API this is the challenger name.</param>
/// <param name="Name">Display name.</param>
/// <param name="ReadySince">When the challenger declared themselves ready.</param>
public sealed record MatchCandidate(string Id, string Name, DateTime ReadySince)
{
    public double Rating { get; init; }
}

/// <summary>
/// Two challengers that will fight each other.
/// </summary>
public sealed record MatchPair(MatchCandidate First, MatchCandidate Second);

/// <summary>
/// Turns a set of ready challengers into one-on-one pairs.
/// </summary>
public interface IMatchmaker
{
    /// <summary>
    /// Pairs the closest ratings first, breaking ties by queue age and then id.
    /// A candidate without a partner is left out of the result and keeps
    /// waiting for the next call.
    /// </summary>
    IReadOnlyList<MatchPair> PairUp(
        IReadOnlyList<MatchCandidate> candidates,
        Func<MatchCandidate, MatchCandidate, bool>? canPair = null);
}

/// <inheritdoc cref="IMatchmaker" />
public sealed class Matchmaker : IMatchmaker
{
    public IReadOnlyList<MatchPair> PairUp(
        IReadOnlyList<MatchCandidate> candidates,
        Func<MatchCandidate, MatchCandidate, bool>? canPair = null)
    {
        ArgumentNullException.ThrowIfNull(candidates);

        if (candidates.Count < 2)
        {
            return Array.Empty<MatchPair>();
        }

        // The ready set arrives in dictionary order, which is not stable - sort it so the
        // same lobby always produces the same pairing. The id breaks a tie on the clock.
        var ordered = candidates
            .OrderBy(c => c.ReadySince)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .ToArray();

        var pairs = new List<MatchPair>(ordered.Length / 2);
        var possiblePairs =
            from first in Enumerable.Range(0, ordered.Length - 1)
            from second in Enumerable.Range(first + 1, ordered.Length - first - 1)
            orderby Math.Abs(ordered[first].Rating - ordered[second].Rating), first, second
            select (First: first, Second: second);
        var matched = new bool[ordered.Length];
        foreach (var pair in possiblePairs)
        {
            if (matched[pair.First] || matched[pair.Second]) continue;
            if (canPair?.Invoke(ordered[pair.First], ordered[pair.Second]) == false) continue;

            pairs.Add(new MatchPair(ordered[pair.First], ordered[pair.Second]));
            matched[pair.First] = matched[pair.Second] = true;
            if (pairs.Count == ordered.Length / 2) break;
        }

        // Candidates without an eligible partner stay ready for the next round.
        return pairs;
    }
}
