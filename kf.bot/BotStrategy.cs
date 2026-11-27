using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace KnightFight.Bot;

public record Position(int X, int Y);

public record FighterState(
    string Id, string Name, Position Position, string Direction, int HitPoints,
    int MaxHitPoints, bool IsAlive, bool IsShieldActive, string MainWeapon,
    string OffhandItem, IReadOnlyList<string> ActiveBonuses, int BufferedMovesCount);

public record MatchState(
    string MatchId, string Status, string Winner, int TurnNumber, Position BoundsMin,
    Position BoundsMax, FighterState Fighter1, FighterState Fighter2, JsonElement Bonuses);

public static class BotStrategy
{
    private static readonly (int X, int Y)[] Deltas = [(0, -1), (1, 0), (0, 1), (-1, 0)];

    public static string? Choose(MatchState state, string botName)
    {
        if (state is null || !string.Equals(state.Status, "InProgress", StringComparison.OrdinalIgnoreCase)) return null;
        var me = string.Equals(state.Fighter1?.Name, botName, StringComparison.OrdinalIgnoreCase) ? state.Fighter1
            : string.Equals(state.Fighter2?.Name, botName, StringComparison.OrdinalIgnoreCase) ? state.Fighter2 : null;
        if (me is null || !me.IsAlive) return null;
        var enemy = ReferenceEquals(me, state.Fighter1) ? state.Fighter2 : state.Fighter1;
        if (enemy is null || !enemy.IsAlive || me.Position is null || enemy.Position is null || state.BoundsMin is null || state.BoundsMax is null) return null;
        int facing = Array.FindIndex(new[] { "North", "East", "South", "West" },
            d => string.Equals(d, me.Direction, StringComparison.OrdinalIgnoreCase));
        if (facing < 0 || !new[] { "Sword", "Spear", "Bow" }.Contains(me.MainWeapon, StringComparer.OrdinalIgnoreCase)) return null;

        bool reverse = me.ActiveBonuses?.Contains("Reverse", StringComparer.OrdinalIgnoreCase) == true;
        int steps = me.ActiveBonuses?.Contains("Horse", StringComparer.OrdinalIgnoreCase) == true ? 2 : 1;
        var start = (me.Position.X, me.Position.Y, facing);
        bool inside = Inside(start.X, start.Y, state.BoundsMin, state.BoundsMax, 0);
        if (inside && CanHit(start.X, start.Y, facing, enemy.Position, me.MainWeapon)) return "hit_main";

        // Prefer paths that end inside the next shrinking ring, then fall back to current bounds.
        for (int margin = 1; margin >= 0; margin--)
        {
            if (state.BoundsMin.X + margin > state.BoundsMax.X - margin || state.BoundsMin.Y + margin > state.BoundsMax.Y - margin) continue;
            var queue = new Queue<((int X, int Y, int Direction) Node, string? First)>();
            var seen = new HashSet<(int X, int Y, int Direction)> { start };
            queue.Enqueue((start, null));
            while (queue.TryDequeue(out var item))
            {
                var (x, y, direction) = item.Node;
                if (item.First is not null && Inside(x, y, state.BoundsMin, state.BoundsMax, margin) &&
                    (CanHit(x, y, direction, enemy.Position, me.MainWeapon) || !inside)) return item.First;

                void Add((int X, int Y, int Direction) next, string command)
                {
                    if (seen.Add(next)) queue.Enqueue((next, item.First ?? command));
                }
                Add((x, y, (direction + 3) % 4), "turn left");
                Add((x, y, (direction + 1) % 4), "turn right");
                var delta = Deltas[(direction + (reverse ? 2 : 0)) % 4];
                int nx = x + delta.X * steps, ny = y + delta.Y * steps;
                // Permit recovery from outside, but never move farther away from the board.
                if (Inside(nx, ny, state.BoundsMin, state.BoundsMax, 0) ||
                    (!inside && DistanceToBounds(nx, ny, state.BoundsMin, state.BoundsMax) < DistanceToBounds(x, y, state.BoundsMin, state.BoundsMax)))
                    Add((nx, ny, direction), "move");
            }
        }
        return null;
    }

    private static bool Inside(int x, int y, Position min, Position max, int margin) =>
        x >= min.X + margin && x <= max.X - margin && y >= min.Y + margin && y <= max.Y - margin;

    private static int DistanceToBounds(int x, int y, Position min, Position max) =>
        Math.Max(0, min.X - x) + Math.Max(0, x - max.X) + Math.Max(0, min.Y - y) + Math.Max(0, y - max.Y);

    private static bool CanHit(int x, int y, int facing, Position enemy, string weapon)
    {
        var (fx, fy) = Deltas[facing];
        int dx = enemy.X - x, dy = enemy.Y - y;
        int forward = dx * fx + dy * fy, side = dx * fy - dy * fx;
        if (string.Equals(weapon, "Sword", StringComparison.OrdinalIgnoreCase)) return forward == 1 && Math.Abs(side) <= 1;
        if (string.Equals(weapon, "Spear", StringComparison.OrdinalIgnoreCase)) return side == 0 && forward is >= 1 and <= 2;
        return side == 0 && forward is >= 3 and <= 4;
    }

    public static string GenerateOtp(string base32Seed, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(base32Seed);
        string seed = base32Seed.Trim().TrimEnd('=').Replace(" ", "").Replace("-", "").ToUpperInvariant();
        var key = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (char c in seed)
        {
            int value = c is >= 'A' and <= 'Z' ? c - 'A' : c is >= '2' and <= '7' ? c - '2' + 26 : -1;
            if (value < 0) throw new FormatException("Invalid Base32 seed.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                key.Add((byte)(buffer >> bits));
            }
        }
        if (key.Count == 0) throw new FormatException("Empty Base32 seed.");
        long seconds = now.ToUnixTimeSeconds();
        if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(now));
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, seconds / 30);
        byte[] hash = HMACSHA1.HashData(key.ToArray(), counter);
        int offset = hash[^1] & 15;
        int code = (BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, 4)) & int.MaxValue) % 1_000_000;
        return code.ToString("D6", CultureInfo.InvariantCulture);
    }
}