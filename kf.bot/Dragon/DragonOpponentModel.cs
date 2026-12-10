using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed class DragonOpponentModel
{
    public static IReadOnlyList<Command?> Actions { get; } =
        [null, Command.Move, Command.TurnLeft, Command.TurnRight, Command.HitMain, Command.HitOff];

    private readonly Dictionary<ModelKey, int[]> _buckets = [];
    private readonly int[] _overall = new int[Actions.Count];
    public int Observations => _overall.Sum();

    public void Observe(MatchState state, bool first, int action)
    {
        foreach (var key in Keys(state, first))
        {
            if (!_buckets.TryGetValue(key, out var counts))
                _buckets.Add(key, counts = new int[Actions.Count]);
            counts[action]++;
        }
        _overall[action]++;
    }

    public double[] Weights(MatchState state, bool first)
    {
        var counts = Keys(state, first).Select(key => _buckets.GetValueOrDefault(key))
            .FirstOrDefault(bucket => bucket is not null && bucket.Sum() >= 10) ?? _overall;
        double total = counts.Sum() + Actions.Count;
        return counts.Select(count => (count + 1) / total).ToArray();
    }

    public static bool TryAction(DragonFrame frame, string id, out int action)
    {
        var actions = frame.Events.Where(e => e.EventType == "ActionPopped" && e.SubjectId == id)
            .Select(e => e.Description[(e.Description.LastIndexOf(' ') + 1)..]).ToArray();
        action = actions.Length == 1 ? actions[0] switch
        {
            "Wait" => 0,
            "Move" => 1,
            "TurnLeft" => 2,
            "TurnRight" => 3,
            "HitMain" => 4,
            "HitOffhand" => 5,
            _ => -1
        } : -1;
        return action >= 0;
    }

    private static IEnumerable<ModelKey> Keys(MatchState state, bool first)
    {
        var self = first ? state.Fighter1 : state.Fighter2;
        var other = first ? state.Fighter2 : state.Fighter1;
        int dx = other.Position.X - self.Position.X;
        int dy = other.Position.Y - self.Position.Y;
        var distance = Math.Min(6, Math.Max(Math.Abs(dx), Math.Abs(dy)));
        int forward = self.Direction switch
        {
            Direction.North => -dy, Direction.East => dx, Direction.South => dy, _ => -dx
        };
        bool edge = Margin(state, self.Position) <= 1;
        var key = new ModelKey(self.MainWeapon, self.OffhandItem, other.MainWeapon, other.OffhandItem,
            distance, Math.Sign(forward), edge, true);
        yield return key;
        yield return key with { OtherWeapon = null, OtherOffhand = null };
        yield return key with { OtherWeapon = null, OtherOffhand = null, Facing = 0, Edge = false, Detailed = false };
    }

    internal static int Margin(MatchState state, Position position) =>
        Math.Min(Math.Min(position.X - state.BoundsMin.X, state.BoundsMax.X - position.X),
                 Math.Min(position.Y - state.BoundsMin.Y, state.BoundsMax.Y - position.Y));

    private readonly record struct ModelKey(MainWeapon Weapon, OffhandItem Offhand, MainWeapon? OtherWeapon,
        OffhandItem? OtherOffhand, int Distance, int Facing, bool Edge, bool Detailed);
}
