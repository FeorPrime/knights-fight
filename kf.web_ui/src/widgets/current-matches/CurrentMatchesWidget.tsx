import { useQuery } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { matchApi, type MatchSummary } from '@/entities/match';
import { API_ORIGIN } from '@/shared/api/client';
import { createSSE } from '@/shared/lib/sse';
import { MatchView } from '@/widgets/match';

const filterClass = 'rounded-md border border-slate-300 bg-white px-3 py-2 text-slate-900';
const MATCH_RESULT_DISPLAY_MS = 4_000;

export function CurrentMatchesWidget() {
    const [page, setPage] = useState(0);
    const [fighter, setFighter] = useState('');
    const [result, setResult] = useState('');
    const { data: matches, isLoading, isError } = useQuery({
        queryKey: ['matches'],
        queryFn: matchApi.getAll,
        staleTime: 10_000,
    });
    const completed = (matches ?? []).filter((match) => match.status === 'Finished');
    const search = fighter.trim().toLowerCase();
    const filtered = completed.filter((match) =>
        (match.challenger1.toLowerCase().includes(search) || match.challenger2.toLowerCase().includes(search)) &&
        (!result || (result === 'draw' ? match.winner === 'Draw' :
            match.winner === 'Fighter1' || match.winner === 'Fighter2')));
    const pages = Math.max(1, Math.ceil(filtered.length / 10));
    const currentPage = Math.min(page, pages - 1);

    return (
        <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-8 text-center">
            <h2 className="text-lg font-semibold text-slate-900">Match History</h2>
            <div className="mt-4 flex flex-wrap items-end justify-center gap-3 text-left text-sm">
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
            {isLoading ? <p>Loading matches…</p> : isError ? <p>Couldn't load matches.</p> : (
                <MatchList matches={filtered.slice(currentPage * 10, (currentPage + 1) * 10)}
                    empty={search || result ? 'No matches fit these filters.' : 'No completed matches yet.'} />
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

export function LiveMatchesWidget({ random = false }: { random?: boolean }) {
    const [matches, setMatches] = useState<MatchSummary[] | null>(null);
    const [selected, setSelected] = useState<string | null>(null);
    const [error, setError] = useState(false);
    const matchesRef = useRef<MatchSummary[] | null>(null);
    const selectedMatchFinished = random && matches !== null && selected !== null &&
        !matches.some((match) => match.id === selected);

    useEffect(() => createSSE<MatchSummary[]>(`${API_ORIGIN}${matchApi.liveStreamUrl()}`, (snapshot) => {
        matchesRef.current = snapshot;
        setMatches(snapshot);
        setError(false);
        setSelected((previous) => {
            if (snapshot.some((match) => match.id === previous)) return previous;
            if (random && previous) return previous;
            return snapshot[Math.floor(Math.random() * snapshot.length)]?.id ?? null;
        });
    }, () => setError(true)), [random]);

    useEffect(() => {
        if (!selectedMatchFinished || !selected) return;

        const timeout = window.setTimeout(() => {
            const alternatives = (matchesRef.current ?? []).filter((match) => match.id !== selected);
            const next = alternatives[Math.floor(Math.random() * alternatives.length)]?.id ?? null;
            setSelected((previous) => previous === selected ? next : previous);
        }, MATCH_RESULT_DISPLAY_MS);

        return () => window.clearTimeout(timeout);
    }, [random, selected, selectedMatchFinished]);

    return (
        <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-3 text-center sm:p-6 lg:p-8">
            <h2 className="text-lg font-semibold text-slate-900">{random ? 'Random Live Match' : 'Live Matches'}</h2>
            {error && <p>Live connection interrupted. Reconnecting…</p>}
            {matches === null ? <p>Waiting for live matches…</p> : random && selected
                ? <MatchView matchId={selected} embedded />
                : <MatchList matches={random ? [] : matches} empty="No live matches." />}
            {random && matches && matches.length > 1 && <button className="mt-4" onClick={() => {
                const alternatives = matches.filter((m) => m.id !== selected);
                setSelected(alternatives[Math.floor(Math.random() * alternatives.length)].id);
            }}>Pick another match</button>}
        </section>
    );
}

function MatchList({ matches, empty }: { matches: MatchSummary[]; empty: string }) {
    return matches.length > 0 ? (
                <div className="mt-4 grid gap-3">
                    {matches.map((m) => (
                        <Link
                            key={m.id}
                            to={`/match/${m.id}`}
                            className="p-4 border border-slate-100 rounded-lg flex justify-between items-center hover:border-slate-300 transition-colors"
                        >
                            <div className="flex min-w-0 flex-1 items-center gap-3">
                                <MatchFighter name={m.challenger1} avatarUrl={m.challenger1AvatarUrl}
                                    result={m.winner === 'Fighter1' ? 'winner' : m.winner === 'Fighter2' ? 'loser' : undefined} />
                                <span className="text-slate-400">vs</span>
                                <MatchFighter name={m.challenger2} avatarUrl={m.challenger2AvatarUrl}
                                    result={m.winner === 'Fighter2' ? 'winner' : m.winner === 'Fighter1' ? 'loser' : undefined} />
                            </div>
                            <span className="text-xs px-2 py-1 bg-slate-100 rounded text-slate-600">
                                {m.isUnranked ? `Unranked · ${m.status}` : m.status}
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
            <span className="truncate">{name}</span>
        </span>
    );
}
