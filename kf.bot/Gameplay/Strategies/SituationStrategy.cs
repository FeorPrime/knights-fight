using Kf.Sdk;

namespace KnightFight.Bot;

internal abstract class SituationStrategy
{
    public virtual bool UseTactics => true;

    // A null decision leaves the turn to the shared combat and movement rules.
    public abstract Command? Decide(TurnSituation situation);
}
