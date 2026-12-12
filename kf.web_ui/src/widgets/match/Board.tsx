import { BOARD_SIZE, matchFighters, type AttackedSquare, type BonusState, type MatchState, type Position } from '@/entities/match';
import { cn } from '@/shared/lib/cn';
import type { MovementTrace } from './movementTraces';
import { BonusEffects } from './BonusEffects';
import type { BonusEffect } from './getBonusEffects';

type BoardProps = {
    state: MatchState;
    bloodstains?: readonly Position[];
    traces?: readonly MovementTrace[];
    attackedSquares?: readonly AttackedSquare[];
    bonusEffects?: readonly BonusEffect[];
};

/**
 * The battlefield: a 20x20 grid. The squares outside the current bounds stay
 * visible but dimmed - the shrinking field is the point of the game.
 */
export function Board({ state, attackedSquares = [], bonusEffects = [], traces = [], bloodstains = [] }: BoardProps) {
    const { boundsMin, boundsMax } = state;

    const isInside = (x: number, y: number) =>
        x >= boundsMin.x && x <= boundsMax.x && y >= boundsMin.y && y <= boundsMax.y;

    const tones = ['bg-rose-600', 'bg-sky-600', 'bg-emerald-600', 'bg-amber-600'];
    const fighters = matchFighters(state).map((fighter, slot) => ({ fighter, label: 'ABCD'[slot], tone: tones[slot] }));

    const stainedSquares = new Set(bloodstains.map(({ x, y }) => y * BOARD_SIZE + x));
    const traceBySquare = new Map(traces.map(trace => [trace.y * BOARD_SIZE + trace.x, trace.fighterId]));

    // Every bonus is drawn. A collected or destroyed one stays visible but
    // dimmed - the history of the field is part of the picture.

    return (
        <div className="w-full rounded-lg border border-slate-200 bg-white p-1.5 sm:p-3">
            <div
                className="@container relative grid gap-px"
                style={{ gridTemplateColumns: `repeat(${BOARD_SIZE}, minmax(0, 1fr))` }}
                role="img"
                aria-label={`Battlefield: ${BOARD_SIZE} by ${BOARD_SIZE} squares with fighters, movement traces and bonuses`}
            >
                {Array.from({ length: BOARD_SIZE * BOARD_SIZE }, (_, index) => {
                    const x = index % BOARD_SIZE;
                    const y = Math.floor(index / BOARD_SIZE);
                    const inside = isInside(x, y);
                    const attacks = attackedSquares.filter((position) => position.x === x && position.y === y);
                    const attackers = fighters.filter(({ fighter }) => attacks.some((attack) => attack.attackerId === fighter.id));
                    const attackTone = fighters.length === 2 && attackers.length === 2
                        ? 'bg-[linear-gradient(135deg,var(--color-rose-600)_50%,var(--color-sky-600)_50%)]'
                        : attackers[0]?.tone ?? (attacks.length ? 'bg-red-400' : undefined);

                    const fighter = fighters.find(({ fighter }) => fighter.isAlive && fighter.position.x === x && fighter.position.y === y);
                    const trace = traceBySquare.get(index);
                    const traceTone = fighters.find(({ fighter }) => fighter.id === trace)?.tone;
                    const bonus = state.bonuses.find((entry) => entry.position.x === x && entry.position.y === y);
                    const dimmed = bonus !== undefined && (bonus.isCollected || bonus.isDestroyed);

                    return (
                        <div
                            key={`${x},${y}`}
                            data-cell={`${x},${y}`}
                            data-outside={inside ? 'false' : 'true'}
                            className={cn(
                                'relative aspect-square flex items-center justify-center text-[min(10px,3cqw)] leading-none font-bold',
                                inside ? 'text-slate-700' : 'text-slate-300',
                                attackTone ?? (inside ? 'bg-slate-100' : 'bg-slate-50/60'),
                            )}
                        >
                            {stainedSquares.has(index) && <span aria-hidden="true" data-bloodstain
                                className="pointer-events-none absolute inset-[13%] rounded-[58%_42%_67%_33%] bg-red-950/75" />}
                            {traceTone && <span aria-hidden="true" data-trace={trace}
                                className={cn('pointer-events-none absolute bottom-[8%] left-[8%] size-[27%] rounded-full opacity-65', traceTone)} />}
                            {fighter ? (
                                // A bonus under the fighter stays on the board: the glyph
                                // is drawn on top of the token, so stepping onto it does
                                // not make it disappear - and it is still seen.
                                <span className="relative inline-flex items-center justify-center">
                                    <span
                                        data-token={fighter.fighter.id}
                                        data-direction={fighter.fighter.direction}
                                        className={cn(
                                            'relative inline-flex size-[min(16px,4.5cqw)] items-center justify-center rounded-full text-[min(9px,2.45cqw)] font-bold text-white',
                                            fighter.tone,
                                        )}
                                    >
                                        {fighter.label}
                                        <span aria-hidden="true">{directionArrow(fighter.fighter.direction)}</span>
                                    </span>
                                    {bonus && (
                                        // The glyph sits on the corner of the token and
                                        // paints over it - a glyph behind an opaque
                                        // token is a glyph nobody ever sees.
                                        <span
                                            title={bonus.type}
                                            data-bonus={bonus.type}
                                            data-dimmed={dimmed ? 'true' : 'false'}
                                            className={cn(
                                                'absolute -right-0.5 -top-0.5 z-10 rounded-full bg-white/90 px-px text-[min(10px,2.75cqw)] leading-none',
                                                dimmed && 'opacity-40',
                                            )}
                                        >
                                            {bonusGlyph(bonus)}
                                        </span>
                                    )}
                                </span>
                            ) : bonus ? (
                                <span
                                    title={bonus.type}
                                    data-bonus={bonus.type}
                                    data-dimmed={dimmed ? 'true' : 'false'}
                                    className={cn('relative', dimmed && 'opacity-40')}
                                >
                                    {bonusGlyph(bonus)}
                                </span>
                            ) : null}
                        </div>
                    );
                })}
                <BonusEffects key={state.turnNumber} effects={bonusEffects} />
            </div>
        </div>
    );
}

/**
 * The direction the fighter is facing, as an arrow. The engine's directions are
 * `North | South | East | West`.
 */
function directionArrow(direction: string): string {
    switch (direction) {
        case 'North':
            return '↑';
        case 'South':
            return '↓';
        case 'East':
            return '→';
        case 'West':
            return '←';
        default:
            return '•';
    }
}

function bonusGlyph(bonus: BonusState): string {
    switch (bonus.type) {
        case 'Heart':
            return '♥';
        case 'Horse':
            return '♞';
        case 'Ring':
            return '○';
        case 'Reverse':
            return '↺';
        case 'Tp':
            return '⇄';
        case 'Bolt':
            return '⚡';
        case 'Storm':
            return '☁';
        default:
            return '•';
    }
}
