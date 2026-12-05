import { useQuery } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { Link } from 'react-router-dom';
import { matchApi, type MatchSummary } from '@/entities/match';
import { API_ORIGIN } from '@/shared/api/client';
import { createSSE } from '@/shared/lib/sse';
import { MatchView } from '@/widgets/match';

const MATCH_RESULT_DISPLAY_MS = 4_000;

export function CurrentMatchesWidget() {
    const [page, setPage] = useState(0);
    const { data: matches, isLoading, isError } = useQuery({
        queryKey: ['matches'],
        queryFn: matchApi.getAll,
        staleTime: 10_000,
    });
    const completed = (matches ?? []).filter((match) => match.status === 'Finished');
    const pages = Math.max(1, Math.ceil(completed.length / 10));
    const currentPage = Math.min(page, pages - 1);

    return (
        <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-8 text-center">
            <h2 className="text-lg font-semibold text-slate-900">Match History</h2>
            {isLoading ? <p>Loading matches…</p> : isError ? <p>Couldn't load matches.</p> : <MatchList matches={completed.slice(currentPage * 10, (currentPage + 1) * 10)} empty="No completed matches yet." />}
            <div className="mt-4 flex justify-center gap-4">
                <button disabled={currentPage === 0} onClick={() => setPage(currentPage - 1)}>Previous</button>
                <span>Page {currentPage + 1} of {pages}</span>
                <button disabled={currentPage >= pages - 1} onClick={() => setPage(currentPage + 1)}>Next</button>
            </div>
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
                            <span className="font-medium text-slate-800">{m.challenger1} vs {m.challenger2}</span>
                            <span className="text-xs px-2 py-1 bg-slate-100 rounded text-slate-600">{m.status}</span>
                        </Link>
                    ))}
                </div>
            ) : (
                <p className="text-sm text-slate-500 mt-1">
                    {empty}
                </p>
            );
}