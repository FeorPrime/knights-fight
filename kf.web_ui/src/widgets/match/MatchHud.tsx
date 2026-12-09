import { matchFighters, type FighterState, type MatchState } from '@/entities/match';
import { cn } from '@/shared/lib/cn';

type MatchHudProps = {
    state: MatchState;
};

export function MatchHud({ state }: MatchHudProps) {
    return (
        <div className="grid gap-4 sm:grid-cols-2">
            {matchFighters(state).map((fighter, slot) => <FighterCard key={fighter.id} fighter={fighter} slot={slot}
                place={state.placements?.find(placement => placement.fighterId === fighter.id)?.place} />)}
        </div>
    );
}

function FighterCard({ fighter, slot, place }: { fighter: FighterState; slot: number; place?: number }) {
    const percent = fighter.maxHitPoints > 0
        ? Math.round((fighter.hitPoints / fighter.maxHitPoints) * 100)
        : 0;

    return (
        <section
            data-fighter={fighter.id}
            data-defeated={fighter.isAlive ? 'false' : 'true'}
            className={cn(
                'rounded-xl border border-slate-200 bg-white p-4 shadow-sm',
                // No background colour of its own: `bg-white` of the card wins over
                // a `bg-slate-50` in the same class list, so the defeated state is
                // told by the border, the opacity and the label.
                !fighter.isAlive && 'border-slate-300 opacity-70',
            )}
        >
            <div className="flex items-baseline justify-between gap-2">
                <h2 className="text-sm font-semibold text-slate-900 wrap-anywhere">{fighter.name}{place !== undefined ? ` · #${place}` : ''}</h2>
                <span className="shrink-0 text-xs tabular-nums text-slate-500">
                    {fighter.hitPoints}/{fighter.maxHitPoints}
                </span>
            </div>

            {!fighter.isAlive && (
                <p className="mt-1 text-xs font-medium uppercase tracking-wide text-slate-500">
                    Defeated
                </p>
            )}

            <div className="mt-2 h-2 w-full overflow-hidden rounded-full bg-slate-100">
                <div
                    className={cn('h-full', ['bg-rose-500', 'bg-sky-500', 'bg-emerald-500', 'bg-amber-500'][slot])}
                    style={{ width: `${percent}%` }}
                />
            </div>

            <p className="mt-2 text-xs text-slate-500">
                {fighter.mainWeapon} · {fighter.offhandItem} · facing {fighter.direction}
                {fighter.isShieldActive ? ' · shield up' : ''}
            </p>

            {fighter.activeBonuses.length > 0 && (
                <p className="mt-1 text-xs text-emerald-600">
                    {fighter.activeBonuses.join(', ')}
                </p>
            )}
        </section>
    );
}
