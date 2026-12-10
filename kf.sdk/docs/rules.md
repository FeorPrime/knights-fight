# KnightFight rules

[Download the rules presentation](kf-game-rules.pptx)

## 🏁 Match setup

A duel has two fighters. Four-player free-for-all (4FFA) has four. Each starts near a corner of the 20×20 board with 3 HP, a main weapon and an offhand item. The two duelists have different main weapons and different offhand items. Two bonuses of different types start on the board.

## ⏳ How a turn resolves

Each fighter can queue up to three actions. Each turn consumes the oldest action, or the fighter waits if the queue is empty. SDK commands are Move, Turn Left, Turn Right, Hit Main and Hit Off.

1. Reset shield stances, then apply rotations and activate shields.
2. Resolve movement, collect bonuses and apply any scheduled Storm damage.
3. Resolve offhand utilities, simultaneous main attacks and Ring effects, in that order.
4. Shrink the board when due, apply damage outside it and check for a winner.

## 🧭 Movement

Move advances one square along the fighter’s facing. Horse increases the move to two squares. If a living fighter occupied the second square at the start of movement, Horse tries to land a third square away. Reverse changes the direction of Move. A destination occupied by a living fighter at the start of movement blocks normal movement. When multiple fighters choose the same empty destination, they all stay put.

## ⚔️ Equipment

| Main weapon | Target squares |
|---|---|
| ⚔️ Sword | Front-left, front-center and front-right |
| 🗡️ Spear | One and two squares directly ahead |
| 🏹 Bow | Squares three and four along the cardinal direction toward the closest living opponent |

Each main weapon hit deals 1 HP of damage.

| Offhand | Effect |
|---|---|
| 🛡️ Shield | Blocks frontal main attacks for the current turn |
| 🔨 Hammer | Pushes a fighter or bonus directly ahead two squares farther away |
| 🪝 Grappling Hook | Catches the first fighter or bonus up to five squares directly ahead and pulls it two squares. A pull that would end on the user lands one square behind them |

## 🎁 Bonuses

Land on a bonus to pick it up. Uncollected bonuses can take damage and be destroyed.

| Bonus | Effect |
|---|---|
| ❤️ Heart | Adds 1 current HP and 1 maximum HP for the rest of the match |
| 🐎 Horse | Extends Move to two squares, with the occupied-square jump described above |
| 🔄 Reverse | Makes Move go backward |
| 💍 Ring | Marks adjacent opponents after main attacks and pushes them away one square on each of the next two turns. Pushes adjacent bonuses immediately. Pushes can be diagonal |
| 🔀 TP | Immediately swaps positions with the closest living opponent |
| ⚡ Bolt | Immediately deals 1 damage to the closest living opponent |
| 🌩️ Storm | Deals 1 damage to every living fighter on pickup and again five turns later |

## 🏆 Surviving the board

Every five turns the board shrinks by one square from each edge. Fighters and uncollected bonuses outside the current bounds take 1 damage every turn. One survivor wins. If nobody survives the turn, the match is a draw.

## 🤖 Reading the match from a bot

Use the match state for positions, facing, HP, equipment, bonuses and current bounds. Read the full roster in 4FFA. The match stream provides resolved turns and their events. [Protocol and models](protocol.md)
