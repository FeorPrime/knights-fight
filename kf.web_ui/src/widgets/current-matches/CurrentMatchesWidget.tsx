import { useQuery } from '@tanstack/react-query';
import { useEffect, useState, type ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { challengerApi } from '@/entities/challenger';
import { matchApi, useLiveMatches, type MatchSummary } from '@/entities/match';
import { useTranslation } from '@/shared/lib/i18n';

const filterClass = 'rounded-md border border-slate-300 bg-white px-3 py-2 text-slate-900';

export function CurrentMatchesWidget() {
    const [page, setPage] = useState(0);
    const [fighter, setFighter] = useState('');
    const [result, setResult] = useState('');
    const { data: matches, isLoading, isError, refetch } = useQuery({
        queryKey: ['matches'],
        queryFn: matchApi.getAll,
        staleTime: 10_000,
    });
    const completed = (matches ?? []).filter((match) => match.status === 'Finished');
    const search = fighter.trim().toLowerCase();
    const filtered = completed.filter((match) =>
        (match.fighters?.map(fighter => fighter.name) ?? [match.challenger1, match.challenger2])
            .some(name => name.toLowerCase().includes(search)) &&
        (!result || (result === 'draw' ? match.winner === 'Draw' :
            match.winner === 'Fighter1' || match.winner === 'Fighter2')));
    const pages = Math.max(1, Math.ceil(filtered.length / 10));
    const currentPage = Math.min(page, pages - 1);

    return (
        <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-4 sm:p-6">
            <h2 className="text-lg font-semibold text-slate-900">Recent results</h2>
            <div className="mt-4 flex flex-wrap items-end gap-3 text-left text-sm">
                <label className="grid gap-1 font-medium">
                    Fighter name
                    <input type="search" className={filterClass} value={fighter} onChange={(event) => {
                        setFighter(event.target.value);
                        setPage(0);
                    }} />
                </label>
                <label className="grid gap-1 font-medium">
                    Result
                    <select className={filterClass} value={result} onChange={(event) => {
                        setResult(event.target.value);
                        setPage(0);
                    }}>
                        <option value="">All results</option>
                        <option value="win">Winner decided</option>
                        <option value="draw">Draw</option>
                    </select>
                </label>
                <button type="button" className={`${filterClass} disabled:opacity-40`} disabled={!fighter && !result} onClick={() => {
                    setFighter('');
                    setResult('');
                    setPage(0);
                }}>Clear filters</button>
            </div>
            {isLoading ? <p>Loading matches…</p> : isError ? <p role="alert">Couldn’t load recent results. <button className="underline" onClick={() => void refetch()}>Retry</button></p> : (
                <MatchList matches={filtered.slice(currentPage * 10, (currentPage + 1) * 10)}
                    empty={search || result ? 'No matches fit these filters.' : <>No completed matches yet. <Link className="underline" to="/lobby">Check the lobby</Link></>} />
            )}
            {!isError && pages > 1 && (
                <nav aria-label="Match history pages" className="mt-4 flex justify-center gap-4">
                    <button disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)}>Previous</button>
                    <span>Page {currentPage + 1} of {pages}</span>
                    <button disabled={currentPage >= pages - 1} onClick={() => setPage(currentPage + 1)}>Next</button>
                </nav>
            )}
        </section>
    );
}

export function WatchMatchesWidget() {
    const navigate = useNavigate();
    const [waiting, setWaiting] = useState(false);
    const { matches, interrupted, isError, refetch } = useLiveMatches();
    const quiet = matches?.length === 0;

    useEffect(() => {
        if (!waiting || !matches?.length) return;
        const match = matches[Math.floor(Math.random() * matches.length)];
        navigate('/match/' + match.id, { state: { watchRandom: true } });
    }, [waiting, matches, navigate]);

    const live = (
        <section key="live" className="rounded-xl border border-slate-200 bg-white p-4 sm:p-6">
            <header className="flex flex-wrap items-center justify-between gap-3">
                <h2 className="text-lg font-semibold">Live matches</h2>
                <button type="button" className={filterClass} aria-pressed={waiting}
                    onClick={() => setWaiting(!waiting)}>Watch random</button>
            </header>
            <ChallengerPicker />
            {waiting && <p role="status" className="mt-2 text-sm text-slate-600">
                Waiting for a live match. Select Watch random again to cancel.
            </p>}
            {interrupted && <p role="status" className="mt-2 text-sm text-slate-600">Live updates interrupted. Reconnecting…</p>}
            {matches ? <MatchList matches={matches} empty="No live matches right now." /> :
                isError ? <p role="alert">Couldn’t load live matches. <button className="underline" onClick={() => void refetch()}>Retry</button></p> :
                    <p role="status">Loading live matches…</p>}
        </section>
    );
    const results = <CurrentMatchesWidget key="results" />;
    return <div className="space-y-6">{quiet ? [results, live] : [live, results]}</div>;
}

function ChallengerPicker() {
    const { t } = useTranslation();
    const [open, setOpen] = useState(false);
    const [page, setPage] = useState(0);
    const { data, isError, refetch } = useQuery({
        queryKey: ['watch-challengers', page],
        queryFn: () => challengerApi.list(page, 50),
        enabled: open,
    });

    return (
        <div className="mt-3 text-sm">
            <button type="button" className={filterClass} aria-expanded={open} onClick={() => setOpen(!open)}>
                {t('Watch a challenger', 'Смотреть матчи участника')}
            </button>
            {open && (isError ? <p role="alert" className="mt-2">
                {t('Couldn’t load challengers.', 'Не удалось загрузить участников.')}
                {' '}<button className="underline" onClick={() => void refetch()}>{t('Retry', 'Повторить')}</button>
            </p> : !data ? <p role="status" className="mt-2">{t('Loading challengers…', 'Загрузка участников…')}</p> :
                data.items.length === 0 ? <p className="mt-2">{t('No challengers found.', 'Участники не найдены.')}</p> : (
                    <div className="mt-2 space-y-2">
                        <ul aria-label={t('Challengers', 'Участники')} className="flex max-h-48 flex-wrap gap-2 overflow-y-auto p-1">
                            {data.items.map(challenger => (
                                <li key={challenger.id}>
                                    <Link className="text-indigo-700 underline" to={'/watch/challenger?' + new URLSearchParams({ name: challenger.name })}>
                                        {challenger.name}
                                    </Link>
                                </li>
                            ))}
                        </ul>
                        {data.totalCount > data.pageSize && <div className="flex items-center gap-3">
                            <button className="underline disabled:opacity-40" disabled={page === 0}
                                onClick={() => setPage(page - 1)}>{t('Previous', 'Назад')}</button>
                            <span>{page + 1} / {Math.ceil(data.totalCount / data.pageSize)}</span>
                            <button className="underline disabled:opacity-40" disabled={(page + 1) * data.pageSize >= data.totalCount}
                                onClick={() => setPage(page + 1)}>{t('Next', 'Далее')}</button>
                        </div>}
                    </div>
                ))}
        </div>
    );
}

function MatchList({ matches, empty }: { matches: MatchSummary[]; empty: ReactNode }) {
    return matches.length > 0 ? (
                <div className="mt-4 grid gap-3">
                    {matches.map((m) => (
                        <Link
                            key={m.id}
                            to={`/match/${m.id}`}
                            className="p-4 border border-slate-100 rounded-lg flex flex-wrap gap-3 justify-between items-center hover:border-slate-300 transition-colors"
                        >
                            {m.fighters ? <div className="flex flex-wrap gap-3">
                                {m.fighters.map((fighter, slot) => <MatchFighter key={fighter.id} name={fighter.name}
                                    avatarUrl={fighter.avatarUrl} result={m.winner === `Fighter${slot + 1}` ? 'winner' : undefined} />)}
                            </div> : <div className="flex min-w-0 basis-full items-center sm:basis-auto sm:flex-1 gap-3">
                                <MatchFighter name={m.challenger1} avatarUrl={m.challenger1AvatarUrl}
                                    result={m.winner === 'Fighter1' ? 'winner' : m.winner === 'Fighter2' ? 'loser' : undefined} />
                                <span className="text-slate-400">vs</span>
                                <MatchFighter name={m.challenger2} avatarUrl={m.challenger2AvatarUrl}
                                    result={m.winner === 'Fighter2' ? 'winner' : m.winner === 'Fighter1' ? 'loser' : undefined} />
                            </div>}
                            <span className="flex items-center gap-3 text-sm">
                                {m.isUnranked && <span className="rounded bg-slate-100 px-2 py-1 text-xs text-slate-700">{m.fighters ? '4FFA' : 'Duel'}</span>}
                                <span className="rounded bg-slate-100 px-2 py-1 text-xs text-slate-700">
                                    {m.status === 'InProgress' ? 'Live' : m.winner === 'Draw' ? 'Draw' : m.fighters ?
                                        `${m.fighters[Number(m.winner?.replace('Fighter', '')) - 1]?.name ?? 'Match'} won` :
                                        m.winner === 'Fighter1' ? m.challenger1 + ' won' :
                                            m.winner === 'Fighter2' ? m.challenger2 + ' won' : 'Finished'}
                                </span>
                                <span className="font-semibold text-indigo-700 underline">{m.status === 'InProgress' ? 'Watch match' : 'Watch replay'}</span>
                            </span>
                        </Link>
                    ))}
                </div>
            ) : (
                <p className="text-sm text-slate-500 mt-1">
                    {empty}
                </p>
            );
}

function MatchFighter({ name, avatarUrl, result }: {
    name: string;
    avatarUrl?: string | null;
    result?: 'winner' | 'loser';
}) {
    const resultClass = result === 'winner' ? 'text-emerald-700' : result === 'loser' ? 'text-red-600' : 'text-slate-800';

    return (
        <span className={`flex min-w-0 items-center gap-2 font-medium ${resultClass}`}>
            {avatarUrl ? <img src={avatarUrl} alt="" className="h-8 w-8 shrink-0 rounded-full object-cover" /> : (
                <span aria-hidden="true" className="flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-slate-100 text-sm text-slate-500">
                    {name.charAt(0).toUpperCase()}
                </span>
            )}
            <span className="wrap-anywhere">{name}</span>
        </span>
    );
}
