# KnightFight rules

Two fighters start with 3 HP at opposite corners of a 20×20 battlefield. Each receives one main weapon and one offhand item. The fighters' main weapons differ, their offhand items differ, and the two battlefield bonuses are different types.

## Turn order

Each fighter can queue up to three actions. On a turn, each executes the oldest queued action or waits if the queue is empty. The engine resets shields, applies rotations and shield stances, resolves movement, collects bonuses, applies offhand utilities, resolves main attacks simultaneously, and applies Ring. Finally it shrinks the field when due, deals outside-field damage, and checks the result.

## Movement

Move advances one square in the direction the fighter is facing. Horse doubles the distance; Reverse flips the direction of Move, not attacks. Each living fighter blocks every square they occupy at the start of movement, even if they are leaving it. A blocked Horse move does not advance partway. If both fighters aim for the same empty destination, neither moves. For example, fighters at (5, 5) and (7, 5) facing each other both stay put if they both Move.

Hammer pushes an adjacent target straight ahead two squares. Grappling Hook pulls the first target up to three squares directly ahead one square closer, stopping short of the user. These abilities can move fighters or bonuses. TP is a deliberate swap and is not subject to normal movement blocking.

## Combat and equipment

| Main weapon | Target squares |
|---|---|
| Sword | Front-left, front-center, and front-right |
| Spear | One and two squares straight ahead |
| Bow | Three, four, and five squares straight ahead |

A main weapon hit deals 1 HP of damage. Activate Shield with the offhand action to block incoming frontal main attacks that turn. Hammer and Grappling Hook reposition targets rather than damaging them.

## Bonuses

Land on a bonus to collect it. Uncollected bonuses can be destroyed by damage.

| Bonus | Effect |
|---|---|
| Heart | Adds 1 current HP and 1 maximum HP for the rest of the match. At 2/3 HP, you go to 3/4 HP. |
| Horse | Move advances two squares instead of one. |
| Reverse | Move goes backward instead of forward. |
| Ring | Pushes adjacent fighters and bonuses one square away after main attacks, including diagonals. |
| TP | Immediately swaps your position with the opponent. |
| Bolt | Immediately deals 1 damage to the opponent. |
| Storm | Immediately deals 1 damage to both fighters. |

The field shrinks by one tile per edge every five turns. Fighters and exposed bonuses outside the current bounds take 1 damage per turn. If only one fighter survives the turn, that fighter wins. If both die in the same turn, the match is a draw.

## Stats and replay

The points leaderboard awards three points for a win and one for a draw. The default Elo ladder is separate. Date filters use the UTC match start date, from the inclusive start through the exclusive end. Today's statistics are partial. Period results are based on completed recorded matches; lifetime counters can include older matches without history.

Item appearances count equipped weapons and offhand items, or collected bonuses, once per fighter per match. They do not count attack commands. Win rate is wins divided by appearances, with draws included in the denominator. A rate without appearances is unavailable.

Replay displays recorded turns, so older matches keep the rules and outcomes they were played with.
