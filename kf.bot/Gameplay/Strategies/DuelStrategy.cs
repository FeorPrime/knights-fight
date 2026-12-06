using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class DuelStrategy : SituationStrategy
{
    public override bool UseTactics => false;

    public override Command? Decide(TurnSituation situation) =>
        situation.CanAttack ? Command.HitMain : null;
}
