using KnightFight.Game.Actions;
using KnightFight.Game.Bonuses;
using KnightFight.Game.Common;
using KnightFight.Game.Entities;

namespace KnightFight.Game.Engine;

/// <summary>
/// Interface representing an active or completed KnightFight game instance.
/// </summary>
public interface IGame
{
    Guid Id { get; }

    /// <summary>
    /// The moment the match was created, in UTC.
    /// </summary>
    DateTime StartedAt { get; }

    /// <summary>
    /// The moment the match finished, in UTC, or null while it is still running.
    /// </summary>
    DateTime? FinishedAt { get; }

    DateTime? RematchEligibleAt(string challengerId);

    int TurnNumber { get; }
    GameStatus Status { get; }
    GameWinner Winner { get; }
    BoardBounds Bounds { get; }

    Fighter Fighter1 { get; }
    Fighter Fighter2 { get; }
    IReadOnlyList<Fighter> Fighters { get; }
    IReadOnlyList<BonusEntity> Bonuses { get; }

    bool HasChallenger(string challengerId);
    Fighter? GetFighter(string challengerId);
    bool EnqueueAction(string challengerId, GameAction action);
    IReadOnlyList<GameAction> GetBufferedActions(string challengerId);
    void ClearBufferedActions(string challengerId);

    TurnResult CalculateTurn();
    GameSnapshot CreateSnapshot();
}
