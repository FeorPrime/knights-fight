using KnightFight.Game.Actions;
using KnightFight.Game.Bonuses;
using KnightFight.Game.Common;
using KnightFight.Game.Entities;
using KnightFight.Game.Weapons;

namespace KnightFight.Game.Engine;

/// <summary>
/// Core implementation of a KnightFight game match.
/// </summary>
public sealed class Game : IGame
{
    private const int RingPushDurationTurns = 2;
    private const int StormDelayTurns = 5;
    private readonly object _syncRoot = new();
    private readonly GameConfig _config;
    private readonly IRandomProvider _random;
    private readonly TimeProvider _time;
    private readonly List<BonusEntity> _bonuses = [];
    private readonly Dictionary<(Fighter User, Fighter Opponent), int> _ringTriggerTurns = [];
    private readonly Queue<int> _stormFollowUpTurns = new();
    private readonly Dictionary<string, DateTime> _rematchAt = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Fighter, int> _eliminatedOnTurn = [];
    private string? _winnerId;

    public Guid Id { get; }

    /// <inheritdoc />
    public DateTime StartedAt { get; }

    /// <inheritdoc />
    public DateTime? FinishedAt { get; private set; }

    public DateTime? RematchEligibleAt(string challengerId)
    {
        lock (_syncRoot)
        {
            return _rematchAt.TryGetValue(challengerId, out var eligibleAt) ? eligibleAt : null;
        }
    }

    public int TurnNumber { get; private set; }
    public GameStatus Status { get; private set; }
    public GameWinner Winner { get; private set; }
    public BoardBounds Bounds { get; private set; }

    public Fighter Fighter1 => Fighters[0];
    public Fighter Fighter2 => Fighters[1];
    public IReadOnlyList<Fighter> Fighters { get; }
    public IReadOnlyList<BonusEntity> Bonuses
    {
        get
        {
            lock (_syncRoot)
            {
                return _bonuses.ToArray();
            }
        }
    }

    public Game(
        string fighter1Id,
        string fighter2Id,
        string? fighter1Name = null,
        string? fighter2Name = null,
        GameConfig? config = null,
        IRandomProvider? randomProvider = null,
        Guid? gameId = null,
        TimeProvider? timeProvider = null,
        IReadOnlyList<BonusEntity>? restoredBonuses = null)
        : this([new(fighter1Id, fighter1Name), new(fighter2Id, fighter2Name)],
            config, randomProvider, gameId, timeProvider, restoredBonuses)
    {
    }

    public Game(
        IReadOnlyList<FighterEntry> roster,
        GameConfig? config = null,
        IRandomProvider? randomProvider = null,
        Guid? gameId = null,
        TimeProvider? timeProvider = null,
        IReadOnlyList<BonusEntity>? restoredBonuses = null)
    {
        if (roster.Count is not (2 or 4) || roster.Any(entry => string.IsNullOrWhiteSpace(entry.Id)) ||
            roster.Select(entry => entry.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != roster.Count)
            throw new ArgumentException("A match requires two or four distinct fighter IDs.", nameof(roster));
        _config = config ?? GameConfig.Default;
        _random = randomProvider ?? new DefaultRandomProvider();
        _time = timeProvider ?? TimeProvider.System;
        Id = gameId ?? Guid.NewGuid();
        StartedAt = _time.GetUtcNow().UtcDateTime;

        Bounds = _config.InitialBounds;
        TurnNumber = 0;
        Status = GameStatus.InProgress;
        Winner = GameWinner.None;

        var f1Main = _random.NextMainWeapon();
        var f1Off = _random.NextOffhandItem();
        var f2Main = DrawDifferent(f1Main);
        var f2Off = DrawDifferent(f1Off);

        if (roster.Count == 4 && (Bounds.Width < 4 || Bounds.Height < 4))
            throw new ArgumentException("Four fighters require an initial board at least 4×4.", nameof(config));

        Fighters = Array.AsReadOnly(roster.Select((entry, index) =>
        {
            var (position, direction) = roster.Count == 2
                ? index == 0 ? (_config.Fighter1StartPosition, _config.Fighter1StartDirection)
                    : (_config.Fighter2StartPosition, _config.Fighter2StartDirection)
                : index switch
                {
                    0 => (new Position(Bounds.MinX + 1, Bounds.MinY + 1), Direction.East),
                    1 => (new Position(Bounds.MaxX - 1, Bounds.MinY + 1), Direction.South),
                    2 => (new Position(Bounds.MaxX - 1, Bounds.MaxY - 1), Direction.West),
                    _ => (new Position(Bounds.MinX + 1, Bounds.MaxY - 1), Direction.North)
                };
            return new Fighter(entry.Id, entry.Name ?? entry.Id, position, direction,
                index == 0 ? f1Main : index == 1 ? f2Main : _random.NextMainWeapon(),
                index == 0 ? f1Off : index == 1 ? f2Off : _random.NextOffhandItem(), _config.InitialFighterHp);
        }).ToArray());

        if (restoredBonuses is not null)
        {
            _bonuses.AddRange(restoredBonuses);
            return;
        }

        var bonus1Type = _random.NextBonusType();
        var bonus2Type = DrawDifferent(bonus1Type);
        _bonuses.Add(new BonusEntity(bonus1Type, _config.Bonus1Position, _config.InitialBonusHp));
        _bonuses.Add(new BonusEntity(bonus2Type, _config.Bonus2Position, _config.InitialBonusHp));
    }

    private T DrawDifferent<T>(T first) where T : struct, Enum
    {
        var candidates = Enum.GetValues<T>().Where(value => !value.Equals(first)).ToArray();
        return candidates[_random.NextInt(0, candidates.Length)];
    }

    public bool HasChallenger(string challengerId) => GetFighter(challengerId) is not null;

    public Fighter? GetFighter(string challengerId) => Fighters.FirstOrDefault(fighter =>
        string.Equals(fighter.Id, challengerId, StringComparison.OrdinalIgnoreCase));

    public bool EnqueueAction(string challengerId, GameAction action)
    {
        lock (_syncRoot)
        {
            if (Status == GameStatus.Finished) return false;
            var fighter = GetFighter(challengerId);
            return fighter is { IsAlive: true } && fighter.EnqueueAction(action);
        }
    }

    public IReadOnlyList<GameAction> GetBufferedActions(string challengerId)
    {
        lock (_syncRoot)
        {
            var fighter = GetFighter(challengerId);
            return fighter?.PeekBufferedActions() ?? Array.Empty<GameAction>();
        }
    }

    public void ClearBufferedActions(string challengerId)
    {
        lock (_syncRoot)
        {
            GetFighter(challengerId)?.ClearBufferedActions();
        }
    }

    public TurnResult CalculateTurn()
    {
        lock (_syncRoot)
        {
            if (Status == GameStatus.Finished)
            {
                return new TurnResult(
                    TurnNumber,
                    Fighters.Select(_ => GameAction.Wait).ToArray(),
                    Bounds,
                    Bounds,
                    false,
                    [new GameEvent("GameAlreadyFinished", "Game has already concluded.", null, null, null)],
                    CreateSnapshot()
                );
            }

            TurnNumber++;
            var events = new List<GameEvent>();
            var boundsBefore = Bounds;

            var actions = Fighters.Select(fighter =>
            {
                fighter.ResetTurnStance();
                var action = fighter.IsAlive ? fighter.DequeueAction() : GameAction.Wait;
                if (fighter.IsAlive)
                    events.Add(new GameEvent("ActionPopped", $"{fighter.Name} performed {action}", fighter.Id));
                return action;
            }).ToArray();
            foreach (var (fighter, action) in Fighters.Zip(actions))
                ApplyRotationsAndStances(fighter, action, events);

            ResolveMovement(actions, events);
            foreach (var fighter in Fighters)
                CheckFighterBonusPickup(fighter, events);
            while (_stormFollowUpTurns.TryPeek(out var dueTurn) && dueTurn == TurnNumber)
            {
                _stormFollowUpTurns.Dequeue();
                ApplyStorm(events);
            }
            foreach (var (fighter, action) in Fighters.Zip(actions))
                ApplyOffhandUtilities(fighter, action, events);
            ResolveMainWeaponAttacks(actions, events);
            foreach (var fighter in Fighters)
                ApplyRingBonus(fighter, events);

            // Step 9: Map Shrinking
            bool didShrink = false;
            if (TurnNumber % _config.TurnsPerShrink == 0)
            {
                Bounds = Bounds.Shrink(_config.ShrinkAmount);
                didShrink = true;
                events.Add(new GameEvent("BoardShrunk", $"Field shrunk to {Bounds}", null, null, null));
            }

            // Step 10: Out-of-Bounds Damage
            ApplyOutOfBoundsDamage(events);

            // Step 11: Update Win/Loss Status
            UpdateGameStatus(events);

            var snapshot = CreateSnapshot();
            return new TurnResult(
                TurnNumber,
                actions,
                boundsBefore,
                Bounds,
                didShrink,
                events,
                snapshot
            );
        }
    }

    private static void ApplyRotationsAndStances(Fighter fighter, GameAction action, List<GameEvent> events)
    {
        if (!fighter.IsAlive) return;

        switch (action)
        {
            case GameAction.TurnLeft:
                fighter.Direction = fighter.Direction.TurnLeft();
                events.Add(new GameEvent("TurnedLeft", $"{fighter.Name} turned left, now facing {fighter.Direction}", fighter.Id));
                break;
            case GameAction.TurnRight:
                fighter.Direction = fighter.Direction.TurnRight();
                events.Add(new GameEvent("TurnedRight", $"{fighter.Name} turned right, now facing {fighter.Direction}", fighter.Id));
                break;
            case GameAction.HitOffhand when fighter.OffhandItem == OffhandItem.Shield:
                fighter.IsShieldActive = true;
                events.Add(new GameEvent("ShieldRaised", $"{fighter.Name} raised shield", fighter.Id));
                break;
        }
    }

    private void ResolveMovement(IReadOnlyList<GameAction> actions, List<GameEvent> events)
    {
        var occupied = Fighters.Where(fighter => fighter.IsAlive).Select(fighter => fighter.Position).ToHashSet();
        var intents = new List<(Fighter Fighter, Position Destination, int Steps)>();
        foreach (var (fighter, action) in Fighters.Zip(actions))
        {
            if (!fighter.IsAlive || action != GameAction.Move) continue;
            int steps = fighter.HasBonus(BonusType.Horse) ? 2 : 1;
            var direction = fighter.HasBonus(BonusType.Reverse) ? fighter.Direction.Opposite() : fighter.Direction;
            var destination = fighter.Position.Move(direction, steps);
            if (steps == 2 && occupied.Contains(destination))
                destination = fighter.Position.Move(direction, ++steps);
            if (occupied.Contains(destination)) continue;
            intents.Add((fighter, destination, steps));
        }

        var contested = intents.GroupBy(intent => intent.Destination).Where(group => group.Count() > 1)
            .Select(group => group.Key).ToHashSet();
        foreach (var (fighter, destination, steps) in intents)
        {
            if (contested.Contains(destination)) continue;
            fighter.Position = destination;
            events.Add(new GameEvent("Moved", $"{fighter.Name} moved to {destination}", fighter.Id, destination, steps));
        }
    }

    private IEnumerable<Fighter> Opponents(Fighter fighter) => Fighters.Where(other => other != fighter);

    private bool CanDisplaceTo(Fighter fighter, Position destination) => Fighters.Count == 2 ||
        !Opponents(fighter).Any(other => other.IsAlive && other.Position == destination);

    private void CheckFighterBonusPickup(Fighter fighter, List<GameEvent> events)
    {
        if (!fighter.IsAlive) return;

        foreach (var bonus in _bonuses.Where(b => b.IsPresentOnField))
        {
            if (bonus.Position == fighter.Position)
            {
                bonus.IsCollected = true;
                events.Add(new GameEvent("BonusCollected", $"{fighter.Name} picked up {bonus.Type}", fighter.Id, bonus.Position));

                switch (bonus.Type)
                {
                    case BonusType.Heart:
                        const int heartHp = 1;
                        fighter.AddBonus(BonusType.Heart);
                        fighter.MaxHitPoints += heartHp;
                        fighter.HitPoints += heartHp;
                        events.Add(new GameEvent("BonusHeartApplied", $"{fighter.Name} gained {heartHp} HP, now at {fighter.HitPoints}", fighter.Id, null, heartHp));
                        break;
                    case BonusType.Horse:
                        fighter.AddBonus(BonusType.Horse);
                        events.Add(new GameEvent("BonusHorseApplied", $"{fighter.Name} gained Horse bonus (moves 2 squares)", fighter.Id));
                        break;
                    case BonusType.Reverse:
                        fighter.AddBonus(BonusType.Reverse);
                        events.Add(new GameEvent("BonusReverseApplied", $"{fighter.Name} gained Reverse bonus (moves backwards)", fighter.Id));
                        break;
                    case BonusType.Ring:
                        fighter.AddBonus(BonusType.Ring);
                        events.Add(new GameEvent("BonusRingApplied", $"{fighter.Name} gained Ring bonus (repels adjacent entities)", fighter.Id));
                        break;
                    case BonusType.Tp:
                        if (BonusOpponent(fighter) is { } swap)
                        {
                            (fighter.Position, swap.Position) = (swap.Position, fighter.Position);
                            events.Add(new GameEvent("BonusTpApplied", $"{fighter.Name} swapped positions with {swap.Name}", fighter.Id));
                        }
                        break;
                    case BonusType.Bolt:
                        if (BonusOpponent(fighter) is { } target)
                        {
                            target.TakeDamage(1);
                            events.Add(new GameEvent("BonusBoltApplied", $"{target.Name} struck by bolt for 1 damage, HP={target.HitPoints}", target.Id, null, 1));
                        }
                        break;
                    case BonusType.Storm:
                        ApplyStorm(events);
                        _stormFollowUpTurns.Enqueue(TurnNumber + StormDelayTurns);
                        break;
                }
            }
        }
    }

    private void ApplyStorm(List<GameEvent> events)
    {
        foreach (var fighter in Fighters.Where(fighter => fighter.IsAlive))
            fighter.TakeDamage(1);

        var description = Fighters.Count == 2
            ? $"Storm hit both fighters for 1 damage. {Fighter1.Name} HP={Fighter1.HitPoints}, {Fighter2.Name} HP={Fighter2.HitPoints}"
            : "Storm hit all living fighters for 1 damage.";
        events.Add(new GameEvent("BonusStormApplied", description, null, null, 1));
    }

    private Fighter? BonusOpponent(Fighter fighter) => Opponents(fighter)
        .Where(other => Fighters.Count == 2 || other.IsAlive)
        .OrderBy(other => fighter.Position.ChebyshevDistance(other.Position)).FirstOrDefault();

    private void ApplyOffhandUtilities(Fighter user, GameAction action, List<GameEvent> events)
    {
        if (!user.IsAlive || action != GameAction.HitOffhand) return;

        switch (user.OffhandItem)
        {
            case OffhandItem.Hammer:
            {
                var targetPos = user.Position.Move(user.Direction, 1);
                if (Opponents(user).FirstOrDefault(other => other.IsAlive && other.Position == targetPos) is { } opponent &&
                    CanDisplaceTo(opponent, opponent.Position.Move(user.Direction, 2)))
                {
                    opponent.Position = opponent.Position.Move(user.Direction, 2);
                    events.Add(new GameEvent("HammerPushedFighter", $"{user.Name} pushed {opponent.Name} 2 squares to {opponent.Position}", user.Id, opponent.Position, 2));
                }

                foreach (var bonus in _bonuses.Where(b => b.IsPresentOnField && b.Position == targetPos))
                {
                    bonus.Position = bonus.Position.Move(user.Direction, 2);
                    events.Add(new GameEvent("HammerPushedBonus", $"{user.Name} hammered bonus to {bonus.Position}", user.Id, bonus.Position, 2));
                }
                break;
            }

            case OffhandItem.GrapplingHook:
            {
                bool hit = false;
                for (int d = 1; d <= 5; d++)
                {
                    var targetPos = user.Position.Move(user.Direction, d);
                    var landing = user.Position.Move(user.Direction, d == 2 ? -1 : d - 2);
                    if (Opponents(user).FirstOrDefault(other => other.IsAlive && other.Position == targetPos) is { } opponent)
                    {
                        var distancePulled = 0;
                        if (CanDisplaceTo(opponent, landing))
                        {
                            distancePulled = opponent.Position.ChebyshevDistance(landing);
                            opponent.Position = landing;
                        }
                        events.Add(new GameEvent("GrappledFighter", $"{user.Name} hooked {opponent.Name} to {opponent.Position}", user.Id, opponent.Position, distancePulled));
                        hit = true;
                        break;
                    }

                    var bonus = _bonuses.FirstOrDefault(b => b.IsPresentOnField && b.Position == targetPos);
                    if (bonus != null)
                    {
                        bonus.Position = landing;
                        events.Add(new GameEvent("GrappledBonus", $"{user.Name} hooked bonus to {bonus.Position}", user.Id, bonus.Position, targetPos.ChebyshevDistance(landing)));
                        hit = true;
                        break;
                    }
                }

                if (!hit)
                {
                    events.Add(new GameEvent("GrappleMissed", $"{user.Name} used grappling hook but caught nothing", user.Id));
                }
                break;
            }
        }
    }

    private Direction MainWeaponDirection(Fighter attacker)
    {
        if (attacker.MainWeapon != MainWeapon.Bow) return attacker.Direction;

        var target = Opponents(attacker).Where(other => other.IsAlive)
            .MinBy(other => attacker.Position.ChebyshevDistance(other.Position));
        if (target is null) return attacker.Direction;

        var dx = target.Position.X - attacker.Position.X;
        var dy = target.Position.Y - attacker.Position.Y;
        return Math.Abs(dx) >= Math.Abs(dy)
            ? (dx >= 0 ? Direction.East : Direction.West)
            : (dy >= 0 ? Direction.South : Direction.North);
    }

    private void ResolveMainWeaponAttacks(IReadOnlyList<GameAction> actions, List<GameEvent> events)
    {
        var fighterDamage = new Dictionary<Fighter, int>();
        var bonusDamage = new Dictionary<BonusEntity, int>();
        foreach (var (attacker, action) in Fighters.Zip(actions))
        {
            if (!attacker.IsAlive || action != GameAction.HitMain) continue;
            events.Add(new GameEvent("MainWeaponAttacked", $"{attacker.Name} attacked with {attacker.MainWeapon}", attacker.Id));
            foreach (var position in attacker.MainWeapon.GetTargetPositions(attacker.Position, MainWeaponDirection(attacker)))
            {
                events.Add(new GameEvent("SquareAttacked", "Square targeted by a main weapon", attacker.Id, position));
                foreach (var defender in Opponents(attacker).Where(other => other.IsAlive && other.Position == position))
                {
                    if (IsBlockedByShield(attacker.Position, defender))
                        events.Add(new GameEvent("AttackBlocked", $"{defender.Name} blocked attack from {attacker.Name} with shield", defender.Id));
                    else
                    {
                        fighterDamage[defender] = fighterDamage.GetValueOrDefault(defender) + 1;
                        events.Add(new GameEvent("FighterDamaged", $"{defender.Name} took 1 damage from {attacker.Name}", defender.Id, position, 1));
                    }
                }
                foreach (var bonus in _bonuses.Where(bonus => bonus.IsPresentOnField && bonus.Position == position))
                {
                    bonusDamage[bonus] = bonusDamage.GetValueOrDefault(bonus) + 1;
                    events.Add(new GameEvent("BonusDamaged", $"Bonus {bonus.Type} at {position} was hit and took 1 damage", null, position, 1));
                }
            }
        }

        foreach (var (fighter, damage) in fighterDamage) fighter.TakeDamage(damage);
        foreach (var (bonus, damage) in bonusDamage) bonus.TakeDamage(damage);
    }

    private static bool IsBlockedByShield(Position attackerPos, Fighter defender)
    {
        if (!defender.IsShieldActive) return false;

        // Frontal defense: check if attacker position is in front of the defender
        var (fDx, fDy) = defender.Direction.ToDelta();
        int dx = attackerPos.X - defender.Position.X;
        int dy = attackerPos.Y - defender.Position.Y;

        return (dx * fDx + dy * fDy) > 0;
    }

    private void ApplyRingBonus(Fighter user, List<GameEvent> events)
    {
        if (!user.IsAlive || !user.HasBonus(BonusType.Ring)) return;

        foreach (var opponent in Opponents(user).Where(other => other.IsAlive))
        {
            var pair = (user, opponent);
            if (!_ringTriggerTurns.TryGetValue(pair, out var triggerTurn))
            {
                if (user.Position.ChebyshevDistance(opponent.Position) == 1)
                    _ringTriggerTurns.Add(pair, TurnNumber);
                continue;
            }

            if (TurnNumber - triggerTurn >= RingPushDurationTurns)
                _ringTriggerTurns.Remove(pair);

            int dx = Math.Sign(opponent.Position.X - user.Position.X);
            int dy = Math.Sign(opponent.Position.Y - user.Position.Y);
            if (dx == 0 && dy == 0) dx = 1;

            var destination = opponent.Position.Offset(dx, dy);
            if (!CanDisplaceTo(opponent, destination)) continue;
            opponent.Position = destination;
            events.Add(new GameEvent("RingPushedFighter", $"{user.Name}'s ring pushed {opponent.Name} to {opponent.Position}", user.Id, opponent.Position));
        }

        foreach (var bonus in _bonuses.Where(b => b.IsPresentOnField && user.Position.ChebyshevDistance(b.Position) == 1))
        {
            int dx = Math.Sign(bonus.Position.X - user.Position.X);
            int dy = Math.Sign(bonus.Position.Y - user.Position.Y);
            if (dx == 0 && dy == 0) dx = 1;

            bonus.Position = bonus.Position.Offset(dx, dy);
            events.Add(new GameEvent("RingPushedBonus", $"{user.Name}'s ring pushed bonus to {bonus.Position}", user.Id, bonus.Position));
        }
    }

    private void ApplyOutOfBoundsDamage(List<GameEvent> events)
    {
        foreach (var fighter in Fighters.Where(fighter => fighter.IsAlive && !Bounds.Contains(fighter.Position)))
        {
            fighter.TakeDamage(_config.OutOfBoundsDamagePerTurn);
            events.Add(new GameEvent("OutOfBoundsDamage", $"{fighter.Name} is outside map at {fighter.Position} and took {_config.OutOfBoundsDamagePerTurn} damage, HP={fighter.HitPoints}", fighter.Id, fighter.Position, _config.OutOfBoundsDamagePerTurn));
        }

        foreach (var bonus in _bonuses.Where(b => b.IsPresentOnField))
        {
            if (!Bounds.Contains(bonus.Position))
            {
                bonus.TakeDamage(_config.OutOfBoundsDamagePerTurn);
                events.Add(new GameEvent("BonusOutOfBoundsDamage", $"Bonus {bonus.Type} outside map at {bonus.Position} took {_config.OutOfBoundsDamagePerTurn} damage (HP={bonus.HitPoints})", null, bonus.Position, _config.OutOfBoundsDamagePerTurn));
            }
        }
    }

    private void UpdateGameStatus(List<GameEvent> events)
    {
        foreach (var fighter in Fighters.Where(fighter => !fighter.IsAlive))
            if (_eliminatedOnTurn.TryAdd(fighter, TurnNumber)) fighter.ClearBufferedActions();

        var survivors = Fighters.Where(fighter => fighter.IsAlive).ToArray();
        if (survivors.Length > 1) return;

        Status = GameStatus.Finished;
        var winner = survivors.SingleOrDefault();
        _winnerId = winner?.Id;
        Winner = winner is null ? GameWinner.Draw : Fighters.ToList().IndexOf(winner) switch
        {
            0 => GameWinner.Fighter1,
            1 => GameWinner.Fighter2,
            2 => GameWinner.Fighter3,
            _ => GameWinner.Fighter4
        };
        var drawMessage = Fighters.Count == 2 ? "Both fighters died. The match is a draw." : "No fighters survived. The match is a draw.";
        events.Add(new GameEvent("GameEnded", winner is null ? drawMessage : $"{winner.Name} won the match!", _winnerId));

        var finishedAt = _time.GetUtcNow().UtcDateTime;
        FinishedAt = finishedAt;
        foreach (var fighter in Fighters)
            _rematchAt.Add(fighter.Id, finishedAt.AddSeconds(Random.Shared.Next(10, 21)));
    }

    public GameSnapshot CreateSnapshot()
    {
        lock (_syncRoot)
        {
            var fighterSnapshots = Fighters.Select(fighter => new FighterSnapshot(
                fighter.Id, fighter.Name, fighter.Position, fighter.Direction, fighter.HitPoints,
                fighter.MaxHitPoints, fighter.MainWeapon, fighter.OffhandItem, fighter.ActiveBonuses,
                fighter.IsShieldActive, fighter.IsAlive, fighter.BufferedMovesCount)).ToArray();
            var placements = Fighters.Where(fighter => Status == GameStatus.Finished || _eliminatedOnTurn.ContainsKey(fighter))
                .Select(fighter =>
                {
                    int? eliminatedOn = _eliminatedOnTurn.TryGetValue(fighter, out var turn) ? turn : null;
                    int place = eliminatedOn is null ? 1 : 1 + Fighters.Count(other =>
                        !_eliminatedOnTurn.TryGetValue(other, out var otherTurn) || otherTurn > eliminatedOn.Value);
                    return new FighterPlacement(fighter.Id, place, eliminatedOn);
                }).ToArray();

            var bonusSnapshots = _bonuses.Select(b => new BonusSnapshot(
                b.Id,
                b.Type,
                b.Position,
                b.HitPoints,
                b.IsCollected,
                b.IsDestroyed
            )).ToArray();

            return new GameSnapshot(
                Id,
                TurnNumber,
                Status,
                Winner,
                Bounds,
                fighterSnapshots,
                bonusSnapshots,
                placements,
                _winnerId
            );
        }
    }
}
