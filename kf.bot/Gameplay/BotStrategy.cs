using Kf.Sdk;

namespace KnightFight.Bot;

public sealed class BotStrategy
{
    private readonly Strategy _configured;
    private readonly DecisionTreeMatch? _tree;

    public BotStrategy(Strategy strategy) : this(strategy, null) { }

    internal BotStrategy(Strategy strategy, TreeWeightStore? weights)
    {
        _configured = strategy;
        _selected = strategy;
        _strategy = Create(strategy);
        if (strategy == Strategy.DecisionTree) _tree = new DecisionTreeMatch(weights);
    }

    private static readonly Position[] Deltas = [new(0, -1), new(1, 0), new(0, 1), new(-1, 0)];
    private Strategy _selected;
    private SituationStrategy _strategy;

    private static SituationStrategy Create(Strategy selected) => selected switch
    {
        Strategy.Center => new CenterStrategy(),
        Strategy.BonusThenCenter => new BonusThenCenterStrategy(),
        Strategy.Flank => new FlankStrategy(),
        Strategy.BonusThenDuel => new BonusThenDuelStrategy(),
        _ => new DuelStrategy()
    };
    private int _lastShieldTurn = -2;

    public static bool IsInProgress(MatchState state) =>
        string.Equals(state.Status, "InProgress", StringComparison.OrdinalIgnoreCase);

    public Command? Choose(MatchState state, string botName)
    {
        _tree?.ClearPending();
        if (!IsInProgress(state)) return null;
        var first = string.Equals(state.Fighter1.Name, botName, StringComparison.OrdinalIgnoreCase);
        var me = first ? state.Fighter1 : state.Fighter2;
        var enemy = first ? state.Fighter2 : state.Fighter1;
        if (!string.Equals(me.Name, botName, StringComparison.OrdinalIgnoreCase)) return null;
        _tree?.Observe(state, me, enemy);
        if (!me.IsAlive || !enemy.IsAlive || me.BufferedMovesCount > 0) return null;
        if (_configured is Strategy.Adaptive or Strategy.DecisionTree)
        {
            var selected = StrategyChooser.Choose(state, me, enemy);
            if (_selected != selected)
            {
                _selected = selected;
                _strategy = Create(selected);
            }
        }
        var preferred = ChoosePreferred(state, me, enemy);
        if (_tree is not null)
            return _tree.Choose(state, first, preferred);
        return TacticalDecision.Choose(state, first, preferred, _configured == Strategy.Adaptive);
    }

    internal void RecordDecision() => _tree?.RecordDecision();

    internal void CompleteMatch(MatchState state, string botName) => _tree?.Complete(state, botName);

    private Command? ChoosePreferred(MatchState state, Fighter me, Fighter enemy)
    {
        var start = new Pose(me.Position, me.Direction);
        bool useTactics = _strategy.UseTactics;
        bool Threatened(Position position) =>
            CanHit(new Pose(enemy.Position, enemy.Direction), position, enemy.MainWeapon);
        bool Flanking(Position position) => Forward(enemy.Position, enemy.Direction, position) <= 0;
        bool CanAttack(Pose pose) => CanHit(pose, enemy.Position, me.MainWeapon);
        var center = new Position((state.BoundsMin.X + state.BoundsMax.X) / 2,
            (state.BoundsMin.Y + state.BoundsMax.Y) / 2);
        bool NearCenter(Position position) =>
            Math.Abs(position.X - center.X) <= 1 && Math.Abs(position.Y - center.Y) <= 1;

        var steps = me.ActiveBonuses.Contains("Horse", StringComparer.OrdinalIgnoreCase) ? 2 : 1;
        var reverse = me.ActiveBonuses.Contains("Reverse", StringComparer.OrdinalIgnoreCase);
        bool Inside(Position position, int margin = 0) =>
            position.X >= state.BoundsMin.X + margin && position.X <= state.BoundsMax.X - margin &&
            position.Y >= state.BoundsMin.Y + margin && position.Y <= state.BoundsMax.Y - margin;
        int DistanceToBounds(Position position) =>
            Math.Max(0, state.BoundsMin.X - position.X) + Math.Max(0, position.X - state.BoundsMax.X) +
            Math.Max(0, state.BoundsMin.Y - position.Y) + Math.Max(0, position.Y - state.BoundsMax.Y);

        var paths = FindPaths(start, steps, reverse, enemy.Position, DistanceToBounds, Threatened, useTactics);
        if (!Inside(me.Position))
            return paths.FirstOrDefault(path => Inside(path.Pose.Position, 1))?.First
                ?? paths.FirstOrDefault(path => Inside(path.Pose.Position))?.First;

        if (useTactics && me.OffhandItem == OffhandItem.Hammer &&
            Advance(start, 1) == enemy.Position)
        {
            var pushed = Advance(start with { Position = enemy.Position }, 2);
            bool breaksSpearAttack = enemy.MainWeapon == MainWeapon.Spear && Threatened(me.Position) &&
                !CanHit(new Pose(pushed, enemy.Direction), me.Position, enemy.MainWeapon);
            if (!Inside(pushed) || breaksSpearAttack) return Command.HitOff;
        }

        bool canAttack = CanAttack(start);
        if (useTactics && NearCenter(me.Position) && me.OffhandItem == OffhandItem.Shield &&
            !canAttack && Threatened(me.Position) && Forward(me.Position, me.Direction, enemy.Position) > 0 &&
            state.TurnNumber > _lastShieldTurn + 1)
        {
            _lastShieldTurn = state.TurnNumber;
            return Command.HitOff;
        }

        var attacks = paths.Where(path => CanAttack(path.Pose));
        var situation = new TurnSituation(state, me, canAttack, NearCenter, Flanking, Inside, paths,
            () => FindPaths(start, steps, reverse, enemy.Position, DistanceToBounds, Threatened, false),
            attacks);
        if (_strategy.Decide(situation) is { } decision)
            return decision;

        if (canAttack) return Command.HitMain;
        return situation.PreferredAttack(attacks)
            ?? (!Inside(me.Position, 1) ? paths.FirstOrDefault(path => Inside(path.Pose.Position, 1))?.First : null);
    }

    private static List<Path> FindPaths(Pose start, int steps, bool reverse, Position enemy,
        Func<Position, int> distanceToBounds, Func<Position, bool> threatened, bool useTactics)
    {
        var paths = new List<Path>();
        var queue = new PriorityQueue<Path, (int Cost, int Order)>();
        var bestCosts = new Dictionary<Pose, int> { [start] = 0 };
        int order = 0;
        queue.Enqueue(new Path(start, null), (0, order++));
        while (queue.TryDequeue(out var path, out var priority))
        {
            if (bestCosts[path.Pose] != priority.Cost) continue;
            if (path.First is not null) paths.Add(path);
            var pose = path.Pose;
            var direction = reverse ? -1 : 1;
            var next = Advance(pose, direction * steps);
            if (steps == 2 && next == enemy)
                next = Advance(pose, direction * 3);
            if (next != enemy &&
                (distanceToBounds(next) == 0 || distanceToBounds(next) < distanceToBounds(pose.Position)))
                Add(pose with { Position = next }, Command.Move);
            Add(pose with { Direction = (Direction)(((int)pose.Direction + 3) % 4) }, Command.TurnLeft);
            Add(pose with { Direction = (Direction)(((int)pose.Direction + 1) % 4) }, Command.TurnRight);

            void Add(Pose candidate, Command command)
            {
                int cost = priority.Cost + (useTactics && threatened(candidate.Position) ? 4 : 1);
                if (bestCosts.TryGetValue(candidate, out var previous) && previous <= cost) return;
                bestCosts[candidate] = cost;
                queue.Enqueue(new Path(candidate, path.First ?? command), (cost, order++));
            }
        }
        return paths;
    }

    private static Position Advance(Pose pose, int steps)
    {
        var delta = Deltas[(int)pose.Direction];
        return new Position(pose.Position.X + steps * delta.X, pose.Position.Y + steps * delta.Y);
    }

    private static int Forward(Position origin, Direction facing, Position target)
    {
        var delta = Deltas[(int)facing];
        return (target.X - origin.X) * delta.X + (target.Y - origin.Y) * delta.Y;
    }

    private static bool CanHit(Pose pose, Position target, MainWeapon weapon)
    {
        var forward = Forward(pose.Position, pose.Direction, target);
        var side = Forward(pose.Position, (Direction)(((int)pose.Direction + 1) % 4), target);
        return weapon switch
        {
            MainWeapon.Sword => forward == 1 && Math.Abs(side) <= 1,
            MainWeapon.Spear => side == 0 && forward is >= 1 and <= 2,
            MainWeapon.Bow => (side == 0 && Math.Abs(forward) is 3 or 4)
                || (forward == 0 && Math.Abs(side) is 3 or 4),
            _ => false
        };
    }

    internal readonly record struct Pose(Position Position, Direction Direction);
    internal sealed record Path(Pose Pose, Command? First);
}
