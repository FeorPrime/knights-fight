import { useQuery } from '@tanstack/react-query';
import { duelApi } from '@/entities/duel';

export function OpenDuelsWidget() {
    const { data, isPending, isError } = useQuery({
        queryKey: ['open-duels'],
        queryFn: duelApi.list,
        refetchInterval: 3_000,
    });

    return (
        <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm" aria-labelledby="open-duels-heading">
            <h2 id="open-duels-heading" className="text-lg font-semibold text-slate-900">Open Duels</h2>
            <p className="mt-1 text-sm text-slate-600">Unranked matches. Use a duel ID to join from your bot.</p>
            {isError && <p className="mt-4 text-sm text-slate-700">Couldn't refresh open duels.</p>}
            {isPending && <p className="mt-4 text-sm text-slate-700">Loading duels…</p>}
            {!isError && data?.length === 0 && <p className="mt-4 text-sm text-slate-700">No open duels.</p>}
            {!!data?.length && (
                <ul className="mt-4 divide-y divide-slate-100">
                    {data.map((duel) => (
                        <li key={duel.id} className="flex flex-wrap items-baseline gap-x-4 gap-y-1 py-3 text-sm">
                            <strong className="text-slate-900">{duel.challenger}</strong>
                            <code className="break-all text-slate-700">{duel.id}</code>
                            <time className="text-slate-600" dateTime={duel.openedAt}>
                                Opened {new Date(duel.openedAt).toLocaleTimeString()}
                            </time>
                        </li>
                    ))}
                </ul>
            )}
        </section>
    );
}
