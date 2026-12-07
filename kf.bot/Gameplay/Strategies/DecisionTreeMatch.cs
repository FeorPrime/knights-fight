using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class DecisionTreeMatch(TreeWeightStore? store, Random? random = null)
{
    private const double ExplorationRate = 0.10;
    private const double LearningScale = 150;
    private readonly Random _random = random ?? Random.Shared;
    private readonly HashSet<TreeDecision> _trace = [];
    private TreeDecision[] _pending = [];
    private string? _matchup;
    private string? _matchId;
    private Dictionary<TreeDecision, TreeWeight> _weights = [];

    public void Observe(MatchState state, Fighter me, Fighter enemy)
    {
        if (_matchup is not null) return;
        _matchId = state.MatchId;
        _matchup = Matchup(me, enemy);
        _weights = store?.Load(_matchup) ?? [];
    }

    public Command? Choose(MatchState state, bool first, Command? preferred)
    {
        var me = first ? state.Fighter1 : state.Fighter2;
        var enemy = first ? state.Fighter2 : state.Fighter1;
        var path = Branches(state, me, enemy);
        var options = TacticalDecision.EvaluateOptions(state, first, preferred).ToArray();
        var maxSafety = options.Max(option => option.SafeResponses);
        var safe = options.Where(option => option.SafeResponses == maxSafety).ToArray();
        var baseline = safe.Max(option => option.Score);
        var selected = store is not null && _random.NextDouble() < ExplorationRate
            ? safe.Where(option => option.Score >= baseline - LearningScale).MinBy(_ => _random.NextDouble()).Action
            : safe.MaxBy(option => option.Score + LearningScale * LearnedValue(path, ActionId(option.Action))).Action;
        var action = ActionId(selected);
        _pending = path.Select(node => new TreeDecision(node, action)).ToArray();
        return selected;
    }

    public void ClearPending() => _pending = [];

    public void RecordDecision()
    {
        _trace.UnionWith(_pending);
        ClearPending();
    }

    public void Complete(MatchState state, string botName)
    {
        if (store is null || _matchup is null || _trace.Count == 0 ||
            string.IsNullOrEmpty(_matchId) || state.MatchId != _matchId ||
            !string.Equals(state.Status, "Finished", StringComparison.OrdinalIgnoreCase)) return;

        var first = string.Equals(state.Fighter1.Name, botName, StringComparison.OrdinalIgnoreCase);
        var me = first ? state.Fighter1 : state.Fighter2;
        var enemy = first ? state.Fighter2 : state.Fighter1;
        if (!string.Equals(me.Name, botName, StringComparison.OrdinalIgnoreCase)) return;
        var outcome = state.Winner switch
        {
            "Fighter1" => first ? 1 : -1,
            "Fighter2" => first ? -1 : 1,
            "Draw" => 0,
            _ => (int?)null
        };
        if (outcome is null) return;

        var reward = outcome.Value + 0.25 * (HealthRatio(me) - HealthRatio(enemy));
        store.Learn(_matchId, me.Name, _matchup, _trace, reward);
        _trace.Clear();
    }

    private double LearnedValue(IEnumerable<string> path, int action)
    {
        double value = 0;
        foreach (var node in path)
            if (_weights.TryGetValue(new TreeDecision(node, action), out var weight))
                value = (weight.TotalReward + 4 * value) / (weight.Samples + 4);
        return value;
    }

    internal static string Matchup(Fighter me, Fighter enemy) =>
        $"v1/{me.MainWeapon}-{me.OffhandItem}/{enemy.MainWeapon}-{enemy.OffhandItem}";

    internal static int ActionId(Command? action) => action is { } command ? (int)command : -1;

    internal static string[] Branches(MatchState state, Fighter me, Fighter enemy)
    {
        var distance = Distance(me.Position, enemy.Position) switch { <= 1 => 0, <= 3 => 1, <= 6 => 2, _ => 3 };
        var geometry = $"{distance}:{Bearing(me, enemy.Position)}:{Bearing(enemy, me.Position)}";
        var phase = state.TurnNumber switch { < 15 => 0, < 35 => 1, _ => 2 };
        var urgency = state.TurnNumber % 5 >= 3 ? 1 : 0;
        var field = $"{geometry}/{phase}:{urgency}:{Margin(state, me)}:{Margin(state, enemy)}";
        var health = $"{field}/{HealthBand(me)}:{HealthBand(enemy)}";
        var bonuses = string.Join(',', state.Bonuses
            .Where(bonus => !bonus.IsCollected && !bonus.IsDestroyed && Inside(state, bonus.Position))
            .Select(bonus => $"{(int)bonus.Type}:{Proximity(me, bonus)}:{Proximity(enemy, bonus)}")
            .Order(StringComparer.Ordinal));
        var pickups = $"{health}/{bonuses}";
        return ["root", geometry, field, health, pickups, $"{pickups}/{Effects(me)}:{Effects(enemy)}"];
    }

    private static int Distance(Position left, Position right) =>
        Math.Abs(left.X - right.X) + Math.Abs(left.Y - right.Y);

    private static int Bearing(Fighter fighter, Position target)
    {
        var dx = target.X - fighter.Position.X;
        var dy = target.Y - fighter.Position.Y;
        var (forward, right) = fighter.Direction switch
        {
            Direction.North => (-dy, dx),
            Direction.East => (dx, dy),
            Direction.South => (dy, -dx),
            _ => (-dx, -dy)
        };
        return (Math.Sign(forward) + 1) * 3 + Math.Sign(right) + 1;
    }

    private static int Margin(MatchState state, Fighter fighter) => Math.Clamp(
        Math.Min(Math.Min(fighter.Position.X - state.BoundsMin.X, state.BoundsMax.X - fighter.Position.X),
            Math.Min(fighter.Position.Y - state.BoundsMin.Y, state.BoundsMax.Y - fighter.Position.Y)), -1, 2);

    private static bool Inside(MatchState state, Position position) =>
        position.X >= state.BoundsMin.X && position.X <= state.BoundsMax.X &&
        position.Y >= state.BoundsMin.Y && position.Y <= state.BoundsMax.Y;

    private static int Proximity(Fighter fighter, Bonus bonus) => Distance(fighter.Position, bonus.Position) switch
    {
        <= 3 => Bearing(fighter, bonus.Position),
        <= 6 => 9,
        _ => 10
    };

    private static double HealthRatio(Fighter fighter) =>
        Math.Clamp((double)fighter.HitPoints / Math.Max(1, fighter.MaxHitPoints), 0, 1);

    private static int HealthBand(Fighter fighter) => fighter.HitPoints <= 1 ? 0 : HealthRatio(fighter) < 1 ? 1 : 2;

    private static int Effects(Fighter fighter) =>
        (fighter.ActiveBonuses.Contains("Horse", StringComparer.OrdinalIgnoreCase) ? 1 : 0) |
        (fighter.ActiveBonuses.Contains("Reverse", StringComparer.OrdinalIgnoreCase) ? 2 : 0) |
        (fighter.ActiveBonuses.Contains("Ring", StringComparer.OrdinalIgnoreCase) ? 4 : 0);
}
