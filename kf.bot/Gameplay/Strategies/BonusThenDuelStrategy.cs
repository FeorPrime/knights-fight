using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class BonusThenDuelStrategy : SituationStrategy
{
    private readonly BonusPursuit _bonus = new();

    public override Command? Decide(TurnSituation situation) =>
        _bonus.Choose(situation, _ => true, preferShortestPath: true)
        ?? (situation.CanAttack ? Command.HitMain : null);
}
