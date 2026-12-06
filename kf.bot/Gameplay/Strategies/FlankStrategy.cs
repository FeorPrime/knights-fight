using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class FlankStrategy : SituationStrategy
{
    public override Command? Decide(TurnSituation situation)
    {
        if (situation.CanAttack && situation.Flanking(situation.Me.Position))
            return Command.HitMain;

        return situation.PreferredAttack(situation.Attacks.Where(path => situation.Flanking(path.Pose.Position)));
    }
}
