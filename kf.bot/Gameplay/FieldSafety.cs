using Kf.Sdk;

namespace KnightFight.Bot;

internal static class FieldSafety
{
    // Search in position, facing and time so turning time and the next two shrinks are included.
    public static bool CanSurvive(MatchState state, Fighter me)
    {
        var horizon = Math.Min(10, 49 - state.TurnNumber);
        if (horizon <= 0) return true;
        var frontier = new HashSet<(Position Position, Direction Direction)> { (me.Position, me.Direction) };
        var steps = me.ActiveBonuses.Contains("Horse", StringComparer.OrdinalIgnoreCase) ? 2 : 1;
        if (me.ActiveBonuses.Contains("Reverse", StringComparer.OrdinalIgnoreCase)) steps = -steps;
        for (var turn = 1; turn <= horizon; turn++)
        {
            var shrink = (state.TurnNumber + turn) / 5 - state.TurnNumber / 5;
            var next = new HashSet<(Position, Direction)>();
            foreach (var (position, direction) in frontier)
            {
                Add(position, direction);
                Add(position, (Direction)(((int)direction + 3) % 4));
                Add(position, (Direction)(((int)direction + 1) % 4));
                var delta = direction switch
                {
                    Direction.North => new Position(0, -steps),
                    Direction.East => new Position(steps, 0),
                    Direction.South => new Position(0, steps),
                    _ => new Position(-steps, 0)
                };
                Add(new(position.X + delta.X, position.Y + delta.Y), direction);
            }
            if (next.Count == 0) return false;
            frontier = next;

            void Add(Position position, Direction direction)
            {
                // Future movement modifiers and teleports need a new observation before planning through them.
                if (position != me.Position && state.Bonuses.Any(b => !b.IsCollected && !b.IsDestroyed &&
                    b.Position == position && b.Type is BonusType.Horse or BonusType.Reverse or BonusType.Tp))
                    return;
                if (position.X >= state.BoundsMin.X + shrink && position.X <= state.BoundsMax.X - shrink &&
                    position.Y >= state.BoundsMin.Y + shrink && position.Y <= state.BoundsMax.Y - shrink)
                    next.Add((position, direction));
            }
        }
        return true;
    }
}
