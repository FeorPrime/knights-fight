import { useQuery } from '@tanstack/react-query';
import { ErrorBoundary } from 'react-error-boundary';
import { Link } from 'react-router-dom';
import { battleHeadline, newsApi, type BattleNews } from '@/entities/news';
import { announcements } from './announcements';

const QUERY_KEY = ['news', 'battles'] as const;

export function NewsWidget() {
    return (
        <ErrorBoundary fallback={<p className="text-sm text-rose-600">Couldn't load the news.</p>}>
            <NewsWidgetInner />
        </ErrorBoundary>
    );
}

function NewsWidgetInner() {
    const { data, isLoading, isError } = useQuery({
        queryKey: QUERY_KEY,
        queryFn: () => newsApi.getFeed(20),
        refetchInterval: 15_000,
        staleTime: 10_000,
    });

    return (
        <div className="grid gap-6">
            <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
                <h2 className="text-lg font-semibold text-slate-900">Announcements</h2>
                <div className="mt-4 grid gap-4">
                    {announcements.map((item) => (
                        <article
                            key={`${item.date}-${item.title}`}
                            className="rounded-lg border border-slate-100 p-4"
                        >
                            <div className="flex flex-wrap items-baseline gap-3">
                                <time className="rounded bg-amber-50 px-2 py-1 text-xs font-medium text-amber-700">
                                    {item.date}
                                </time>
                                <h3 className="text-sm font-semibold text-slate-800">{item.title}</h3>
                            </div>
                            {item.body && (
                                <p className="mt-2 text-sm whitespace-pre-line text-slate-600">{item.body}</p>
                            )}
                        </article>
                    ))}
                </div>
            </section>

            <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
                <h2 className="text-lg font-semibold text-slate-900">Latest Battles</h2>
                <BattleFeed battles={data} isLoading={isLoading} isError={isError} />
            </section>
        </div>
    );
}

function BattleFeed({
    battles,
    isLoading,
    isError,
}: {
    battles: BattleNews[] | undefined;
    isLoading: boolean;
    isError: boolean;
}) {
    if (isLoading) {
        return <p className="mt-4 text-sm text-slate-500">Loading battles…</p>;
    }
    if (isError) {
        return <p className="mt-4 text-sm text-rose-600">Couldn't load the battle feed.</p>;
    }
    if (!battles || battles.length === 0) {
        return <p className="mt-4 text-sm text-slate-500">No finished battles yet.</p>;
    }

    return (
        <ul className="mt-4 grid gap-3">
            {battles.map((battle) => (
                <li key={battle.matchId}>
                    <Link
                        to={`/match/${battle.matchId}`}
                        className="flex items-center justify-between gap-4 rounded-lg border border-slate-100 p-4 transition-colors hover:border-slate-300"
                    >
                        <span className="text-sm text-slate-800">{battleHeadline(battle)}</span>
                        <time className="shrink-0 text-xs text-slate-400">
                            {new Date(battle.startedAt).toLocaleString()}
                        </time>
                    </Link>
                </li>
            ))}
        </ul>
    );
}
