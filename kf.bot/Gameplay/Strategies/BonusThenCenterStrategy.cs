using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class BonusThenCenterStrategy : SituationStrategy
{
    private readonly BonusPursuit _bonus = new();

    public override Command? Decide(TurnSituation situation)
    {
        if (situation.CanAttack)
            return Command.HitMain;

        return _bonus.Choose(situation, bonus => situation.Inside(bonus.Position, 1) &&
            (bonus.Type is BonusType.Ring or BonusType.Bolt ||
             bonus.Type == BonusType.Heart && situation.Me.HitPoints < situation.Me.MaxHitPoints),
            preferShortestPath: false)
            ?? situation.MoveTowardCenter();
    }
}
