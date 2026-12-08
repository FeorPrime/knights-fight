using Kf.Sdk;
using KnightFight.Game.Engine;
using EngineAction = KnightFight.Game.Actions.GameAction;
using EngineBonus = KnightFight.Game.Bonuses.BonusType;
using EngineFighter = KnightFight.Game.Entities.Fighter;
using EngineWeapon = KnightFight.Game.Weapons.MainWeapon;
using EngineOffhand = KnightFight.Game.Weapons.OffhandItem;
using EngineDirection = KnightFight.Game.Common.Direction;

namespace KnightFight.Bot;

// Each rollout uses the production engine, including pickup, utility, ring and shrink ordering.
internal static class TurnSimulator
{
    public static (MatchState State, bool FieldDamage) Resolve(
        MatchState state, bool first, Command? command, Command? opponent)
    {
        var bonuses = state.Bonuses.Select(bonus => new KnightFight.Game.Bonuses.BonusEntity(
            (EngineBonus)bonus.Type, new(bonus.Position.X, bonus.Position.Y), bonus.HitPoints,
            Guid.TryParse(bonus.Id, out var id) ? id : null)
        {
            HitPoints = bonus.HitPoints,
            IsCollected = bonus.IsCollected
        }).ToArray();
        var config = new GameConfig
        {
            InitialBounds = new(state.BoundsMin.X, state.BoundsMax.X, state.BoundsMin.Y, state.BoundsMax.Y),
            TurnsPerShrink = (state.TurnNumber + 1) % 5 == 0 ? 1 : int.MaxValue
        };
        var game = new KnightFight.Game.Engine.Game("first", "second", state.Fighter1.Name,
            state.Fighter2.Name, config, restoredBonuses: bonuses);
        CopyFighter(state.Fighter1, game.Fighter1);
        CopyFighter(state.Fighter2, game.Fighter2);
        game.EnqueueAction(first ? "first" : "second", Action(command));
        game.EnqueueAction(first ? "second" : "first", Action(opponent));
        var result = game.CalculateTurn();
        var snapshot = result.StateAfterTurn;
        return (new MatchState
        {
            MatchId = state.MatchId,
            TurnNumber = state.TurnNumber + 1,
            Status = snapshot.Status.ToString(),
            Winner = snapshot.Winner.ToString(),
            BoundsMin = new(snapshot.Bounds.MinX, snapshot.Bounds.MinY),
            BoundsMax = new(snapshot.Bounds.MaxX, snapshot.Bounds.MaxY),
            Fighter1 = ConvertFighter(snapshot.Fighter1),
            Fighter2 = ConvertFighter(snapshot.Fighter2),
            Bonuses = snapshot.Bonuses.Select(b => new Bonus
            {
                Id = b.Id.ToString(), Type = (BonusType)b.Type, Position = new(b.Position.X, b.Position.Y),
                HitPoints = b.HitPoints, IsCollected = b.IsCollected, IsDestroyed = b.IsDestroyed
            }).ToArray()
        }, result.Events.Any(e => e.EventType == "OutOfBoundsDamage" &&
            e.SubjectId == (first ? "first" : "second")));
    }

    private static EngineAction Action(Command? command) =>
        command is { } value ? (EngineAction)((int)value + 1) : EngineAction.Wait;

    private static void CopyFighter(Fighter source, EngineFighter target)
    {
        target.Position = new(source.Position.X, source.Position.Y);
        target.Direction = (EngineDirection)source.Direction;
        target.MainWeapon = (EngineWeapon)source.MainWeapon;
        target.OffhandItem = (EngineOffhand)source.OffhandItem;
        target.HitPoints = source.HitPoints;
        target.MaxHitPoints = source.MaxHitPoints;
        foreach (var bonus in source.ActiveBonuses)
            if (Enum.TryParse<EngineBonus>(bonus, true, out var parsed))
                target.AddBonus(parsed);
    }

    private static Fighter ConvertFighter(FighterSnapshot source) => new()
    {
        Name = source.Name, Position = new(source.Position.X, source.Position.Y),
        Direction = (Direction)source.Direction, MainWeapon = (MainWeapon)source.MainWeapon,
        OffhandItem = (OffhandItem)source.OffhandItem, HitPoints = source.HitPoints,
        MaxHitPoints = source.MaxHitPoints, IsAlive = source.IsAlive,
        IsShieldActive = source.IsShieldActive,
        ActiveBonuses = source.ActiveBonuses.Select(b => b.ToString()).ToArray()
    };
}
