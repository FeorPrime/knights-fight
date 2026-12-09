import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import type { Period } from '@/shared/lib/statsPeriod';
import { StatsPeriod } from '@/shared/ui/StatsPeriod';
import { RatingHistoryWidget } from '@/widgets/rating-history';
import { ErrorBoundary } from 'react-error-boundary';
import { rankedChallengerApi } from '@/entities/ranked-challenger';
import { LeaderboardTable } from './LeaderboardTable';
import { LeaderboardSkeleton } from './LeaderboardSkeleton';

const QUERY_KEY = ['leaderboard'] as const;
const REFRESH_INTERVAL = 5_000;

export function LeaderboardWidget() {
    return (
        <ErrorBoundary fallback={<LeaderboardError />}>
            <LeaderboardWidgetInner />
        </ErrorBoundary>
    );
}

function LeaderboardWidgetInner() {
    const [sort, setSort] = useState<'rating' | 'points'>('rating');
    const [ladder, setLadder] = useState('ranked');
    const [search, setSearch] = useState('');
    const [query, setQuery] = useState('');
    const [period, setPeriod] = useState<Period>('all');
    useEffect(() => {
        const timer = window.setTimeout(() => setQuery(search.trim()), 250);
        return () => window.clearTimeout(timer);
    }, [search]);
    const ranking = period === 'all' ? sort : 'points';
    const [selected, setSelected] = useState<number | null>(null);
    const { data, isLoading, isError, refetch, isFetching, dataUpdatedAt } = useQuery({
        queryKey: [...QUERY_KEY, ranking, query, period, ladder],
        queryFn: () => ladder !== 'ranked' ? rankedChallengerApi.getLeaderboard(100, 'rating', query, undefined, ladder) : period === 'all'
            ? rankedChallengerApi.getLeaderboard(100, ranking, query)
            : rankedChallengerApi.getLeaderboard(100, ranking, query, period),
        staleTime: 15_000,
        // Auto-refresh the board.
        refetchInterval: REFRESH_INTERVAL,
        // Don't poll a tab the user isn't looking at.
        refetchIntervalInBackground: false,
    });

    return (
        <section className="bg-white rounded-xl border border-slate-200 shadow-sm overflow-hidden">
            <header className="px-6 py-4 border-b border-slate-100 flex flex-wrap gap-3 items-center justify-between">
                <div>
                    <h2 className="text-lg font-semibold text-slate-900">Top Fighters</h2>
                    <p className="text-sm text-slate-500">{ranking === 'rating' ? 'Ranked by Elo skill rating'
                        : period === 'all' ? 'Ranked by lifetime points' : 'Ranked by points from recorded matches in this period'} · refreshes every 5s</p>
                </div>
                <div className="flex items-center gap-4">
                    <LastUpdated at={dataUpdatedAt} />
                    <button
                        onClick={() => refetch()}
                        disabled={isFetching}
                        className="text-sm text-slate-600 hover:text-slate-900 disabled:opacity-50"
                    >
                        {isFetching ? 'Refreshing…' : 'Refresh'}
                    </button>
                </div>
            </header>
            <div className="flex flex-wrap gap-3 border-b border-slate-100 px-6 py-3">
                <select aria-label="Rating ladder" value={ladder} onChange={event => { setLadder(event.target.value); setSort('rating'); setPeriod('all'); }}>
                    <option value="ranked">Ranked</option><option value="duels">Duels</option><option value="4ffa">4FFA</option>
                </select>
                <select aria-label="Leaderboard ranking" value={ranking} disabled={period !== 'all' || ladder !== 'ranked'} onChange={event => setSort(event.target.value as 'rating' | 'points')}
                    className="rounded border border-slate-300 px-3 py-2 text-sm">
                    <option value="rating">Skill rating</option><option value="points">{period === 'all' ? 'Lifetime points' : 'Period points'}</option>
                </select>
                <input aria-label="Search bots" type="search" value={search} onChange={event => setSearch(event.target.value)}
                    placeholder="Search bots…" className="min-w-0 rounded border border-slate-300 px-3 py-2 text-sm" />
                {search && <button type="button" onClick={() => setSearch('')} className="text-sm underline">Clear search</button>}
                {ladder === 'ranked' && <StatsPeriod value={period} onChange={setPeriod} />}
                <p className="w-full text-xs text-slate-500">Elo uses recorded completed matches between identified opponents. Lifetime records can include older matches without rating history.</p>
            </div>

            {isLoading && <LeaderboardSkeleton />}
            {isError && (data ? <p role="alert" className="px-6 py-3 text-sm text-amber-800">Update failed. Showing standings from the last successful refresh.</p>
                : <LeaderboardError onRetry={() => refetch()} />)}
            {data && query && data.length === 0
                ? <p className="p-6 text-sm text-slate-500">No bots match this search.</p>
                : data && <LeaderboardTable items={data} onSelect={setSelected} />}
            {selected !== null && <div className="border-t border-slate-200 p-4">
                <div className="mb-2 flex justify-between text-sm">
                    <a href={`/challenger/${selected}`} className="font-medium text-indigo-700">{data?.find(player => player.id === selected)?.name ?? 'Bot profile'}</a>
                    <button onClick={() => setSelected(null)} className="text-slate-500 underline">Close chart</button>
                </div>
                <RatingHistoryWidget key={`${selected}:${ladder}`} challengerId={String(selected)} initialLadder={ladder} />
            </div>}
        </section>
    );
}

/** Shows when the board was last refreshed — the clock ticks on every auto-refresh. */
function LastUpdated({ at }: { at: number }) {
    if (!at) return null;

    return (
        <span className="text-xs text-slate-400 tabular-nums">
            Updated {new Date(at).toLocaleTimeString()}
        </span>
    );
}

function LeaderboardError({ onRetry }: { onRetry?: () => void } = {}) {
    return (
        <div className="p-8 text-center">
            <p className="text-sm text-rose-600">Couldn't load the leaderboard.</p>
            {onRetry && (
                <button
                    onClick={onRetry}
                    className="mt-3 text-sm font-medium text-slate-700 hover:text-slate-900 underline"
                >
                    Try again
                </button>
            )}
        </div>
    );
}
