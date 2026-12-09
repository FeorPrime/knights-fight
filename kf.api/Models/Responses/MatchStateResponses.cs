using System.Text.Json.Serialization;

namespace KnightFight.Api.Models.Responses;

/// <summary>
/// A cell on the battlefield.
/// </summary>
public record PositionDto(int X, int Y);

/// <summary>
/// The state of one fighter.
/// </summary>
public record FighterStateDto(
    string Id,
    string Name,
    PositionDto Position,
    string Direction,
    int HitPoints,
    int MaxHitPoints,
    bool IsAlive,
    bool IsShieldActive,
    string MainWeapon,
    string OffhandItem,
    IReadOnlyList<string> ActiveBonuses,
    int BufferedMovesCount);

/// <summary>
/// The state of one bonus entity on the battlefield.
/// </summary>
public record BonusStateDto(
    Guid Id,
    string Type,
    PositionDto Position,
    int HitPoints,
    bool IsCollected,
    bool IsDestroyed);

/// <summary>
/// The whole state of a match at one point in time.
/// </summary>
public record MatchStateDto(
    string MatchId,
    string Status,
    string Winner,
    int TurnNumber,
    PositionDto BoundsMin,
    PositionDto BoundsMax,
    FighterStateDto Fighter1,
    FighterStateDto Fighter2,
    IReadOnlyList<BonusStateDto> Bonuses,
    string? Fighter1AvatarUrl = null,
    string? Fighter2AvatarUrl = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<FighterStateDto>? Fighters = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? WinnerId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<MatchPlacementDto>? Placements = null);

public record MatchPlacementDto(string FighterId, int Place, int? EliminatedOnTurn);

/// <summary>
/// One thing that happened during a turn.
/// </summary>
public record MatchEventDto(
    string EventType,
    string Description,
    string? SubjectId,
    PositionDto? Position,
    int? Value);

/// <summary>
/// One frame of the match stream: either the current state or a resolved turn.
/// </summary>
public record MatchEventFrameDto(
    string MatchId,
    string Kind,
    int TurnNumber,
    IReadOnlyList<MatchEventDto> Events,
    MatchStateDto State);
