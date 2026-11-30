import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState, type ReactNode } from 'react';
import { ErrorBoundary } from 'react-error-boundary';
import { useViewStore } from '@/app/model/viewStore';
import { challengerApi, type Challenger, type ChallengersPage } from '@/entities/challenger';
import { API_ORIGIN } from '@/shared/api/client';
import { createSSE } from '@/shared/lib/sse';
import { cn } from '@/shared/lib/cn';
import { MAX_VISIBLE, filterNewcomers } from './filter';
import { NewcomersList } from './NewcomersList';
import { NewcomersSkeleton } from './NewcomersSkeleton';

const QUERY_KEY = ['challengers', 'newcomers'] as const;
const MOBILE_QUERY = '(max-width: 767px)';

export function NewcomersWidget() {
    return (
        <ErrorBoundary fallback={<NewcomersError />}>
            <NewcomersWidgetInner />
        </ErrorBoundary>
    );
}

function matchesMobile(): boolean {
    return (
        typeof window !== 'undefined' &&
        typeof window.matchMedia === 'function' &&
        window.matchMedia(MOBILE_QUERY).matches
    );
}

function useIsMobile(): boolean {
    const [isMobile, setIsMobile] = useState(matchesMobile);

    useEffect(() => {
        if (typeof window.matchMedia !== 'function') return;
        const mql = window.matchMedia(MOBILE_QUERY);
        const onChange = (event: MediaQueryListEvent) => setIsMobile(event.matches);
        mql.addEventListener('change', onChange);
        return () => mql.removeEventListener('change', onChange);
    }, []);

    return isMobile;
}

function NewcomersWidgetInner() {
    const queryClient = useQueryClient();
    const { newcomersOpen, setNewcomersOpen } = useViewStore();
    const isMobile = useIsMobile();

    const { data, isLoading, isError } = useQuery({
        queryKey: QUERY_KEY,
        queryFn: () => challengerApi.list(0, MAX_VISIBLE),
        refetchInterval: 5_000, // fallback polling if SSE dies
        staleTime: 60_000,
    });

    // SSE subscription — merges real-time arrivals into the cache
    useEffect(() => {
        const unsubscribe = createSSE<Challenger>(
            `${API_ORIGIN}/api/challenger/stream`,
            (newcomer) => {
                queryClient.setQueryData<ChallengersPage>(QUERY_KEY, (old) => {
                    if (!old) return old;
                    const exists = old.items.some((c) => c.id === newcomer.id);
                    if (exists) return old;
                    const merged = [newcomer, ...old.items];
                    return {
                        ...old,
                        items: filterNewcomers(merged),
                        totalCount: old.totalCount + 1,
                    };
                });
            },
        );
        return unsubscribe;
    }, [queryClient]);

    // A phone screen is too small for a permanent side panel — start collapsed.
    // Runs once on mount only: mobile browsers fire resize while scrolling and
    // when the keyboard opens, and the panel must not close behind the user.
    useEffect(() => {
        if (matchesMobile()) setNewcomersOpen(false);
    }, [setNewcomersOpen]);

    let body: ReactNode;
    if (isLoading) {
        body = <NewcomersSkeleton />;
    } else if (isError || !data) {
        body = <p className="p-4 text-sm text-rose-600">Couldn't load newcomers.</p>;
    } else {
        body = <NewcomersList items={filterNewcomers(data.items)} />;
    }

    const close = () => setNewcomersOpen(false);
    const open = () => setNewcomersOpen(true);

    if (isMobile) {
        return (
            <>
                {newcomersOpen && (
                    <div className="fixed inset-0 z-50 md:hidden">
                        <div
                            className="absolute inset-0 bg-slate-900/40"
                            onClick={close}
                            aria-hidden
                        />
                        <aside
                            role="dialog"
                            aria-modal="true"
                            aria-label="Newcomers"
                            className="absolute inset-y-0 right-0 flex w-80 max-w-[85vw] flex-col border-l border-slate-200 bg-white shadow-xl"
                        >
                            <NewcomersHeader onClose={close} />
                            <div className="flex-1 overflow-y-auto">{body}</div>
                        </aside>
                    </div>
                )}
                {!newcomersOpen && <NewcomersFab onOpen={open} />}
            </>
        );
    }

    return (
        <>
            <aside
                className={cn(
                    'fixed top-24 right-0 z-50 w-80 overflow-hidden rounded-l-xl border border-slate-200 bg-white shadow-lg',
                    'transition-[transform,visibility] duration-300 ease-in-out',
                    newcomersOpen ? 'visible translate-x-0' : 'invisible translate-x-full',
                )}
                aria-label="Newcomers"
                aria-hidden={!newcomersOpen}
                inert={!newcomersOpen}
            >
                <NewcomersHeader onClose={close} />
                {body}
            </aside>
            {!newcomersOpen && <NewcomersChip onOpen={open} />}
        </>
    );
}

function NewcomersHeader({ onClose }: { onClose: () => void }) {
    return (
        <header className="flex items-center justify-between border-b border-slate-200 bg-slate-50 px-4 py-3">
            <h2 className="flex items-center gap-2 text-sm font-semibold text-slate-700">
                <span className="relative flex h-2 w-2">
                    <span className="animate-ping absolute inline-flex h-full w-full rounded-full bg-emerald-400 opacity-75" />
                    <span className="relative inline-flex h-2 w-2 rounded-full bg-emerald-500" />
                </span>
                Newcomers
            </h2>
            <button
                type="button"
                onClick={onClose}
                aria-label="Hide newcomers"
                className="rounded-md p-1 text-slate-400 hover:bg-slate-200 hover:text-slate-600"
            >
                <ChevronRightIcon />
            </button>
        </header>
    );
}

function NewcomersChip({ onOpen }: { onOpen: () => void }) {
    return (
        <button
            type="button"
            onClick={onOpen}
            aria-label="Show newcomers"
            className="fixed top-24 right-0 z-40 flex items-center gap-2 rounded-l-xl border border-r-0 border-slate-200 bg-white px-3 py-2 text-sm font-semibold text-slate-700 shadow-lg hover:bg-slate-50"
        >
            <span className="h-2 w-2 rounded-full bg-emerald-500" />
            Newcomers
            <ChevronLeftIcon />
        </button>
    );
}

function NewcomersFab({ onOpen }: { onOpen: () => void }) {
    return (
        <button
            type="button"
            onClick={onOpen}
            aria-label="Show newcomers"
            className="fixed right-4 bottom-4 z-40 flex h-12 w-12 items-center justify-center rounded-full bg-emerald-600 text-white shadow-lg md:hidden"
        >
            <UsersIcon />
        </button>
    );
}

function NewcomersError() {
    const { newcomersOpen } = useViewStore();

    if (!newcomersOpen) return null;

    return (
        <aside
            className="fixed top-24 right-0 z-50 w-80 rounded-l-xl border border-rose-200 bg-white p-4 shadow-lg"
            aria-label="Newcomers"
        >
            <p className="text-sm text-rose-600">Couldn't load newcomers.</p>
        </aside>
    );
}

function ChevronRightIcon() {
    return (
        <svg
            className="h-4 w-4"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden
        >
            <path d="m9 18 6-6-6-6" />
        </svg>
    );
}

function ChevronLeftIcon() {
    return (
        <svg
            className="h-4 w-4"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden
        >
            <path d="m15 18-6-6 6-6" />
        </svg>
    );
}

function UsersIcon() {
    return (
        <svg
            className="h-5 w-5"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth="2"
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden
        >
            <path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2" />
            <circle cx="9" cy="7" r="4" />
            <path d="M22 21v-2a4 4 0 0 0-3-3.87" />
            <path d="M16 3.13a4 4 0 0 1 0 7.75" />
        </svg>
    );
}
