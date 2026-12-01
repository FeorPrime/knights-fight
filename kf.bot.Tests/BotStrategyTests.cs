using Kf.Sdk;
using KnightFight.Bot;

namespace KnightFight.Bot.Tests;

public class BotStrategyTests
{
    [Theory]
    [InlineData(MainWeapon.Sword, 6, Command.HitMain)]
    [InlineData(MainWeapon.Spear, 7, Command.HitMain)]
    [InlineData(MainWeapon.Bow, 8, Command.HitMain)]
    [InlineData(MainWeapon.Bow, 10, Command.HitMain)]
    [InlineData(MainWeapon.Sword, 8, Command.Move)]
    public void DuelAttacksOrApproaches(MainWeapon weapon, int enemyX, Command expected)
    {
        var state = State(Fighter("bot", 5, 5, Direction.East, weapon),
            Fighter("enemy", enemyX, 5, Direction.West));
        var strategy = new BotStrategy(Strategy.Duel);
        Assert.Equal(expected, strategy.Choose(state, "bot"));
        Assert.Null(strategy.Choose(state, "someone else"));
    }

    [Fact]
    public void BonusThenCenterSwitchesGoalsAfterPickup()
    {
        var strategy = new BotStrategy(Strategy.BonusThenCenter);
        var bonus = new Bonus { Type = BonusType.Ring, Position = new Position(5, 4) };
        var enemy = Fighter("enemy", 16, 16, Direction.North);
        var start = State(Fighter("bot", 5, 5, Direction.North), enemy, [bonus]);
        Assert.Equal(Command.Move, strategy.Choose(start, "bot"));
        Assert.Equal(Command.TurnRight, new BotStrategy(Strategy.Center).Choose(start, "bot"));
        var pickedUp = State(Fighter("bot", 5, 4, Direction.North), enemy,
            [new Bonus { Type = BonusType.Ring, Position = new Position(5, 3) }]);
        Assert.Equal(Command.TurnRight, strategy.Choose(pickedUp, "bot"));
    }

    [Fact]
    public void BonusThenDuelTakesNearestBonusThenAttacks()
    {
        var strategy = new BotStrategy(Strategy.BonusThenDuel);
        var enemy = Fighter("enemy", 5, 3, Direction.East);
        var nearest = new Bonus { Type = BonusType.Reverse, Position = new Position(5, 4) };
        var other = new Bonus { Type = BonusType.Ring, Position = new Position(6, 5) };
        var start = State(Fighter("bot", 5, 5, Direction.North), enemy, [other, nearest]);
        Assert.Equal(Command.Move, strategy.Choose(start, "bot"));
        var pickedUp = State(Fighter("bot", 5, 4, Direction.North), enemy, [other]);
        Assert.Equal(Command.HitMain, strategy.Choose(pickedUp, "bot"));
        var approach = State(Fighter("bot", 5, 4, Direction.North),
            Fighter("enemy", 5, 2, Direction.East), [other]);
        Assert.Equal(Command.Move, strategy.Choose(approach, "bot"));
    }

    [Fact]
    public void FlankAvoidsSpearLane()
    {
        var state = State(Fighter("bot", 7, 9, Direction.East),
            Fighter("enemy", 9, 9, Direction.West, MainWeapon.Spear));
        Assert.Equal(Command.TurnLeft, new BotStrategy(Strategy.Flank).Choose(state, "bot"));
    }

    [Theory]
    [InlineData(OffhandItem.Shield, MainWeapon.Bow, 12)]
    [InlineData(OffhandItem.Hammer, MainWeapon.Spear, 10)]
    public void CenterUsesOffhandAgainstImmediateThreat(OffhandItem item, MainWeapon weapon, int enemyX)
    {
        var state = State(Fighter("bot", 9, 9, Direction.East, item: item),
            Fighter("enemy", enemyX, 9, Direction.West, weapon));
        Assert.Equal(Command.HitOff, new BotStrategy(Strategy.Center).Choose(state, "bot"));
    }

    private static MatchState State(Fighter me, Fighter enemy, IReadOnlyList<Bonus>? bonuses = null) => new()
    {
        Status = "InProgress", BoundsMax = new Position(19, 19),
        Fighter1 = me, Fighter2 = enemy, Bonuses = bonuses ?? []
    };

    private static Fighter Fighter(string name, int x, int y, Direction direction,
        MainWeapon weapon = MainWeapon.Sword, OffhandItem item = OffhandItem.Shield) => new()
    {
        Name = name, Position = new Position(x, y), Direction = direction, MainWeapon = weapon,
        OffhandItem = item, HitPoints = 3, MaxHitPoints = 3, IsAlive = true
    };
}
