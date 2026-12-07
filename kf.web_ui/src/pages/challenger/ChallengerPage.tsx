import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { HTTPError } from 'ky';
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
    const requestedPage = Number(params.get('page'));
    const page = Number.isInteger(requestedPage) && requestedPage >= 0 && requestedPage <= 2147483647
        ? requestedPage : 0;
    const { data, error, isFetching, isPlaceholderData, refetch } = useQuery({
        queryKey: ['challenger-stats', challengerId, page],
        queryFn: ({ signal }) => challengerApi.stats(challengerId, page, signal),
        placeholderData: (previous, query) => query?.queryKey[1] === challengerId
            ? keepPreviousData(previous) : undefined,
        retry: (failureCount, failure) =>
            !(failure instanceof HTTPError && failure.response.status === 404) && failureCount < 2,
    });

    const notFound = error instanceof HTTPError && error.response.status === 404;

    return (
        <main className="mx-auto max-w-6xl space-y-5 px-4 py-6 sm:px-6">
            <Link to="/" className={linkClass}>← Dashboard</Link>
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
                            <p className="mt-1 text-slate-600"><RecordLine record={data} /> in recorded matches</p>
                        </div>
                    </header>
                    <RatingHistoryWidget key={challengerId} challengerId={challengerId} />
                    <div className="grid gap-4 sm:grid-cols-2">
                        <OpponentCard title="Best Opponent" opponent={data.bestOpponent} empty="No recorded wins yet." />
                        <OpponentCard title="Toughest Opponent" opponent={data.toughestOpponent} empty="No recorded losses yet." />
                    </div>
                    <section className={panelClass}>
                        <h2 className="text-lg font-semibold">Match History</h2>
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
                                                    <OpponentName id={match.opponentId} name={match.opponentName} />
                                                </td>
                                                <td className="py-3 pr-4">{match.result}</td>
                                                <td className="py-3">
                                                    <Link className={linkClass} to={`/match/${match.id}`}>
                                                        {new Date(match.startedAt).toLocaleString()}
                                                    </Link>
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
                                    onClick={() => setParams({ page: String(data.page - 1) })}>Previous</button>
                                <span>Page {data.page + 1} of {Math.ceil(data.totalMatches / data.pageSize)}</span>
                                <button className={buttonClass}
                                    disabled={isPlaceholderData || (data.page + 1) * data.pageSize >= data.totalMatches}
                                    onClick={() => setParams({ page: String(data.page + 1) })}>Next</button>
                            </nav>
                        )}
                    </section>
                    <section className={panelClass}>
                        <h2 className="text-lg font-semibold">Equipment Win Rates</h2>
                        <p className="mt-1 text-sm text-slate-600">Completed matches. Draws count as appearances.</p>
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
                    <p className="mt-2"><OpponentName id={opponent.id} name={opponent.name} /></p>
                    <p className="mt-1 text-sm text-slate-600"><RecordLine record={opponent} /></p>
                </>
            ) : <p className="mt-2 text-sm text-slate-500">{empty}</p>}
        </section>
    );
}

function OpponentName({ id, name }: { id: number | null; name: string }) {
    return id === null ? name : <Link className={linkClass} to={`/challenger/${id}`}>{name}</Link>;
}

function RecordLine({ record }: { record: ChallengerRecord }) {
    return <>{record.wins} wins · {record.losses} losses · {record.draws} draws</>;
}
