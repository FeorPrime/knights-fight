import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { duelApi } from '@/entities/duel';
import { lobbyApi } from '@/entities/lobby';

export function OpenDuelsWidget() {
    const { data, isPending, isError } = useQuery({
        queryKey: ['open-duels'],
        queryFn: duelApi.list,
        refetchInterval: 3_000,
    });

    const { data: lobby } = useQuery({
        queryKey: ['lobby'],
        queryFn: lobbyApi.getStatus,
        enabled: Boolean(data?.length),
        staleTime: 2_000,
    });
    const avatars = new Map(lobby?.players.map(player => [player.name, player.avatarUrl]));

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
                        <li key={duel.id} className="flex flex-wrap items-center gap-x-4 gap-y-1 py-3 text-sm">
                            <span className="flex items-center gap-2">
                                <DuelistAvatar name={duel.challenger} url={avatars.get(duel.challenger)} />
                                <strong className="text-slate-900">{duel.challenger}</strong>
                            </span>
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

function DuelistAvatar({ name, url }: { name: string; url?: string | null }) {
    const [failedUrl, setFailedUrl] = useState<string>();
    return url && url !== failedUrl
        ? <img src={url} alt="" className="size-8 shrink-0 rounded-full object-cover" onError={() => setFailedUrl(url)} />
        : <span aria-hidden="true" className="grid size-8 shrink-0 place-items-center rounded-full bg-slate-100 font-semibold text-slate-600">
            {name.charAt(0).toUpperCase()}
        </span>;
}
