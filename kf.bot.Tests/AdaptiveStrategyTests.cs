using Kf.Sdk;
using KnightFight.Bot;
using KnightFight.Game.Engine;
using EngineAction = KnightFight.Game.Actions.GameAction;

namespace KnightFight.Bot.Tests;

public class AdaptiveStrategyTests
{
    [Theory]
    [InlineData(MainWeapon.Bow, MainWeapon.Sword, OffhandItem.Hammer, Strategy.Center)]
    [InlineData(MainWeapon.Sword, MainWeapon.Spear, OffhandItem.Shield, Strategy.Flank)]
    [InlineData(MainWeapon.Spear, MainWeapon.Bow, OffhandItem.GrapplingHook, Strategy.Duel)]
    public void ChooserUsesBothWeaponsAndEnemyOffhand(
        MainWeapon mine, MainWeapon enemy, OffhandItem offhand, Strategy expected)
    {
        var state = State(0, Fighter("bot", 8, 8, Direction.East, mine),
            Fighter("enemy", 14, 14, Direction.West, enemy, offhand));
        Assert.Equal(expected, StrategyChooser.Choose(state, state.Fighter1, state.Fighter2));
    }

    [Theory]
    [InlineData(BonusType.Ring, Strategy.BonusThenCenter)]
    [InlineData(BonusType.Bolt, Strategy.BonusThenCenter)]
    [InlineData(BonusType.Reverse, Strategy.Flank)]
    [InlineData(BonusType.Storm, Strategy.Flank)]
    public void ChooserDistinguishesUsefulBonuses(BonusType bonus, Strategy expected)
    {
        var state = State(0, Fighter("bot", 8, 8, Direction.East),
            Fighter("enemy", 16, 16, Direction.West),
            [new Bonus { Type = bonus, Position = new(9, 8), HitPoints = 1 }]);
        Assert.Equal(expected, StrategyChooser.Choose(state, state.Fighter1, state.Fighter2));
    }

    [Theory]
    [InlineData(Strategy.Duel)]
    [InlineData(Strategy.Adaptive)]
    public void LeavesEdgeBeforeShrinkEvenWhenAnAttackIsAvailable(Strategy strategy)
    {
        var state = State(4, Fighter("bot", 0, 5, Direction.East, MainWeapon.Spear),
            Fighter("enemy", 2, 5, Direction.West));
        Assert.Equal(Command.Move, new BotStrategy(strategy).Choose(state, "bot"));
    }

    [Fact]
    public void StartsTurningBeforeEscapeDeadline()
    {
        var state = State(3, Fighter("bot", 0, 5, Direction.North),
            Fighter("enemy", 15, 15, Direction.West));
        Assert.Equal(Command.TurnRight, new BotStrategy(Strategy.Adaptive).Choose(state, "bot"));
    }

    [Theory]
    [InlineData("Horse", 0, Direction.East)]
    [InlineData("Reverse", 0, Direction.West)]
    public void EscapeUsesMovementBonus(string bonus, int x, Direction facing)
    {
        var me = new Fighter
        {
            Name = "bot", Position = new(x, 5), Direction = facing, IsAlive = true,
            HitPoints = 3, MaxHitPoints = 3, ActiveBonuses = [bonus]
        };
        var state = State(4, me, Fighter("enemy", 15, 15, Direction.West));
        Assert.Equal(Command.Move, new BotStrategy(Strategy.Adaptive).Choose(state, "bot"));
    }

    [Fact]
    public void DoesNotTryToEscapeHammerByMovingIntoOpponent()
    {
        var state = State(4, Fighter("bot", 1, 5, Direction.East),
            Fighter("enemy", 2, 5, Direction.West, offhand: OffhandItem.Hammer));
        Assert.NotEqual(Command.Move, new BotStrategy(Strategy.Adaptive).Choose(state, "bot"));
    }

    [Fact]
    public void RolloutPreservesHistoricalDuplicateLoadoutsAndBonusSlots()
    {
        var state = State(0, Fighter("bot", 8, 8, Direction.East),
            Fighter("enemy", 16, 16, Direction.West),
            [new Bonus { Type = BonusType.Heart, Position = new(7, 7), HitPoints = 1, IsCollected = true },
             new Bonus { Type = BonusType.Heart, Position = new(9, 8), HitPoints = 1 }]);
        var (next, _) = TurnSimulator.Resolve(state, true, Command.Move, null);
        Assert.Equal(state.Fighter1.MainWeapon, next.Fighter1.MainWeapon);
        Assert.Equal(state.Fighter2.MainWeapon, next.Fighter2.MainWeapon);
        Assert.Equal(state.Fighter2.OffhandItem, next.Fighter2.OffhandItem);
        Assert.Equal(2, next.Bonuses.Count);
        Assert.All(next.Bonuses, bonus => Assert.True(bonus.IsCollected));
        Assert.Equal(4, next.Fighter1.MaxHitPoints);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(19)]
    public void FullEngineGamesAvoidFieldDamageWhileSafeFieldExists(int seed)
    {
        var game = new KnightFight.Game.Engine.Game("bot", "enemy",
            randomProvider: new DefaultRandomProvider(seed));
        var bot = new BotStrategy(Strategy.Adaptive);
        while (game.Status == GameStatus.InProgress && game.TurnNumber < 49)
        {
            var snapshot = game.CreateSnapshot();
            var state = new MatchState
            {
                Status = "InProgress", TurnNumber = snapshot.TurnNumber,
                BoundsMin = new(snapshot.Bounds.MinX, snapshot.Bounds.MinY),
                BoundsMax = new(snapshot.Bounds.MaxX, snapshot.Bounds.MaxY),
                Fighter1 = Convert(snapshot.Fighter1), Fighter2 = Convert(snapshot.Fighter2),
                Bonuses = snapshot.Bonuses.Select(b => new Bonus
                {
                    Type = (BonusType)b.Type, Position = new(b.Position.X, b.Position.Y),
                    HitPoints = b.HitPoints, IsCollected = b.IsCollected, IsDestroyed = b.IsDestroyed
                }).ToArray()
            };
            var command = bot.Choose(state, "bot");
            if (command is { } value)
                game.EnqueueAction("bot", (EngineAction)((int)value + 1));
            var turn = game.CalculateTurn();
            Assert.DoesNotContain(turn.Events, e => e.EventType == "OutOfBoundsDamage" && e.SubjectId == "bot");
        }
    }

    private static Fighter Convert(FighterSnapshot f) => new()
    {
        Name = f.Name, Position = new(f.Position.X, f.Position.Y), Direction = (Direction)f.Direction,
        MainWeapon = (MainWeapon)f.MainWeapon, OffhandItem = (OffhandItem)f.OffhandItem,
        HitPoints = f.HitPoints, MaxHitPoints = f.MaxHitPoints, IsAlive = f.IsAlive,
        ActiveBonuses = f.ActiveBonuses.Select(b => b.ToString()).ToArray()
    };

    private static MatchState State(int turn, Fighter me, Fighter enemy, IReadOnlyList<Bonus>? bonuses = null) =>
        new() { Status = "InProgress", TurnNumber = turn, BoundsMax = new(19, 19),
            Fighter1 = me, Fighter2 = enemy, Bonuses = bonuses ?? [] };

    private static Fighter Fighter(string name, int x, int y, Direction facing,
        MainWeapon weapon = MainWeapon.Sword, OffhandItem offhand = OffhandItem.Shield) =>
        new() { Name = name, Position = new(x, y), Direction = facing, MainWeapon = weapon,
            OffhandItem = offhand, HitPoints = 3, MaxHitPoints = 3, IsAlive = true };
}
