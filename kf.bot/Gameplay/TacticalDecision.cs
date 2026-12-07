using Kf.Sdk;

namespace KnightFight.Bot;

internal static class TacticalDecision
{
    private static readonly Command?[] Actions =
        [null, Command.Move, Command.TurnLeft, Command.TurnRight, Command.HitMain, Command.HitOff];

    internal readonly record struct Option(Command? Action, int SafeResponses, double Score);

    public static Command? Choose(MatchState state, bool first, Command? preferred, bool adaptive) =>
        EvaluateOptions(state, first, preferred, !adaptive)
            .OrderByDescending(option => option.SafeResponses)
            .ThenByDescending(option => option.Score)
            .First().Action;

    internal static IEnumerable<Option> EvaluateOptions(MatchState state, bool first,
        Command? preferred, bool stopAtSafePreferred = false)
    {
        var me = first ? state.Fighter1 : state.Fighter2;
        var enemy = first ? state.Fighter2 : state.Fighter1;
        var safety = new Dictionary<(Position, Direction, string, bool), bool>();
        foreach (var action in Actions)
        {
            var worst = double.PositiveInfinity;
            double total = 0;
            var safeResponses = 0;
            foreach (var response in Actions)
            {
                var result = TurnSimulator.Resolve(state, first, action, response);
                var mine = first ? result.State.Fighter1 : result.State.Fighter2;
                var theirs = first ? result.State.Fighter2 : result.State.Fighter1;
                var key = (mine.Position, mine.Direction, string.Join(',', mine.ActiveBonuses), theirs.IsAlive);
                if (!safety.TryGetValue(key, out var escape))
                {
                    escape = !theirs.IsAlive || FieldSafety.CanSurvive(result.State, mine);
                    safety[key] = escape;
                }
                var safe = !result.FieldDamage && escape;
                if (safe) safeResponses++;
                var score = Evaluate(result.State, mine, theirs, me, enemy);
                if (!safe) score -= 10000;
                worst = Math.Min(worst, score);
                total += score;
            }
            if (stopAtSafePreferred && action == preferred && safeResponses == Actions.Length)
            {
                yield return new Option(action, safeResponses, double.PositiveInfinity);
                yield break;
            }
            var value = worst + total / Actions.Length * 0.15;
            if (action == preferred) value += 2;
            yield return new Option(action, safeResponses, value);
        }
    }

    private static double Evaluate(MatchState state, Fighter me, Fighter enemy, Fighter before, Fighter enemyBefore)
    {
        if (!me.IsAlive) return enemy.IsAlive ? -5000 : -2500;
        if (!enemy.IsAlive) return 5000;
        var distance = Math.Abs(me.Position.X - enemy.Position.X) + Math.Abs(me.Position.Y - enemy.Position.Y);
        var centerX = (state.BoundsMin.X + state.BoundsMax.X) / 2.0;
        var centerY = (state.BoundsMin.Y + state.BoundsMax.Y) / 2.0;
        var margin = Math.Min(Math.Min(me.Position.X - state.BoundsMin.X, state.BoundsMax.X - me.Position.X),
            Math.Min(me.Position.Y - state.BoundsMin.Y, state.BoundsMax.Y - me.Position.Y));
        double score = (me.HitPoints - before.HitPoints) * 120 + (enemyBefore.HitPoints - enemy.HitPoints) * 110;
        score += Math.Min(2, margin) * 3;
        score -= (Math.Abs(me.Position.X - centerX) + Math.Abs(me.Position.Y - centerY)) * 0.7;
        var desiredDistance = me.MainWeapon == MainWeapon.Bow ? 3 : me.MainWeapon == MainWeapon.Spear ? 2 : 1;
        score -= Math.Abs(distance - desiredDistance) * 1.5;
        score += me.ActiveBonuses.Count(b => b.Equals("Ring", StringComparison.OrdinalIgnoreCase)) * 45;
        score += me.ActiveBonuses.Count(b => b.Equals("Horse", StringComparison.OrdinalIgnoreCase)) * 5;
        score -= me.ActiveBonuses.Count(b => b.Equals("Reverse", StringComparison.OrdinalIgnoreCase)) * 10;
        if (enemy.OffhandItem == OffhandItem.Hammer && distance <= 2)
            score -= 35;
        if (enemy.ActiveBonuses.Contains("Ring", StringComparer.OrdinalIgnoreCase) && distance <= 2)
            score -= 30;
        return score;
    }
}
