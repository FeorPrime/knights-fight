using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class BonusPursuit
{
    private Position? _target;
    private bool _reachedTarget;

    public Command? Choose(TurnSituation situation, Func<Bonus, bool> accepts, bool preferShortestPath)
    {
        if (_target == situation.Me.Position)
            _reachedTarget = true;
        if (_reachedTarget)
            return null;

        var targets = situation.State.Bonuses
            .Where(bonus => !bonus.IsCollected && !bonus.IsDestroyed && accepts(bonus))
            .Select(bonus => bonus.Position)
            .ToHashSet();
        if (targets.Count == 0)
            return null;

        var paths = preferShortestPath ? situation.FindShortestPaths() : situation.Paths;
        var pickup = paths.FirstOrDefault(path => targets.Contains(path.Pose.Position));
        if (pickup is null)
            return null;

        _target = pickup.Pose.Position;
        return pickup.First;
    }
}
