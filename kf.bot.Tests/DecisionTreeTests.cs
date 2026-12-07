using Kf.Sdk;

namespace KnightFight.Bot.Tests;

public sealed class DecisionTreeTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"kf-{Guid.NewGuid():N}.sqlite3");

    [Fact]
    public void BranchesReflectPositionTurnHealthAndBonuses()
    {
        var state = State();
        var me = state.Fighter1;
        var enemy = state.Fighter2;
        var path = DecisionTreeMatch.Branches(state, me, enemy);
        Assert.NotEqual(path[1], DecisionTreeMatch.Branches(state, me, Second(new(6, 2)))[1]);
        Assert.NotEqual(path[2], DecisionTreeMatch.Branches(State(turn: 18), me, enemy)[2]);
        Assert.NotEqual(path[3], DecisionTreeMatch.Branches(state, First(hp: 1), enemy)[3]);
        var bonus = new Bonus { Type = BonusType.Ring, Position = new(4, 2), HitPoints = 1 };
        var withBonus = State(bonuses: [bonus]);
        Assert.NotEqual(path[4], DecisionTreeMatch.Branches(withBonus, me, enemy)[4]);
        var collected = new Bonus { Type = bonus.Type, Position = bonus.Position, IsCollected = true };
        Assert.Equal(path[4], DecisionTreeMatch.Branches(State(bonuses: [collected]), me, enemy)[4]);
        Assert.NotEqual(path[5], DecisionTreeMatch.Branches(state, me, Second(effects: ["Ring"]))[5]);
    }

    [Theory]
    [InlineData("Fighter2", 1.25)]
    [InlineData("Fighter1", -0.75)]
    [InlineData("Draw", 0.25)]
    public void FinishedMatchPersistsRewardForBotAsSecondFighter(string winner, double reward)
    {
        var state = State();
        var me = state.Fighter2;
        var enemy = state.Fighter1;
        var matchup = DecisionTreeMatch.Matchup(me, enemy);
        var finished = State(first: First(hp: 0), status: "Finished", winner: winner);
        Command? choice;
        using (var store = new TreeWeightStore(_path))
        {
            var bot = new BotStrategy(Strategy.DecisionTree, store);
            choice = bot.Choose(state, me.Name);
            bot.RecordDecision();
            bot.CompleteMatch(State(id: "other", status: "Finished", winner: winner), me.Name);
            bot.CompleteMatch(State(winner: winner), me.Name);
            Assert.Empty(store.Load(matchup));
            bot.CompleteMatch(finished, me.Name);
            bot.CompleteMatch(finished, me.Name);
        }

        using var reopened = new TreeWeightStore(_path);
        reopened.Learn(state.MatchId, me.Name, matchup, [new("root", DecisionTreeMatch.ActionId(choice))], reward);
        var learned = reopened.Load(matchup);
        Assert.Equal(6, learned.Count);
        Assert.All(learned.Values, weight => Assert.Equal(new TreeWeight(1, reward), weight));
        Assert.Empty(reopened.Load(DecisionTreeMatch.Matchup(enemy, me)));
    }

    [Fact]
    public void LearnsOnlyRecordedDecisions()
    {
        using var store = new TreeWeightStore(_path);
        var state = State();
        var bot = new BotStrategy(Strategy.DecisionTree, store);
        bot.Choose(state, state.Fighter1.Name);
        bot.CompleteMatch(State(status: "Finished", winner: "Fighter1"), state.Fighter1.Name);
        Assert.Empty(store.Load(DecisionTreeMatch.Matchup(state.Fighter1, state.Fighter2)));
    }

    [Fact]
    public void LearnedWeightsBreakTacticalTiesButCannotOverrideFieldSafety()
    {
        using var store = new TreeWeightStore(_path);
        var state = State();
        var me = state.Fighter1;
        var enemy = state.Fighter2;
        var matchup = DecisionTreeMatch.Matchup(me, enemy);
        for (var sample = 0; sample < 20; sample++)
            store.Learn($"training-{sample}", me.Name, matchup, [new("root", (int)Command.TurnLeft)], 1.25);
        var tree = new DecisionTreeMatch(store, new Random(1));
        tree.Observe(state, me, enemy);
        Assert.Equal(Command.TurnLeft, tree.Choose(state, true, Command.Move));

        var atEdge = State(turn: 4, first: First(new(0, 3)));
        Assert.Equal(Command.Move, tree.Choose(atEdge, true, Command.Move));
    }

    [Fact]
    public void WeightsPathDefaultsNextToConfigAndSupportsRelativeOverride()
    {
        var directory = Path.GetTempPath();
        var configPath = Path.Combine(directory, "config.json");
        var config = new BotConfig("bot", "test", "http://localhost", null, 5051);
        Assert.Equal(Path.Combine(directory, "config.weights.sqlite3"), config.ResolveWeightsPath(configPath));
        Assert.Equal(Path.Combine(directory, "custom.sqlite3"),
            (config with { WeightsPath = "custom.sqlite3" }).ResolveWeightsPath(configPath));
    }

    public void Dispose() => File.Delete(_path);

    private static MatchState State(int turn = 0, Fighter? first = null, IReadOnlyList<Bonus>? bonuses = null,
        string id = "match", string status = "InProgress", string winner = "None") => new()
    {
        MatchId = id, Status = status, Winner = winner, TurnNumber = turn, BoundsMax = new(19, 19),
        Fighter1 = first ?? First(), Fighter2 = Second(), Bonuses = bonuses ?? []
    };

    private static Fighter First(Position? position = null, int hp = 3) => new()
    {
        Name = "first", Position = position ?? new(2, 2), Direction = Direction.East,
        MainWeapon = MainWeapon.Sword, OffhandItem = OffhandItem.Shield,
        HitPoints = hp, MaxHitPoints = 3, IsAlive = hp > 0
    };

    private static Fighter Second(Position? position = null, IReadOnlyList<string>? effects = null) => new()
    {
        Name = "second", Position = position ?? new(15, 14), Direction = Direction.West,
        MainWeapon = MainWeapon.Bow, OffhandItem = OffhandItem.Hammer,
        HitPoints = 3, MaxHitPoints = 3, IsAlive = true, ActiveBonuses = effects ?? []
    };
}
