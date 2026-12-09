using System.Text;

namespace Kf.Sdk;

/// <summary>The cardinal directions - the ABI's <c>kf_sdk_direction</c>.</summary>
public enum Direction
{
    North = 0,
    East = 1,
    South = 2,
    West = 3,
}

/// <summary>The main weapons - the ABI's <c>kf_sdk_main_weapon</c>.</summary>
public enum MainWeapon
{
    Sword = 0,
    Spear = 1,
    Bow = 2,
}

/// <summary>The offhand items - the ABI's <c>kf_sdk_offhand_item</c>.</summary>
public enum OffhandItem
{
    Shield = 0,
    Hammer = 1,
    GrapplingHook = 2,
}

/// <summary>The bonus entities - the ABI's <c>kf_sdk_bonus_type</c>.</summary>
public enum BonusType
{
    Heart = 0,
    Horse = 1,
    Reverse = 2,
    Ring = 3,
    Tp = 4,
    Bolt = 5,
    Storm = 6,
}

/// <summary>The five commands of the game protocol - the ABI's <c>kf_sdk_command</c>.</summary>
public enum Command
{
    Move = 0,
    TurnLeft = 1,
    TurnRight = 2,
    HitMain = 3,
    HitOff = 4,
}

/// <summary>The reading and the writing of the ABI's fixed buffers.</summary>
internal static unsafe class NativeBuffer
{
    internal static void Write(byte* destination, int size, string? value)
    {
        var bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
        var count = Math.Min(bytes.Length, size - 1);
        for (var index = 0; index < count; index++)
        {
            destination[index] = bytes[index];
        }
        for (var index = count; index < size; index++)
        {
            destination[index] = 0;
        }
    }

    internal static string Read(byte* source, int size)
    {
        var length = 0;
        while (length < size && source[length] != 0)
        {
            length++;
        }
        return Encoding.UTF8.GetString(source, length);
    }
}

/// <summary>Where the API lives and where the game protocol listens.</summary>
public sealed class Config
{
    public string BaseUrl { get; init; } = "http://localhost:5000/api";

    public string UdpHost { get; init; } = "127.0.0.1";

    public int UdpPort { get; init; } = 5050;

    internal unsafe NativeConfig ToNative()
    {
        var native = new NativeConfig();
        NativeBuffer.Write(native.BaseUrl, 256, BaseUrl);
        NativeBuffer.Write(native.UdpHost, 64, UdpHost);
        native.UdpPort = UdpPort;
        return native;
    }
}

/// <summary>What a fight needs: the name, the bearer token and the OTP seed.</summary>
public sealed class Session
{
    public string Name { get; init; } = string.Empty;

    public string Jwt { get; init; } = string.Empty;

    public string OtpSeed { get; init; } = string.Empty;
    public string UdpHost { get; init; } = string.Empty;

    internal static unsafe Session FromNative(NativeSession native) => new()
    {
        Name = NativeBuffer.Read(native.Name, 64),
        Jwt = NativeBuffer.Read(native.Jwt, 2048),
        OtpSeed = NativeBuffer.Read(native.OtpSeed, 64),
        UdpHost = NativeBuffer.Read(native.UdpHost, 64),
    };
}

/// <summary>A square of the battlefield.</summary>
public readonly record struct Position(int X, int Y)
{
    internal NativePosition ToNative() => new() { X = X, Y = Y };

    internal static Position FromNative(NativePosition native) => new(native.X, native.Y);
}

/// <summary>The state of one fighter.</summary>
public sealed class Fighter
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public Position Position { get; init; }

    public Direction Direction { get; init; }

    public int HitPoints { get; init; }

    public int MaxHitPoints { get; init; }

    public bool IsAlive { get; init; }

    public bool IsShieldActive { get; init; }

    public MainWeapon MainWeapon { get; init; }

    public OffhandItem OffhandItem { get; init; }

    public IReadOnlyList<string> ActiveBonuses { get; init; } = Array.Empty<string>();

    public int BufferedMovesCount { get; init; }

    internal unsafe NativeFighter ToNative()
    {
        var native = new NativeFighter();
        NativeBuffer.Write(native.Id, 64, Id);
        NativeBuffer.Write(native.Name, 128, Name);
        native.Position = Position.ToNative();
        native.Direction = (int)Direction;
        native.HitPoints = HitPoints;
        native.MaxHitPoints = MaxHitPoints;
        native.IsAlive = IsAlive ? 1 : 0;
        native.IsShieldActive = IsShieldActive ? 1 : 0;
        native.MainWeapon = (int)MainWeapon;
        native.OffhandItem = (int)OffhandItem;
        native.ActiveBonusCount = Math.Min(ActiveBonuses.Count, 8);
        for (var index = 0; index < native.ActiveBonusCount; index++)
        {
            NativeBuffer.Write(native.ActiveBonuses + (index * 32), 32, ActiveBonuses[index]);
        }
        native.BufferedMovesCount = BufferedMovesCount;
        return native;
    }

    internal static unsafe Fighter FromNative(NativeFighter native)
    {
        var bonuses = new List<string>(Math.Min(native.ActiveBonusCount, 8));
        for (var index = 0; index < native.ActiveBonusCount && index < 8; index++)
        {
            bonuses.Add(NativeBuffer.Read(native.ActiveBonuses + (index * 32), 32));
        }

        return new Fighter
        {
            Id = NativeBuffer.Read(native.Id, 64),
            Name = NativeBuffer.Read(native.Name, 128),
            Position = Position.FromNative(native.Position),
            Direction = (Direction)native.Direction,
            HitPoints = native.HitPoints,
            MaxHitPoints = native.MaxHitPoints,
            IsAlive = native.IsAlive != 0,
            IsShieldActive = native.IsShieldActive != 0,
            MainWeapon = (MainWeapon)native.MainWeapon,
            OffhandItem = (OffhandItem)native.OffhandItem,
            ActiveBonuses = bonuses,
            BufferedMovesCount = native.BufferedMovesCount,
        };
    }
}

/// <summary>The state of one bonus entity on the battlefield.</summary>
public sealed class Bonus
{
    public string Id { get; init; } = string.Empty;

    public BonusType Type { get; init; }

    public Position Position { get; init; }

    public int HitPoints { get; init; }

    public bool IsCollected { get; init; }

    public bool IsDestroyed { get; init; }

    internal unsafe NativeBonus ToNative()
    {
        var native = new NativeBonus();
        NativeBuffer.Write(native.Id, 64, Id);
        native.Type = (int)Type;
        native.Position = Position.ToNative();
        native.HitPoints = HitPoints;
        native.IsCollected = IsCollected ? 1 : 0;
        native.IsDestroyed = IsDestroyed ? 1 : 0;
        return native;
    }

    internal static unsafe Bonus FromNative(NativeBonus native) => new()
    {
        Id = NativeBuffer.Read(native.Id, 64),
        Type = (BonusType)native.Type,
        Position = Position.FromNative(native.Position),
        HitPoints = native.HitPoints,
        IsCollected = native.IsCollected != 0,
        IsDestroyed = native.IsDestroyed != 0,
    };
}

/// <summary>The whole state of a match at one point in time.</summary>
public sealed class MatchState
{
    public IReadOnlyList<Fighter>? Fighters { get; init; }
    public string? WinnerId { get; init; }
    public IReadOnlyList<FighterPlacement>? Placements { get; init; }
    public string MatchId { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public string Winner { get; init; } = string.Empty;

    public int TurnNumber { get; init; }

    public Position BoundsMin { get; init; }

    public Position BoundsMax { get; init; }

    public Fighter Fighter1 { get; init; } = new();

    public Fighter Fighter2 { get; init; } = new();

    public IReadOnlyList<Bonus> Bonuses { get; init; } = Array.Empty<Bonus>();

    internal unsafe NativeMatchState ToNative()
    {
        var native = new NativeMatchState();
        NativeBuffer.Write(native.MatchId, 64, MatchId);
        NativeBuffer.Write(native.Status, 32, Status);
        NativeBuffer.Write(native.Winner, 64, Winner);
        native.TurnNumber = TurnNumber;
        native.BoundsMin = BoundsMin.ToNative();
        native.BoundsMax = BoundsMax.ToNative();
        native.Fighter1 = Fighter1.ToNative();
        native.Fighter2 = Fighter2.ToNative();
        native.BonusCount = Math.Min(Bonuses.Count, 16);
        for (var index = 0; index < native.BonusCount; index++)
        {
            var bonus = Bonuses[index].ToNative();
            Buffer.MemoryCopy(&bonus, native.Bonuses + (index * sizeof(NativeBonus)),
                sizeof(NativeBonus), sizeof(NativeBonus));
        }
        return native;
    }

    internal static unsafe MatchState FromNative(NativeMatchState native)
    {
        var bonuses = new List<Bonus>(Math.Min(native.BonusCount, 16));
        for (var index = 0; index < native.BonusCount && index < 16; index++)
        {
            var bonus = *(NativeBonus*)(native.Bonuses + (index * sizeof(NativeBonus)));
            bonuses.Add(Bonus.FromNative(bonus));
        }

        return new MatchState
        {
            MatchId = NativeBuffer.Read(native.MatchId, 64),
            Status = NativeBuffer.Read(native.Status, 32),
            Winner = NativeBuffer.Read(native.Winner, 64),
            TurnNumber = native.TurnNumber,
            BoundsMin = Position.FromNative(native.BoundsMin),
            BoundsMax = Position.FromNative(native.BoundsMax),
            Fighter1 = Fighter.FromNative(native.Fighter1),
            Fighter2 = Fighter.FromNative(native.Fighter2),
            Bonuses = bonuses,
        };
    }
}

public sealed record FighterPlacement(string FighterId, int Place, int? EliminatedOnTurn);

/// <summary>One thing that happened during a turn.</summary>
public sealed class Event
{
    public string EventType { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string SubjectId { get; init; } = string.Empty;

    public Position? Position { get; init; }

    public int? Value { get; init; }

    internal unsafe NativeEvent ToNative()
    {
        var native = new NativeEvent();
        NativeBuffer.Write(native.EventType, 48, EventType);
        NativeBuffer.Write(native.Description, 256, Description);
        NativeBuffer.Write(native.SubjectId, 64, SubjectId);
        if (this.Position is { } position)
        {
            native.HasPosition = 1;
            native.Position = position.ToNative();
        }
        if (this.Value is { } value)
        {
            native.HasValue = 1;
            native.Value = value;
        }
        return native;
    }

    internal static unsafe Event FromNative(NativeEvent native) => new()
    {
        EventType = NativeBuffer.Read(native.EventType, 48),
        Description = NativeBuffer.Read(native.Description, 256),
        SubjectId = NativeBuffer.Read(native.SubjectId, 64),
        Position = native.HasPosition != 0 ? Kf.Sdk.Position.FromNative(native.Position) : null,
        Value = native.HasValue != 0 ? native.Value : null,
    };
}

/// <summary>One frame of the match stream.</summary>
public sealed class Frame
{
    public bool HasFrame { get; init; } = true;

    public string MatchId { get; init; } = string.Empty;

    /// <summary>0 = the current state, 1 = a resolved turn.</summary>
    public int Kind { get; init; }

    public int TurnNumber { get; init; }

    public IReadOnlyList<Event> Events { get; init; } = Array.Empty<Event>();

    public MatchState State { get; init; } = new();

    internal unsafe NativeFrame ToNative()
    {
        var native = new NativeFrame();
        native.HasFrame = HasFrame ? 1 : 0;
        NativeBuffer.Write(native.MatchId, 64, MatchId);
        native.Kind = Kind;
        native.TurnNumber = TurnNumber;
        native.EventCount = Math.Min(Events.Count, 32);
        for (var index = 0; index < native.EventCount; index++)
        {
            var item = Events[index].ToNative();
            Buffer.MemoryCopy(&item, native.Events + (index * sizeof(NativeEvent)),
                sizeof(NativeEvent), sizeof(NativeEvent));
        }
        native.State = State.ToNative();
        return native;
    }

    internal static unsafe Frame FromNative(NativeFrame native)
    {
        var events = new List<Event>(Math.Min(native.EventCount, 32));
        for (var index = 0; index < native.EventCount && index < 32; index++)
        {
            var item = *(NativeEvent*)(native.Events + (index * sizeof(NativeEvent)));
            events.Add(Event.FromNative(item));
        }

        return new Frame
        {
            HasFrame = native.HasFrame != 0,
            MatchId = NativeBuffer.Read(native.MatchId, 64),
            Kind = native.Kind,
            TurnNumber = native.TurnNumber,
            Events = events,
            State = MatchState.FromNative(native.State),
        };
    }
}

/// <summary>One challenger the lobby reports.</summary>
public sealed class LobbyPlayer
{
    public string Name { get; init; } = string.Empty;

    public bool IsReady { get; init; }

    public string Status { get; init; } = string.Empty;

    public string LastActive { get; init; } = string.Empty;

    public string ReadySince { get; init; } = string.Empty;

    public string AvatarUrl { get; init; } = string.Empty;

    public string MatchId { get; init; } = string.Empty;

    public string Opponent { get; init; } = string.Empty;

    internal static unsafe LobbyPlayer FromNative(NativeLobbyPlayer native) => new()
    {
        Name = NativeBuffer.Read(native.Name, 64),
        IsReady = native.IsReady != 0,
        Status = NativeBuffer.Read(native.Status, 32),
        LastActive = NativeBuffer.Read(native.LastActive, 32),
        ReadySince = NativeBuffer.Read(native.ReadySince, 32),
        AvatarUrl = NativeBuffer.Read(native.AvatarUrl, 256),
        MatchId = NativeBuffer.Read(native.MatchId, 64),
        Opponent = NativeBuffer.Read(native.Opponent, 64),
    };
}

/// <summary>What the lobby reports.</summary>
public sealed class LobbyStatus
{
    public int WaitingCount { get; init; }

    public IReadOnlyList<string> Queue { get; init; } = Array.Empty<string>();

    public IReadOnlyList<LobbyPlayer> Players { get; init; } = Array.Empty<LobbyPlayer>();

    internal static unsafe LobbyStatus FromNative(NativeLobbyStatus native)
    {
        var queue = new List<string>(Math.Min(native.QueueCount, 8));
        for (var index = 0; index < native.QueueCount && index < 8; index++)
        {
            queue.Add(NativeBuffer.Read(native.Queue + (index * 64), 64));
        }

        var players = new List<LobbyPlayer>(Math.Min(native.PlayerCount, 16));
        for (var index = 0; index < native.PlayerCount && index < 16; index++)
        {
            var player = *(NativeLobbyPlayer*)(native.Players + (index * sizeof(NativeLobbyPlayer)));
            players.Add(LobbyPlayer.FromNative(player));
        }

        return new LobbyStatus
        {
            WaitingCount = native.WaitingCount,
            Queue = queue,
            Players = players,
        };
    }
}

/// <summary>What the lobby's long poll answers.</summary>
public sealed class LobbyJoin
{
    public bool Success { get; init; }

    public string Message { get; init; } = string.Empty;

    public string MatchId { get; init; } = string.Empty;

    public string Opponent { get; init; } = string.Empty;

    internal static unsafe LobbyJoin FromNative(NativeLobbyJoin native) => new()
    {
        Success = native.Success != 0,
        Message = NativeBuffer.Read(native.Message, 256),
        MatchId = NativeBuffer.Read(native.MatchId, 64),
        Opponent = NativeBuffer.Read(native.Opponent, 64),
    };
}
