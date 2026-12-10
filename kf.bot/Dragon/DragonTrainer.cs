using Kf.Sdk;

namespace KnightFight.Bot;

internal sealed record DragonParameters(double Damage, double Safety);
internal sealed record DragonReport(DragonParameters Parameters, string[] Training, string[] Tuning,
    string[] HeldOut, int[] Seeds, double Score, Dictionary<Strategy, double> Baselines);

internal static class DragonTrainer
{
    private static readonly int[] Seeds = [137, 239, 541, 947];

    public static DragonReport? Evaluate(DragonState state, DragonOpponent opponent, CancellationToken ct)
    {
        var matches = opponent.Matches.Select(id => state.Replays[id])
            .Where(replay => replay.Frames.Length >= 3 && replay.Frames[0].State.Fighters is null or { Count: 2 } &&
                Side(replay.Frames[0].State, opponent.Name) is not null)
            .OrderBy(replay => replay.StartedAt).ThenBy(replay => replay.Id, StringComparer.Ordinal).ToArray();
        int fifth = matches.Length / 5;
        if (fifth < 5)
        {
            Console.WriteLine($"{opponent.Name}: {matches.Length}/25 usable replays.");
            return null;
        }
        var training = matches[..^(2 * fifth)];
        var tuning = matches[^(2 * fifth)..^fifth];
        var heldOut = matches[^fifth..];
        var model = Fit(training, opponent.Name);
        if (model.Observations == 0) return null;

        double Score(DragonReplay[] set, DragonParameters? settings, Strategy? basic) =>
            set.SelectMany(match => Seeds.Select(seed => Play(match.Frames[0].State,
                Side(match.Frames[0].State, opponent.Name)!.Value, model, settings, basic, seed, ct))).Average();

        var parameters = (from damage in new[] { 0.8, 1.4 }
                          from safety in new[] { 3.0, 12.0 }
                          select new DragonParameters(damage, safety))
            .MaxBy(candidate => Score(tuning, candidate, null))!;
        var score = Score(heldOut, parameters, null);
        var baselines = DragonState.Basics.ToDictionary(basic => basic, basic => Score(heldOut, null, basic));
        Console.WriteLine($"{opponent.Name}: {matches.Length} replays, held-out counter {score:P1}, best basic {baselines.Values.Max():P1}.");
        return score > baselines.Values.Max()
            ? new DragonReport(parameters, Ids(training), Ids(tuning), Ids(heldOut), Seeds, score, baselines)
            : null;
    }

    public static DragonOpponentModel Fit(IEnumerable<DragonReplay> replays, string name)
    {
        var model = new DragonOpponentModel();
        foreach (var replay in replays)
        {
            var frames = replay.Frames;
            if (frames[0].State.Fighters is { Count: not 2 } || Side(frames[0].State, name) is not { } first)
                continue;
            for (int i = 1; i < frames.Length; i++)
            {
                var prior = frames[i - 1];
                var fighter = first ? prior.State.Fighter1 : prior.State.Fighter2;
                if (frames[i].TurnNumber == prior.TurnNumber + 1 &&
                    DragonOpponentModel.TryAction(frames[i], fighter.Id, out var action))
                    model.Observe(prior.State, first, action);
            }
        }
        return model;
    }

    public static bool? Side(MatchState state, string name) =>
        string.Equals(state.Fighter1.Name, name, StringComparison.OrdinalIgnoreCase) ? true
        : string.Equals(state.Fighter2.Name, name, StringComparison.OrdinalIgnoreCase) ? false : null;

    public static Command? Choose(MatchState state, bool first, DragonOpponentModel model, DragonParameters parameters)
    {
        var fighter = first ? state.Fighter1 : state.Fighter2;
        if (!fighter.IsAlive || fighter.BufferedMovesCount > 0) return null;
        var weights = model.Weights(state, !first);
        var actions = DragonOpponentModel.Actions;
        double Evaluate(Command? action)
        {
            double score = 0;
            for (int index = 0; index < actions.Count; index++)
            {
                var (next, fieldDamage) = TurnSimulator.Resolve(state, first, action, actions[index]);
                var self = first ? next.Fighter1 : next.Fighter2;
                var foe = first ? next.Fighter2 : next.Fighter1;
                var margin = DragonOpponentModel.Margin(next, self.Position);
                var center = Math.Abs(2 * self.Position.X - next.BoundsMin.X - next.BoundsMax.X) +
                    Math.Abs(2 * self.Position.Y - next.BoundsMin.Y - next.BoundsMax.Y);
                double terminal = self.IsAlive == foe.IsAlive ? 0 : self.IsAlive ? 500 : -500;
                var value = terminal + 100 * (self.HitPoints - parameters.Damage * foe.HitPoints)
                    + parameters.Safety * (Math.Min(3, margin) - (fieldDamage ? 6 : 0)) - center * 0.25;
                score += value * weights[index];
            }
            return score;
        }
        return actions.MaxBy(Evaluate);
    }

    private static string[] Ids(DragonReplay[] matches) => matches.Select(match => match.Id).ToArray();

    private static double Play(MatchState state, bool enemyFirst, DragonOpponentModel model,
        DragonParameters? parameters, Strategy? basic, int seed, CancellationToken ct)
    {
        var random = new Random(seed);
        var baseline = basic is { } strategy ? new BotStrategy(strategy) : null;
        var name = (enemyFirst ? state.Fighter2 : state.Fighter1).Name;
        for (int turn = 0; turn < 120 && BotStrategy.IsInProgress(state); turn++)
        {
            ct.ThrowIfCancellationRequested();
            var weights = model.Weights(state, enemyFirst);
            double roll = random.NextDouble();
            int action = 0;
            while (action < weights.Length - 1 && (roll -= weights[action]) >= 0) action++;
            var move = baseline is null ? Choose(state, !enemyFirst, model, parameters!) : baseline.Choose(state, name);
            state = TurnSimulator.Resolve(state, !enemyFirst, move, DragonOpponentModel.Actions[action]).State;
        }
        return Points(state, !enemyFirst) ?? 0.5;
    }

    public static double? Points(MatchState state, bool first) => state.Winner switch
    {
        "Fighter1" => first ? 1 : 0,
        "Fighter2" => first ? 0 : 1,
        "Draw" => 0.5,
        _ => null
    };
}
