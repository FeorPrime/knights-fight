import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { matchApi, type MatchEventFrame, type MatchState } from '@/entities/match';
import { API_ORIGIN } from '@/shared/api/client';
import { createSSE } from '@/shared/lib/sse';
import { Board, EventFeed, MatchHud, type MatchFeedEntry } from '@/widgets/match';

/**
 * How many events the feed keeps. The list grows for the whole match, so it needs
 * a ceiling.
 */
const MATCH_FEED_LIMIT = 100;

export function MatchPage() {
    const { matchId } = useParams<{ matchId: string }>();

    const { data, isLoading, isError } = useQuery({
        queryKey: ['match', matchId],
        queryFn: () => matchApi.getState(matchId ?? ''),
        enabled: Boolean(matchId),
        // The stream is the live source; this poll is the fallback that keeps the
        // board moving when the stream dies - the same pattern the newcomers panel uses.
        // It stops on a failed request and on a finished match, so a dead match id
        // does not turn into an endless loop of failing requests.
        refetchInterval: (query) =>
            query.state.status === 'error' || query.state.data?.status === 'Finished'
                ? false
                : 2_000,
    });

    const [frame, setFrame] = useState<MatchEventFrame | null>(null);
    // The feed keeps the events of every turn, newest first. A turn resolves every
    // 500 ms, so a feed that only held the latest turn would be unreadable.
    const [events, setEvents] = useState<MatchFeedEntry[]>([]);

    useEffect(() => {
        if (!matchId) return;

        // A different match is a different story - the old events must not linger.
        setEvents([]);
        // The board follows the same rule: the snapshot of the previous match
        // must not stay on the field while the new one is still loading.
        setFrame(null);

        // The dev proxy buffers the response, so the stream goes straight to the API.
        const unsubscribe = createSSE<MatchEventFrame>(
            `${API_ORIGIN}${matchApi.streamUrl(matchId)}`,
            (next) => {
                setFrame(next);
                setEvents((previous) =>
                    [
                        ...next.events.map((event) => ({ turnNumber: next.turnNumber, event })),
                        ...previous,
                    ].slice(0, MATCH_FEED_LIMIT),
                );
            },
        );

        return unsubscribe;
    }, [matchId]);

    const state: MatchState | undefined = frame?.state ?? data;

    if (isLoading && !state) {
        return <p className="text-sm text-slate-500">Loading the match…</p>;
    }

    if (isError || !state) {
        return (
            <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-8">
                <p className="text-sm text-rose-600">This match could not be loaded.</p>
                <Link to="/" className="text-sm text-blue-700 underline">
                    Back to the dashboard
                </Link>
            </section>
        );
    }

    return (
        <main className="max-w-7xl mx-auto px-6 py-8">
            <header className="flex items-center justify-between gap-4 mb-6">
                <div>
                    <h1 className="text-xl font-semibold text-slate-900">
                        {state.fighter1.name} vs {state.fighter2.name}
                    </h1>
                    <p className="text-sm text-slate-500">
                        Turn {state.turnNumber} · {state.status}
                    </p>
                </div>
                <Link to="/" className="text-sm text-blue-700 underline">
                    ← Back to the dashboard
                </Link>
            </header>

            <div className="grid gap-6 lg:grid-cols-[auto,1fr]">
                <Board state={state} />
                <div className="space-y-4">
                    <MatchHud state={state} />
                    <EventFeed events={events} />
                </div>
            </div>
        </main>
    );
}
