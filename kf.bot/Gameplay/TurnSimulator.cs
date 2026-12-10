using Kf.Sdk;
using KnightFight.Game.Common;
using KnightFight.Game.Engine;
using Position = Kf.Sdk.Position;
using Direction = Kf.Sdk.Direction;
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
    private static readonly Command?[] FreeForAllActions =
        [null, Command.Move, Command.TurnLeft, Command.TurnRight, Command.HitMain, Command.HitOff];

    public static Command? ChooseFreeForAll(MatchState state, string name, Strategy strategy = Strategy.Adaptive)
    {
        if (state.Fighters is not { Count: 4 } roster) return null;
        var self = roster.FirstOrDefault(fighter => string.Equals(fighter.Id, name, StringComparison.OrdinalIgnoreCase));
        if (self is not { IsAlive: true }) return null;
        var opponents = roster.Where(fighter => fighter.IsAlive && fighter.Id != self.Id).ToArray();
        if (opponents.Length == 0) return null;
        var bounds = new KnightFight.Game.Common.BoardBounds(state.BoundsMin.X, state.BoundsMax.X, state.BoundsMin.Y, state.BoundsMax.Y);
        var nextBounds = (state.TurnNumber + 1) % 5 == 0 ? bounds.Shrink(1) : bounds;
        if (bounds.Width < 4 || bounds.Height < 4)
        {
            var direction = (EngineDirection)self.Direction;
            var position = new KnightFight.Game.Common.Position(self.Position.X, self.Position.Y);
            var target = nextBounds.Width > 0 && nextBounds.Height > 0 ? nextBounds : bounds;
            if (!target.Contains(position))
                return FreeForAllActions.Where(action => action is Command.Move or Command.TurnLeft or Command.TurnRight)
                    .MinBy(action => ProjectedCenterDistance(position, direction, action, target));
            return Command.HitMain;
        }

        return FreeForAllActions.Select(action => (Action: action, Score: FreeForAllActions.Min(response =>
        {
            var game = new KnightFight.Game.Engine.Game(roster.Select(fighter => new FighterEntry(fighter.Id, fighter.Name)).ToArray(),
                config: new GameConfig { InitialBounds = bounds, TurnsPerShrink = int.MaxValue },
                restoredBonuses: RestoreBonuses(state));
            for (var slot = 0; slot < roster.Count; slot++) CopyFighter(roster[slot], game.Fighters[slot]);
            game.EnqueueAction(self.Id, Action(action));
            foreach (var opponent in opponents) game.EnqueueAction(opponent.Id, Action(response));
            var snapshot = game.CalculateTurn().StateAfterTurn;
            var mine = snapshot.Fighters.Single(fighter => fighter.Id == self.Id);
            if (!mine.IsAlive) return -1000.0;
            var outsidePenalty = nextBounds.Contains(mine.Position) ? 0 : mine.HitPoints == 1 ? 1000 : 60;
            var inflicted = opponents.Sum(opponent => opponent.HitPoints - snapshot.Fighters.Single(fighter => fighter.Id == opponent.Id).HitPoints);
            var centerDistance = Math.Abs(mine.Position.X - (bounds.MinX + bounds.MaxX) / 2.0) +
                Math.Abs(mine.Position.Y - (bounds.MinY + bounds.MaxY) / 2.0);
            var threatDistance = snapshot.Fighters.Where(fighter => fighter.Id != self.Id && fighter.IsAlive)
                .Select(fighter => mine.Position.ChebyshevDistance(fighter.Position)).DefaultIfEmpty(0).Min();
            var headingDistance = ProjectedCenterDistance(mine.Position, mine.Direction, Command.Move, nextBounds);
            var score = mine.HitPoints * 20 + inflicted * 15 - outsidePenalty - centerDistance - threatDistance * 0.1
                - headingDistance * 0.25;
            return score + (strategy switch
            {
                Strategy.Duel => inflicted * 10 - threatDistance * 3,
                Strategy.Center => -centerDistance * 4,
                Strategy.Flank => threatDistance * 2 + mine.HitPoints * 5,
                Strategy.BonusThenCenter => state.Bonuses
                    .Where(bonus => !bonus.IsCollected && !bonus.IsDestroyed &&
                        nextBounds.Contains(new(bonus.Position.X, bonus.Position.Y)))
                    .Select(bonus => 16 - 2.0 * mine.Position.ChebyshevDistance(new(bonus.Position.X, bonus.Position.Y)))
                    .Append(0).Max() - centerDistance,
                _ => 0
            });
        }))).OrderByDescending(choice => choice.Score).First().Action;
    }

    private static double ProjectedCenterDistance(KnightFight.Game.Common.Position position,
        EngineDirection direction, Command? action, KnightFight.Game.Common.BoardBounds bounds)
    {
        var heading = action switch
        {
            Command.TurnLeft => direction.TurnLeft(),
            Command.TurnRight => direction.TurnRight(),
            _ => direction
        };
        var (dx, dy) = heading.ToDelta();
        var steps = action == Command.Move ? 2 : 1;
        var x = position.X + dx * steps;
        var y = position.Y + dy * steps;
        return Math.Abs(x - (bounds.MinX + bounds.MaxX) / 2.0) + Math.Abs(y - (bounds.MinY + bounds.MaxY) / 2.0);
    }

    public static (MatchState State, bool FieldDamage) Resolve(
        MatchState state, bool first, Command? command, Command? opponent)
    {
        var config = new GameConfig
        {
            InitialBounds = new(state.BoundsMin.X, state.BoundsMax.X, state.BoundsMin.Y, state.BoundsMax.Y),
            TurnsPerShrink = (state.TurnNumber + 1) % 5 == 0 ? 1 : int.MaxValue
        };
        var game = new KnightFight.Game.Engine.Game("first", "second", state.Fighter1.Name,
            state.Fighter2.Name, config, restoredBonuses: RestoreBonuses(state));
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

    private static KnightFight.Game.Bonuses.BonusEntity[] RestoreBonuses(MatchState state) =>
        state.Bonuses.Select(bonus => new KnightFight.Game.Bonuses.BonusEntity(
            (EngineBonus)bonus.Type, new(bonus.Position.X, bonus.Position.Y), bonus.HitPoints,
            Guid.TryParse(bonus.Id, out var id) ? id : null)
        {
            HitPoints = bonus.HitPoints,
            IsCollected = bonus.IsCollected
        }).ToArray();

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
        target.IsShieldActive = source.IsShieldActive;
        foreach (var bonus in source.ActiveBonuses)
            if (Enum.TryParse<EngineBonus>(bonus, true, out var parsed))
                target.AddBonus(parsed);
    }

    private static Fighter ConvertFighter(FighterSnapshot source) => new()
    {
        Id = source.Id, Name = source.Name, Position = new(source.Position.X, source.Position.Y),
        Direction = (Direction)source.Direction, MainWeapon = (MainWeapon)source.MainWeapon,
        OffhandItem = (OffhandItem)source.OffhandItem, HitPoints = source.HitPoints,
        MaxHitPoints = source.MaxHitPoints, IsAlive = source.IsAlive,
        IsShieldActive = source.IsShieldActive,
        ActiveBonuses = source.ActiveBonuses.Select(b => b.ToString()).ToArray()
    };
}
