using System.Text.Json;

namespace KnightFight.Bot;

internal sealed class DragonState
{
    public static IReadOnlyList<Strategy> Basics { get; } =
        [Strategy.Duel, Strategy.Center, Strategy.BonusThenCenter, Strategy.Flank, Strategy.BonusThenDuel];

    public int Version { get; init; } = 1;
    public string Owner { get; init; } = "";
    public Dictionary<string, DragonOpponent> Opponents { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<Strategy, DragonRating> Ratings { get; init; } = [];
    public Dictionary<string, DragonReplay> Replays { get; init; } = [];
    public HashSet<string> Completed { get; init; } = [];
    public string? OfferId { get; set; }
    public DragonDuel? Duel { get; set; }

    public DragonOpponent Opponent(string name)
    {
        var key = name.ToUpperInvariant();
        if (!Opponents.TryGetValue(key, out var entry))
            Opponents.Add(key, entry = new DragonOpponent { Name = name });
        return entry;
    }

    public Strategy SelectBasic(Random random)
    {
        double Score(Strategy strategy) => Ratings.TryGetValue(strategy, out var rating)
            ? (rating.Points + 1) / (rating.Games + 2)
            : 0.5;
        return Basics.OrderByDescending(Score).ThenBy(_ => random.Next()).Take(2).ElementAt(random.Next(2));
    }

    public void Record(string matchId, string name, Strategy? strategy, double points)
    {
        if (!Completed.Add(matchId)) return;
        var opponent = Opponent(name);
        opponent.Losses = points == 0 ? opponent.Losses + 1 : 0;
        if (opponent.Losses > 0 && opponent.Losses % 10 == 0) opponent.Due = true;
        if (strategy is { } basic)
        {
            var old = Ratings.GetValueOrDefault(basic, new DragonRating(0, 0));
            Ratings[basic] = new(old.Games + 1, old.Points + points);
        }
    }
}

internal sealed class DragonOpponent
{
    public string Name { get; init; } = "";
    public long? Id { get; set; }
    public DateTimeOffset? RefreshedAt { get; set; }
    public bool Due { get; set; } = true;
    public int Losses { get; set; }
    public HashSet<string> Matches { get; init; } = [];
    public DragonReport? Policy { get; set; }
}

internal sealed record DragonRating(int Games, double Points);
internal sealed record DragonDuel(string Id, string Opponent, Strategy? Basic, DragonReport? Policy);

internal sealed class DragonStateStore : IDisposable
{
    private readonly string _path;
    private readonly FileStream _lock;
    public DragonState State { get; }

    public DragonStateStore(string configPath, BotConfig config)
    {
        _path = Path.ChangeExtension(Path.GetFullPath(configPath), ".dragon.json");
        var owner = config.ApiUrl.TrimEnd('/') + "|" + config.Name;
        _lock = File.Open(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            State = File.Exists(_path)
                ? JsonSerializer.Deserialize<DragonState>(File.ReadAllText(_path))
                    ?? throw new InvalidDataException("Dragon state is empty.")
                : new DragonState { Owner = owner };
            if (State.Version != 1 || State.Owner != owner)
                throw new InvalidDataException("Dragon state belongs to a different server, bot, or version.");
        }
        catch
        {
            _lock.Dispose();
            throw;
        }
    }

    public void Save()
    {
        var temporary = _path + ".tmp";
        using (var file = File.Create(temporary))
        {
            JsonSerializer.Serialize(file, State);
            file.Flush(flushToDisk: true);
        }
        File.Move(temporary, _path, overwrite: true);
    }

    public void Dispose() => _lock.Dispose();
}
