using KnightFight.Api.Models.Mappers;
using KnightFight.Game.Bonuses;
using KnightFight.Game.Common;
using KnightFight.Game.Engine;
using KnightFight.Game.Management;
using KnightFight.Game.Weapons;
using Xunit;

namespace KnightFight.Api.Tests.Models.Mappers;

public class MatchMapperTests
{
    [Fact]
    public void ToDto_MapsTheFightersTheBonusesAndTheBounds()
    {
        var games = new GameManager();

        // The engine draws the weapons and the bonus types at random when a game is created,
        // so the game is created with a fixed provider to keep the expectations below stable.
        var game = games.CreateGame(
            "Alice",
            "Bob",
            "Alice",
            "Bob",
            config: null,
            randomProvider: new FixedRandomProvider(BonusType.Heart, BonusType.Horse));

        var dto = MatchMapper.ToDto(game.CreateSnapshot());

        Assert.Equal(game.Id.ToString(), dto.MatchId);
        Assert.Equal("InProgress", dto.Status);
        Assert.Equal("None", dto.Winner);
        Assert.Equal(0, dto.TurnNumber);

        // The board starts at 20x20.
        Assert.Equal(0, dto.BoundsMin.X);
        Assert.Equal(0, dto.BoundsMin.Y);
        Assert.Equal(19, dto.BoundsMax.X);
        Assert.Equal(19, dto.BoundsMax.Y);

        Assert.Equal("Alice", dto.Fighter1.Name);
        Assert.Equal(1, dto.Fighter1.Position.X);
        Assert.Equal(1, dto.Fighter1.Position.Y);
        Assert.Equal("East", dto.Fighter1.Direction);
        Assert.Equal(3, dto.Fighter1.HitPoints);
        Assert.Equal(3, dto.Fighter1.MaxHitPoints);
        Assert.True(dto.Fighter1.IsAlive);
        Assert.Equal("Sword", dto.Fighter1.MainWeapon);
        Assert.Equal("Shield", dto.Fighter1.OffhandItem);
        Assert.Empty(dto.Fighter1.ActiveBonuses);

        Assert.Equal("Bob", dto.Fighter2.Name);
        Assert.Equal(18, dto.Fighter2.Position.X);
        Assert.Equal(18, dto.Fighter2.Position.Y);
        Assert.Equal("West", dto.Fighter2.Direction);

        Assert.Equal(2, dto.Bonuses.Count);
        Assert.Contains(dto.Bonuses, b => b.Type == "Heart" && b.Position.X == 5 && b.Position.Y == 14);
        Assert.Contains(dto.Bonuses, b => b.Type == "Horse" && b.Position.X == 14 && b.Position.Y == 5);
    }

    [Fact]
    public void ToDto_MapsAGameEvent()
    {
        var events = new List<GameEvent>
        {
            new("Moved", "Alice moved to (2, 1)", "Alice", new Position(2, 1), 1),
            new("GameEnded", "Bob won the match!", null, null, null)
        };

        var dtos = events.Select(MatchMapper.ToDto).ToList();

        Assert.Equal(2, dtos.Count);
        Assert.Equal("Moved", dtos[0].EventType);
        Assert.Equal("Alice", dtos[0].SubjectId);
        Assert.Equal(2, dtos[0].Position!.X);
        Assert.Equal(1, dtos[0].Value);

        Assert.Equal("GameEnded", dtos[1].EventType);
        Assert.Null(dtos[1].SubjectId);
        Assert.Null(dtos[1].Position);
        Assert.Null(dtos[1].Value);
    }

    /// <summary>
    /// Hands out a fixed set of bonus types in the order the engine asks for them.
    /// </summary>
    private sealed class FixedRandomProvider(params BonusType[] bonusTypes) : IRandomProvider
    {
        private readonly Queue<BonusType> _bonusTypes = new(bonusTypes);

        public MainWeapon NextMainWeapon() => MainWeapon.Sword;

        public OffhandItem NextOffhandItem() => OffhandItem.Shield;

        public BonusType NextBonusType() => _bonusTypes.Dequeue();

        public int NextInt(int minValue, int maxValue) => minValue;
    }
}
