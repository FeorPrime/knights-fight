import { WatchLink } from '@/shared/ui/WatchLink';
import type { RankedChallenger } from '@/entities/ranked-challenger';
import { cn } from '@/shared/lib/cn';

export function LeaderboardTable({ items, onSelect }: { items: RankedChallenger[]; onSelect?: (id: number) => void }) {
    if (items.length === 0) {
        return <p className="p-6 text-sm text-slate-500">No fighters ranked yet.</p>;
    }

    return (
        <ul className="divide-y divide-slate-100">
            {items.map((c) => (
                <li
                    key={c.id}
                    className={cn(
                        'px-4 py-4 flex flex-wrap items-center gap-4 hover:bg-slate-50 transition-colors sm:px-6',
                        c.rank !== null && c.rank <= 3 && 'bg-amber-50/40',
                    )}
                >
                    <RankBadge rank={c.rank} />

                    {c.avatarUrl ? (
                        <img
                            src={c.avatarUrl}
                            alt=""
                            className="h-9 w-9 rounded-full object-cover shrink-0"
                        />
                    ) : (
                        <div className="h-9 w-9 rounded-full bg-gradient-to-br from-indigo-400 to-purple-500 flex items-center justify-center text-white text-sm font-bold shrink-0">
                            {c.name.charAt(0).toUpperCase()}
                        </div>
                    )}

                    <div className="flex-1 min-w-0">
                        <a href={`/challenger/${c.id}`} className="block truncate text-sm font-medium text-indigo-700 hover:underline">
                            {c.name}
                        </a>
                        <p className="text-xs text-slate-500">
                            {c.wins}W / {c.draws}D / {c.losses}L · {c.games} games · {c.winRate.toFixed(1)}% wins
                        </p>
                        <p className="mt-1 text-xs text-slate-500">
                            {c.ratedGames === 0 ? 'Unranked' : c.isProvisional ? 'Provisional' : 'Established'}
                            {' · '}{c.ratedGames} rated games · {c.uniqueOpponents} opponents
                        </p>
                    </div>

                    <div className="text-right">
                        <p className="text-sm font-semibold text-slate-900 tabular-nums">
                            {c.rating.toLocaleString()} Elo
                        </p>
                        <p className={cn('text-xs tabular-nums', c.change7Days < 0 ? 'text-rose-700' : 'text-emerald-700')}>
                            {c.change7Days > 0 ? '+' : ''}{c.change7Days} / 7d
                        </p>
                        <p className="text-xs text-slate-500">{c.score.toLocaleString()} lifetime pts</p>
                    </div>
                    <div className="w-full flex flex-wrap items-center justify-between gap-3 sm:pl-12">
                        <div className="flex flex-wrap gap-1" aria-label={`Last 10 rated results for ${c.name}, oldest first`}>
                            {c.recentResults.length === 0 && <span className="text-xs text-slate-400">No rated results</span>}
                            {c.recentResults.map(result => <WatchLink key={result.matchId} to={`/match/${result.matchId}`}
                                title={`${result.result} · ${new Date(result.startedAt).toLocaleString()}`}
                                aria-label={`${result.result} on ${new Date(result.startedAt).toLocaleString()}`}
                                className={cn('rounded px-1.5 py-0.5 text-xs font-semibold',
                                    result.result === 'Win' ? 'bg-emerald-100 text-emerald-800'
                                        : result.result === 'Loss' ? 'bg-rose-100 text-rose-800' : 'bg-slate-100 text-slate-700')}>
                                {result.result[0]}
                            </WatchLink>)}
                        </div>
                        <div className="flex flex-wrap items-center gap-3 text-xs text-slate-500">
                            {c.status === 'fighting' && c.matchId ? <WatchLink className="font-medium text-indigo-700 underline" to={`/match/${c.matchId}`}>Fighting · Watch</WatchLink>
                                : <span>{c.status === 'queued' ? 'Queued' : c.status === 'connected' ? 'Connected' : 'Not in lobby'}</span>}
                            {c.lastActive && <span>Seen {new Date(c.lastActive).toLocaleString()}</span>}
                            {c.lastPlayedAt && <span>Last rated match {new Date(c.lastPlayedAt).toLocaleString()}</span>}
                            {onSelect && <button className="font-medium text-indigo-700 underline" onClick={() => onSelect(c.id)}>Rating chart</button>}
                        </div>
                    </div>
                </li>
            ))}
        </ul>
    );
}

function RankBadge({ rank }: { rank: number | null }) {
    const medal = rank === 1 ? '🥇' : rank === 2 ? '🥈' : rank === 3 ? '🥉' : null;
    return (
        <div className="w-8 text-center">
            {medal ? (
                <span className="text-lg">{medal}</span>
            ) : (
                <span className="text-sm font-semibold text-slate-400 tabular-nums">
          {rank ?? '—'}
        </span>
            )}
        </div>
    );
}
