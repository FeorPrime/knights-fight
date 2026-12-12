import { useQuery } from '@tanstack/react-query';
import { useId, useRef } from 'react';
import { ErrorBoundary } from 'react-error-boundary';
import { useViewStore } from '@/app/model/viewStore';
import { lobbyApi } from '@/entities/lobby';
import { useTranslation } from '@/shared/lib/i18n';
import { recentOnlinePlayers } from './filter';
import { NewcomersList } from './NewcomersList';
import { NewcomersSkeleton } from './NewcomersSkeleton';

const QUERY_KEY = ['lobby'] as const;

export function NewcomersWidget() {
    const open = useViewStore(state => state.newcomersOpen);
    const setOpen = useViewStore(state => state.setNewcomersOpen);
    const { t } = useTranslation();
    const panelId = useId();
    const trigger = useRef<HTMLButtonElement>(null);
    const label = t('Online players', 'Игроки онлайн');

    return <div className="fixed bottom-4 right-4 z-[60] flex max-w-[calc(100vw-2rem)] flex-col items-end gap-2"
        onKeyDown={event => {
            if (event.key === 'Escape' && open) {
                event.stopPropagation();
                setOpen(false);
                trigger.current?.focus();
            }
        }}>
        <button ref={trigger} type="button" aria-expanded={open} aria-controls={panelId}
            className="order-last flex items-center gap-2 rounded-full border border-slate-200 bg-white px-4 py-3 text-sm font-semibold text-slate-700 shadow-lg hover:bg-slate-50"
            onClick={() => setOpen(!open)}>
            <span aria-hidden="true" className="size-2 rounded-full bg-emerald-500" />
            {label}
        </button>
        <aside id={panelId} aria-label={label} hidden={!open}
            className="w-80 max-w-full overflow-hidden rounded-xl border border-slate-200 bg-white shadow-xl">
            {open && <ErrorBoundary fallback={<p className="p-4 text-sm text-rose-600">
                {t('Couldn’t load online players.', 'Не удалось загрузить список игроков онлайн.')}
            </p>}>
                <div className="max-h-[min(65dvh,24rem)] overflow-y-auto">
                    <OnlinePlayers />
                </div>
            </ErrorBoundary>}
        </aside>
    </div>;
}

function OnlinePlayers() {
    const { t } = useTranslation();
    const { data, isLoading, isError, refetch } = useQuery({
        queryKey: QUERY_KEY,
        queryFn: () => lobbyApi.getStatus(),
        refetchInterval: 5_000,
        staleTime: 2_000,
    });

    if (isLoading) return <NewcomersSkeleton />;
    if (isError || !data) {
        return <p className="p-4 text-sm text-rose-600">
            {t('Couldn’t load online players.', 'Не удалось загрузить список игроков онлайн.')}
            {' '}<button className="underline" onClick={() => void refetch()}>{t('Retry', 'Повторить')}</button>
        </p>;
    }
    return <NewcomersList items={recentOnlinePlayers(data.players)} />;
}
