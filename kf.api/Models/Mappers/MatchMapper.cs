using KnightFight.Api.Models.Responses;
using KnightFight.Game.Common;
using KnightFight.Game.Engine;

namespace KnightFight.Api.Models.Mappers;

/// <summary>
/// Projects the engine's snapshot and events into the wire format the clients read.
/// The engine types never reach the wire - a change inside the engine stays invisible
/// to the clients as long as this projection keeps its shape.
/// </summary>
public static class MatchMapper
{
    public static MatchStateDto ToDto(GameSnapshot snapshot) => new(
        snapshot.GameId.ToString(),
        snapshot.Status.ToString(),
        snapshot.Winner.ToString(),
        snapshot.TurnNumber,
        ToDto(snapshot.Bounds.MinX, snapshot.Bounds.MinY),
        ToDto(snapshot.Bounds.MaxX, snapshot.Bounds.MaxY),
        ToDto(snapshot.Fighter1),
        ToDto(snapshot.Fighter2),
        snapshot.Bonuses.Select(ToDto).ToList(),
        Fighters: snapshot.Fighters.Count == 4 ? snapshot.Fighters.Select(ToDto).ToArray() : null,
        WinnerId: snapshot.Fighters.Count == 4 ? snapshot.WinnerId : null,
        Placements: snapshot.Fighters.Count == 4 ? snapshot.Placements.Select(placement =>
            new MatchPlacementDto(placement.FighterId, placement.Place, placement.EliminatedOnTurn)).ToArray() : null);

    public static FighterStateDto ToDto(FighterSnapshot fighter) => new(
        fighter.Id,
        fighter.Name,
        ToDto(fighter.Position),
        fighter.Direction.ToString(),
        fighter.HitPoints,
        fighter.MaxHitPoints,
        fighter.IsAlive,
        fighter.IsShieldActive,
        fighter.MainWeapon.ToString(),
        fighter.OffhandItem.ToString(),
        fighter.ActiveBonuses.Select(b => b.ToString()).ToList(),
        fighter.BufferedMovesCount);

    public static BonusStateDto ToDto(BonusSnapshot bonus) => new(
        bonus.Id,
        bonus.Type.ToString(),
        ToDto(bonus.Position),
        bonus.HitPoints,
        bonus.IsCollected,
        bonus.IsDestroyed);

    public static MatchEventDto ToDto(GameEvent gameEvent) => new(
        gameEvent.EventType,
        gameEvent.Description,
        gameEvent.SubjectId,
        gameEvent.Position is null ? null : ToDto(gameEvent.Position.Value),
        gameEvent.Value);

    public static PositionDto ToDto(Position position) => new(position.X, position.Y);

    private static PositionDto ToDto(int x, int y) => new(x, y);
}
