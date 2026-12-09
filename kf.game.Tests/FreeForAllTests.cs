using KnightFight.Game.Actions;
using KnightFight.Game.Common;
using KnightFight.Game.Engine;
using KnightFight.Game.Management;

namespace KnightFight.Game.Tests;

public class FreeForAllTests
{
    private static Engine.Game CreateGame() => new(
        [new("first"), new("second"), new("third"), new("fourth")],
        config: new GameConfig { TurnsPerShrink = 1, InitialFighterHp = 1 });

    [Fact]
    public void RecordsWinnerAndTiedPlacementsAcrossTurns()
    {
        var game = CreateGame();
        Assert.Equal(4, game.Fighters.Select(fighter => fighter.Position).Distinct().Count());
        game.Fighters[0].Position = new Position(0, 0);
        game.Fighters[1].Position = new Position(10, 10);
        game.Fighters[2].Position = new Position(11, 11);
        game.Fighters[3].Position = new Position(12, 12);
        Assert.Equal(4, game.CalculateTurn().StateAfterTurn.Fighters.Count);
        Assert.False(game.EnqueueAction("FIRST", GameAction.Move));
        game.Fighters[1].Position = new Position(1, 1);
        game.Fighters[2].Position = new Position(1, 2);

        var result = game.CalculateTurn().StateAfterTurn;

        Assert.Equal("fourth", result.WinnerId);
        Assert.Equal(new[] { 4, 2, 2, 1 }, result.Placements.Select(placement => placement.Place));
        Assert.All(game.Fighters, fighter => Assert.NotNull(game.RematchEligibleAt(fighter.Id)));
    }

    [Fact]
    public void SameTurnEliminationsTieForFirstInADraw()
    {
        var game = CreateGame();
        for (var slot = 0; slot < game.Fighters.Count; slot++)
            game.Fighters[slot].Position = new Position(0, slot);

        var result = game.CalculateTurn().StateAfterTurn;

        Assert.Equal(GameWinner.Draw, result.Winner);
        Assert.Null(result.WinnerId);
        Assert.All(result.Placements, placement => Assert.Equal(1, placement.Place));
    }

    [Fact]
    public async Task RegistersEveryFighterOnlyAfterPersistenceAndUnindexesOnRemoval()
    {
        IGameManager manager = new GameManager();
        FighterEntry[] roster = [new("first"), new("second"), new("third"), new("fourth")];

        await Assert.ThrowsAsync<InvalidOperationException>(() => manager.CreatePersistedGameAsync(roster,
            _ => throw new InvalidOperationException("Persistence failed.")));
        Assert.Empty(manager.GetAllGames());

        var game = await manager.CreatePersistedGameAsync(roster, pending =>
        {
            Assert.Null(manager.GetGame(pending.Id));
            return Task.CompletedTask;
        });
        Assert.All(roster, entry => Assert.Same(game, manager.GetGameByChallenger(entry.Id.ToUpperInvariant())));
        Assert.True(manager.RemoveGame(game.Id));
        Assert.All(roster, entry => Assert.Empty(manager.GetGamesByChallenger(entry.Id)));
    }
}
