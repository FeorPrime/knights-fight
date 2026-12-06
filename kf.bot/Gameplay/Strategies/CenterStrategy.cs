using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class CenterStrategy : SituationStrategy
{
    public override Command? Decide(TurnSituation situation) =>
        situation.CanAttack ? Command.HitMain : situation.MoveTowardCenter();
}
