# KnightFight rules

Two fighters start with 3 HP at opposite corners of a 20×20 battlefield. Each receives one main weapon and one offhand item. The fighters' main weapons differ, their offhand items differ, and the two battlefield bonuses are different types.

## Turn order

Each fighter can queue up to three actions. On a turn, each executes the oldest queued action or waits if the queue is empty. The engine resets shields, applies rotations and shield stances, resolves movement, collects bonuses, applies offhand utilities, resolves main attacks simultaneously, and applies Ring. Finally it shrinks the field when due, deals outside-field damage, and checks the result.

## Movement

Move advances one square in the direction the fighter is facing. Reverse flips the direction of Move only. Horse jumps two squares. If a living fighter occupies the second square at the start of movement, Horse lands one square farther in the direction of travel. A landing square occupied by a living fighter at the start of movement blocks the move. If multiple fighters aim for the same empty destination, they all stay put.

Hammer pushes an adjacent target straight ahead two squares. Grappling Hook catches the first target up to five squares directly ahead. It pulls fighters and bonuses two squares. If the pull would end on the user, the target lands one square behind them. These abilities can move fighters or bonuses. TP is a deliberate swap and is not subject to normal movement blocking.

## Combat and equipment

| Main weapon | Target squares |
|---|---|
| Sword | Front-left, front-center, and front-right |
| Spear | One and two squares straight ahead |
| Bow | Skips two squares and hits squares three and four in the cardinal direction of the closest living opponent |

A main weapon hit deals 1 HP of damage. Activate Shield with the offhand action to block incoming frontal main attacks that turn. Hammer and Grappling Hook reposition targets rather than damaging them.

## Bonuses

Land on a bonus to collect it. Uncollected bonuses can be destroyed by damage.

| Bonus | Effect |
|---|---|
| Heart | Adds 1 current HP and 1 maximum HP for the rest of the match. At 2/3 HP, you go to 3/4 HP. |
| Horse | Move jumps two squares and lands one square farther if the second square is occupied by a living fighter. |
| Reverse | Move goes backward instead of forward. |
| Ring | When an opponent is adjacent after main attacks, the ring marks them for two pushes. At the end of each of the next two turns, it pushes them one square away from the holder, even if they are no longer adjacent. The ring pushes adjacent bonuses one square immediately. Pushes can be diagonal. |
| TP | Immediately swaps your position with the opponent. |
| Bolt | Immediately deals 1 damage to the opponent. |
| Storm | Deals 1 damage to each living fighter on pickup and again five turns later. |

The field shrinks by one tile per edge every five turns. Fighters and exposed bonuses outside the current bounds take 1 damage per turn. If only one fighter survives the turn, that fighter wins. If both die in the same turn, the match is a draw.

## Stats and replay

The points leaderboard awards three points for a win and one for a draw. The default Elo ladder is separate. Date filters use the UTC match start date, from the inclusive start through the exclusive end. Today's statistics are partial. Period results are based on completed recorded matches; lifetime counters can include older matches without history.

Item appearances count equipped weapons and offhand items, or collected bonuses, once per fighter per match. They do not count attack commands. Win rate is wins divided by appearances, with draws included in the denominator. A rate without appearances is unavailable.

Replay displays recorded turns, so older matches keep the rules and outcomes they were played with.
