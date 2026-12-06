using Kf.Sdk;
using Path = KnightFight.Bot.BotStrategy.Path;

namespace KnightFight.Bot;

internal sealed record TurnSituation(
    MatchState State,
    Fighter Me,
    bool CanAttack,
    Func<Position, bool> NearCenter,
    Func<Position, bool> Flanking,
    Func<Position, int, bool> Inside,
    IReadOnlyList<Path> Paths,
    Func<IReadOnlyList<Path>> FindShortestPaths,
    IEnumerable<Path> Attacks)
{
    public Command? MoveTowardCenter() => NearCenter(Me.Position)
        ? null
        : Paths.FirstOrDefault(path => NearCenter(path.Pose.Position))?.First;

    public Command? PreferredAttack(IEnumerable<Path> candidates) =>
        candidates.FirstOrDefault(path => Inside(path.Pose.Position, 1))?.First
        ?? candidates.FirstOrDefault()?.First;
}
