using KnightFight.Bot;
using Kf.Sdk;
using Xunit;

namespace KnightFight.Bot.Tests;

public class DragonTests
{
    [Theory]
    [InlineData(19)]
    [InlineData(1)]
    public void FreeForAllMovesTowardTheCenterWhenFacingAway(int edge)
    {
        var match = new MatchState
        {
            BoundsMax = new Position(edge, edge),
            Fighters = [
                new Fighter { Id = "bot", Position = new Position(-1, 0), Direction = Direction.West, IsAlive = true, HitPoints = 5 },
                new Fighter { Id = "opponent", Position = new Position(edge, edge), IsAlive = true, HitPoints = 5 },
                new Fighter { Id = "dead1" },
                new Fighter { Id = "dead2" }
            ]
        };

        Assert.Contains(TurnSimulator.ChooseFreeForAll(match, "bot", Strategy.Center),
            new Command?[] { Command.TurnLeft, Command.TurnRight });
    }

    [Theory]
    [InlineData("Wait", 0)]
    [InlineData("HitOffhand", 5)]
    [InlineData("Unsupported", -1)]
    public void ParsesResolvedActionsAndRejectsUnknownLabels(string label, int expected)
    {
        var frame = new DragonFrame(2, new MatchState(),
            [new DragonEvent("ActionPopped", $"Opponent performed {label}", "opponent")]);
        Assert.Equal(expected >= 0, DragonOpponentModel.TryAction(frame, "opponent", out var action));
        Assert.Equal(expected, action);
        Assert.False(DragonOpponentModel.TryAction(frame, "other", out _));
    }

    [Fact]
    public void ModelUsesTheObservedActionForEachLoadout()
    {
        var model = new DragonOpponentModel();
        MatchState Setup(MainWeapon weapon) => new()
        {
            Fighter1 = new Fighter { MainWeapon = weapon, Position = new Position(4, 4) },
            Fighter2 = new Fighter { Position = new Position(4, 5) },
            BoundsMax = new Position(19, 19)
        };
        var sword = Setup(MainWeapon.Sword);
        var bow = Setup(MainWeapon.Bow);
        for (int i = 0; i < 10; i++)
        {
            model.Observe(sword, true, 4);
            model.Observe(bow, true, 1);
        }
        Assert.True(model.Weights(sword, true)[4] > model.Weights(sword, true)[1]);
        Assert.True(model.Weights(bow, true)[1] > model.Weights(bow, true)[4]);
    }

    [Fact]
    public void ResultsAreIdempotentAndEveryTenthLossQueuesTraining()
    {
        var state = new DragonState();
        for (int index = 0; index < 10; index++)
        {
            state.Record(index.ToString(), "Opponent", Strategy.Center, 0);
            state.Record(index.ToString(), "Opponent", Strategy.Center, 0);
        }
        Assert.Equal(10, state.Opponent("Opponent").Losses);
        Assert.True(state.Opponent("Opponent").Due);
        Assert.Equal(10, state.Ratings[Strategy.Center].Games);
        state.Record("draw", "Opponent", null, 0.5);
        Assert.Equal(0, state.Opponent("Opponent").Losses);
    }

    [Fact]
    public void FallbackOnlySelectsFromTheTopTwo()
    {
        var state = new DragonState();
        state.Record("one", "A", Strategy.Center, 1);
        state.Record("two", "A", Strategy.Flank, 1);
        var random = new Random(12);
        var selected = Enumerable.Range(0, 100).Select(_ => state.SelectBasic(random)).ToHashSet();
        Assert.True(selected.SetEquals([Strategy.Center, Strategy.Flank]));
    }
}
