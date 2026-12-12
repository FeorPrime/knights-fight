import { WatchLink } from '@/shared/ui/WatchLink';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { HTTPError } from 'ky';
import { useState } from 'react';
import { ResultHistoryChart } from '@/widgets/result-history';
import { parsePeriod } from '@/shared/lib/statsPeriod';
import { StatsPeriod } from '@/shared/ui/StatsPeriod';
import { Link, useParams, useSearchParams } from 'react-router-dom';
import { challengerApi, type ChallengerOpponent, type ChallengerRecord } from '@/entities/challenger';
import { EquipmentTable } from '@/widgets/equipment-stats';
import { RatingHistoryWidget } from '@/widgets/rating-history';

const linkClass = 'font-medium text-indigo-700 hover:underline';
const panelClass = 'rounded-xl border border-slate-200 bg-white p-5 shadow-sm';
const buttonClass = 'rounded-md border border-slate-300 px-3 py-2 font-medium hover:bg-slate-50 disabled:opacity-40';

export function ChallengerPage() {
    const { challengerId = '' } = useParams();
    const [params, setParams] = useSearchParams();
    const period = parsePeriod(params.get('period'));
    const requestedPage = Number(params.get('page'));
    const page = Number.isInteger(requestedPage) && requestedPage >= 0 && requestedPage <= 2147483647
        ? requestedPage : 0;
    const { data, error, isFetching, isPlaceholderData, refetch } = useQuery({
        queryKey: ['challenger-stats', challengerId, page, period],
        queryFn: ({ signal }) => challengerApi.stats(challengerId, page, signal, period),
        placeholderData: (previous, query) => query?.queryKey[1] === challengerId && query.queryKey[3] === period
            ? keepPreviousData(previous) : undefined,
        retry: (failureCount, failure) =>
            !(failure instanceof HTTPError && failure.response.status === 404) && failureCount < 2,
    });

    const notFound = error instanceof HTTPError && error.response.status === 404;
    const { data: rating } = useQuery({
        queryKey: ['rating-history', challengerId, 30],
        queryFn: ({ signal }) => challengerApi.rating(challengerId, 30, signal),
        enabled: !!data,
        staleTime: 30_000,
    });

    return (
        <main className="mx-auto max-w-6xl space-y-5 px-4 py-6 sm:px-6">
            <Link to="/leaderboard" className={linkClass}>← Leaderboard</Link>
            {error && (
                <div role="alert" className={panelClass}>
                    <p>{notFound ? 'Challenger not found.' : 'Couldn’t load challenger statistics.'}</p>
                    {!notFound && (
                        <button className={linkClass} disabled={isFetching} onClick={() => refetch()}>
                            Try again
                        </button>
                    )}
                </div>
            )}
            {!data && !error && <p role="status">Loading challenger statistics…</p>}
            {data && (
                <>
                    <header className="flex flex-wrap items-center gap-4 py-3">
                        <img src={data.avatarUrl} alt="" className="h-16 w-16 rounded-full object-cover" />
                        <div className="min-w-0">
                            <h1 className="break-words text-3xl font-bold text-slate-900">{data.name}</h1>
                            {rating && <p className="mt-1 font-semibold">{rating.ratedGames ? rating.rating + " Elo" : "Unranked"}</p>}
                            <p className="mt-1 text-slate-600"><RecordLine record={data} /> ranked</p>
                            <p className="mt-1 text-slate-600">{data.unrankedWins ?? 0} W · {data.unrankedLosses ?? 0} L · {data.unrankedDraws ?? 0} D unranked</p>
                        </div>
                    </header>
                    <section className={panelClass}>
                        <header className="flex flex-wrap items-center justify-between gap-3">
                            <div>
                                <h2 className="text-lg font-semibold">Ranked results over time</h2>
                                <p className="text-sm text-slate-500">
                                    {period === 'all' ? 'Monthly' : period === '90d' ? 'Weekly' : 'Daily'} counts by UTC match start date.
                                </p>
                            </div>
                            <StatsPeriod value={period} onChange={(next) => setParams({ period: next })} />
                        </header>
                        <ResultHistoryChart key={challengerId + period} points={data.trend ?? []} />
                    </section>
                    <section className={panelClass}>
                        <h2 className="text-lg font-semibold">Recent matches</h2>
                        {data.matches.length === 0 ? (
                            <p className="mt-3 text-sm text-slate-500">No recorded matches yet.</p>
                        ) : (
                            <div className="mt-3 overflow-x-auto">
                                <table className="w-full text-left text-sm">
                                    <thead className="border-b border-slate-200 text-slate-600">
                                        <tr>
                                            <th scope="col" className="pb-2 pr-4">Opponent</th>
                                            <th scope="col" className="pb-2 pr-4">Result</th>
                                            <th scope="col" className="pb-2">Match started</th>
                                        </tr>
                                    </thead>
                                    <tbody className="divide-y divide-slate-100">
                                        {data.matches.map((match) => (
                                            <tr key={match.id}>
                                                <td className="py-3 pr-4">
                                                    <OpponentName id={match.opponentId} name={match.opponentName} avatarUrl={match.opponentAvatarUrl} />
                                                </td>
                                                <td className={`py-3 pr-4 ${resultColor(match.result)}`}>
                                                    {match.result}{match.isUnranked && ' · Unranked'}
                                                </td>
                                                <td className="py-3">
                                                    <WatchLink className={linkClass} to={`/match/${match.id}`}>
                                                        Watch replay
                                                    </WatchLink>
                                                    <div className="text-xs text-slate-600">{new Date(match.startedAt).toLocaleString()}</div>
                                                </td>
                                            </tr>
                                        ))}
                                    </tbody>
                                </table>
                            </div>
                        )}
                        {data.totalMatches > data.pageSize && (
                            <nav aria-label="Match history pages" className="mt-4 flex flex-wrap items-center gap-3 text-sm">
                                <button className={buttonClass} disabled={isPlaceholderData || data.page === 0}
                                    onClick={() => setParams({ period, page: String(data.page - 1) })}>Previous</button>
                                <span>Page {data.page + 1} of {Math.ceil(data.totalMatches / data.pageSize)}</span>
                                <button className={buttonClass}
                                    disabled={isPlaceholderData || (data.page + 1) * data.pageSize >= data.totalMatches}
                                    onClick={() => setParams({ period, page: String(data.page + 1) })}>Next</button>
                            </nav>
                        )}
                    </section>
                    <RatingHistoryWidget key={challengerId} challengerId={challengerId} />
                    <div className="grid gap-4 sm:grid-cols-2">
                        <OpponentCard title="Best Opponent" opponent={data.bestOpponent} empty="No recorded wins yet." />
                        <OpponentCard title="Toughest Opponent" opponent={data.toughestOpponent} empty="No recorded losses yet." />
                    </div>
                    <section className={panelClass}>
                        <h2 className="text-lg font-semibold">Equipment Win Rates</h2>
                        <p className="mt-1 text-sm text-slate-600">Recorded equipment only. Draws count as appearances. Older pickups may not be recorded.</p>
                        <div className="mt-4 grid gap-6 lg:grid-cols-3">
                            <EquipmentTable title="Main Weapons" items={data.equipment.weapons} />
                            <EquipmentTable title="Off-hand Items" items={data.equipment.offhandItems} />
                            <EquipmentTable title="Collected Bonuses" items={data.equipment.bonuses} />
                        </div>
                    </section>
                </>
            )}
        </main>
    );
}

function OpponentCard({ title, opponent, empty }: { title: string; opponent: ChallengerOpponent | null; empty: string }) {
    return (
        <section className={panelClass}>
            <h2 className="text-lg font-semibold">{title}</h2>
            {opponent ? (
                <>
                    <p className="mt-2"><OpponentName id={opponent.id} name={opponent.name} avatarUrl={opponent.avatarUrl} /></p>
                    <p className="mt-1 text-sm text-slate-600"><RecordLine record={opponent} /></p>
                </>
            ) : <p className="mt-2 text-sm text-slate-500">{empty}</p>}
        </section>
    );
}

function OpponentName({ id, name, avatarUrl }: { id: number | null; name: string; avatarUrl?: string | null }) {
    const [failedUrl, setFailedUrl] = useState<string>();
    return <span className="inline-flex items-center gap-2">
        {avatarUrl && avatarUrl !== failedUrl
            ? <img src={avatarUrl} alt="" className="h-7 w-7 rounded-full object-cover" onError={() => setFailedUrl(avatarUrl)} />
            : <span aria-hidden="true" className="rounded-full bg-slate-100 px-2 py-1 text-xs">{name.slice(0, 2).toUpperCase()}</span>}
        {id === null ? name : <Link className={linkClass} to={`/challenger/${id}`}>{name}</Link>}
    </span>;
}

function resultColor(result: string) {
    return result === 'Win' ? 'text-emerald-700' : result === 'Loss' ? 'text-rose-700' : 'text-slate-600';
}

function RecordLine({ record }: { record: ChallengerRecord }) {
    return <><span className={resultColor('Win')}>{record.wins} wins</span> · <span className={resultColor('Loss')}>{record.losses} losses</span> · <span className={resultColor('Draw')}>{record.draws} draws</span></>;
}
