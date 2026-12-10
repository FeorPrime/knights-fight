namespace KnightFight.Game.Bonuses;

/// <summary>
/// All bonus types specified in the game design.
/// </summary>
public enum BonusType
{
    /// <summary>
    /// Adds 1 current and maximum HP for the rest of the match.
    /// </summary>
    Heart = 0,

    /// <summary>
    /// Move jumps 2 squares, or 3 if a living fighter occupies the second square.
    /// </summary>
    Horse = 1,

    /// <summary>
    /// Move action moves backwards instead of forwards.
    /// </summary>
    Reverse = 2,

    /// <summary>
    /// Whoever stands adjacent at the end of the turn is pushed 1 square away.
    /// </summary>
    Ring = 3,

    /// <summary>
    /// Immediately swap positions with the opponent upon collection.
    /// </summary>
    Tp = 4,

    /// <summary>
    /// Immediately deal 1 damage to the opponent upon collection.
    /// </summary>
    Bolt = 5,

    /// <summary>
    /// Deals 1 damage to each living fighter on pickup and again five turns later.
    /// </summary>
    Storm = 6
}
