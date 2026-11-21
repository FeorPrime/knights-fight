import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Link, MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { MatchState } from '@/entities/match';

const { getState, createSSE } = vi.hoisted(() => ({
    getState: vi.fn(),
    createSSE: vi.fn(),
}));

vi.mock('@/entities/match', () => ({
    // The page renders the real Board, and the Board needs the board size at runtime.
    // Without it the mocked module hands back `undefined` and the grid renders empty.
    BOARD_SIZE: 20,
    matchApi: { getState, streamUrl: (id: string) => `/api/match/${id}/stream` },
}));

vi.mock('@/shared/lib/sse', () => ({
    createSSE: (...args: unknown[]) => createSSE(...args),
}));

import { MatchPage } from './MatchPage';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

/**
 * The roots are kept so that every test can unmount its page. An unmounted page
 * stops polling, and a page left mounted keeps its 2s interval alive - which
 * would fire into the next test's mock.
 */
const mountedRoots: ReturnType<typeof createRoot>[] = [];

/**
 * React Router reuses the component when only the route parameter changes, so
 * the test navigates with a link instead of remounting the page.
 */
const OTHER_MATCH_LINK = '[data-testid="go-to-other-match"]';

function Navigator() {
    return (
        <Link data-testid="go-to-other-match" to="/match/match-2">
            other match
        </Link>
    );
}

async function renderPage(path: string) {
    const container = document.createElement('div');
    document.body.appendChild(container);

    const root = createRoot(container);
    mountedRoots.push(root);
    const queryClient = new QueryClient({
        defaultOptions: { queries: { retry: false, gcTime: 0 } },
    });

    await act(async () => {
        root.render(
            <QueryClientProvider client={queryClient}>
                <MemoryRouter initialEntries={[path]}>
                    <Navigator />
                    <Routes>
                        <Route path="/match/:matchId" element={<MatchPage />} />
                    </Routes>
                </MemoryRouter>
            </QueryClientProvider>,
        );
    });

    return { container, root };
}

function fighter(name: string) {
    return {
        id: name,
        name,
        position: { x: 1, y: 1 },
        direction: 'East',
        hitPoints: 3,
        maxHitPoints: 3,
        isAlive: true,
        isShieldActive: false,
        mainWeapon: 'Sword',
        offhandItem: 'Shield',
        activeBonuses: [],
        bufferedMovesCount: 0,
    };
}

function baseState(): MatchState {
    return {
        matchId: 'match-1',
        status: 'InProgress',
        winner: 'None',
        turnNumber: 7,
        boundsMin: { x: 0, y: 0 },
        boundsMax: { x: 19, y: 19 },
        fighter1: fighter('Alice'),
        fighter2: fighter('Bob'),
        bonuses: [],
    };
}

describe('MatchPage', () => {
    beforeEach(() => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        getState.mockReset();
        createSSE.mockReset();
        // The page unsubscribes from the stream when it unmounts, so the mock
        // has to hand back a function even when the test does not care.
        createSSE.mockImplementation(() => () => undefined);
    });

    afterEach(async () => {
        await act(async () => {
            mountedRoots.splice(0).forEach((root) => root.unmount());
        });
        document.body.innerHTML = '';
    });

    it('reads the match id from the route and shows the two fighters', async () => {
        getState.mockResolvedValue(baseState());

        const { container } = await renderPage('/match/match-1');

        // The query resolves asynchronously and React Query notifies its observers
        // on a macrotask, so wait for the fighters to show up instead of flushing
        // a fixed number of microtasks.
        await act(async () => {
            await vi.waitFor(() => {
                expect(container.textContent).toContain('Alice');
            });
        });

        expect(getState).toHaveBeenCalledWith('match-1');
        expect(container.textContent).toContain('Alice');
        expect(container.textContent).toContain('Bob');
    });

    it('stops polling once the match state cannot be loaded', async () => {
        getState.mockRejectedValue(new Error('Not found'));

        const { container } = await renderPage('/match/missing');

        await act(async () => {
            await vi.waitFor(() => {
                expect(container.textContent).toContain('This match could not be loaded.');
            });
        });

        const callsWhenTheRequestFailed = getState.mock.calls.length;

        // The poll interval is 2s - a dead match id must not keep failing forever.
        await act(async () => {
            await new Promise((resolve) => setTimeout(resolve, 2_500));
        });

        expect(getState.mock.calls.length).toBe(callsWhenTheRequestFailed);
    });

    it('stops polling once the match is finished', async () => {
        const finished = { ...baseState(), status: 'Finished' };
        getState.mockResolvedValue(finished);

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            await vi.waitFor(() => {
                expect(container.textContent).toContain('Alice');
            });
        });

        const callsWhenTheMatchEnded = getState.mock.calls.length;

        // The poll interval is 2s - a finished match must not keep being polled.
        await act(async () => {
            await new Promise((resolve) => setTimeout(resolve, 2_500));
        });

        expect(getState.mock.calls.length).toBe(callsWhenTheMatchEnded);
    });

    it('renders the frame the stream delivers', async () => {
        getState.mockResolvedValue(baseState());

        const frame = {
            matchId: 'match-1',
            kind: 'turn',
            turnNumber: 42,
            events: [
                {
                    eventType: 'Moved',
                    description: 'Alice moved to (2, 1)',
                    subjectId: 'Alice',
                    position: { x: 2, y: 1 },
                    value: 1,
                },
            ],
            state: { ...baseState(), turnNumber: 42 },
        };

        let deliver: ((data: unknown) => void) | undefined;
        createSSE.mockImplementation((_url: string, onMessage: (data: unknown) => void) => {
            deliver = onMessage;
            return () => undefined;
        });

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            deliver?.(frame);
        });

        expect(container.textContent).toContain('Alice moved to (2, 1)');
        expect(container.textContent).toContain('42');

        // The stream URL is built from the route parameter.
        expect(createSSE).toHaveBeenCalledWith(
            expect.stringContaining('/api/match/match-1/stream'),
            expect.any(Function),
        );
    });

    it('drops the story of the previous match when the route changes', async () => {
        getState.mockImplementation((id: string) =>
            Promise.resolve({ ...baseState(), matchId: id }),
        );

        // Every stream of every match keeps its own delivery callback.
        const deliveries = new Map<string, (data: unknown) => void>();
        createSSE.mockImplementation((url: string, onMessage: (data: unknown) => void) => {
            const matchId = /\/api\/match\/([^/]+)\/stream/.exec(url)?.[1];
            if (matchId) deliveries.set(matchId, onMessage);
            return () => undefined;
        });

        const frameFor = (matchId: string, description: string) => ({
            matchId,
            kind: 'turn',
            turnNumber: 42,
            events: [{ eventType: 'Moved', description, subjectId: 'Alice', position: null, value: 1 }],
            state: { ...baseState(), matchId, turnNumber: 42 },
        });

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            deliveries.get('match-1')?.(frameFor('match-1', 'Alice moved to (2, 1)'));
        });

        expect(container.textContent).toContain('Alice moved to (2, 1)');

        // React Router keeps the component alive when only the parameter changes.
        await act(async () => {
            container.querySelector<HTMLAnchorElement>(OTHER_MATCH_LINK)?.click();
        });

        await act(async () => {
            deliveries.get('match-2')?.(frameFor('match-2', 'Bob moved to (3, 3)'));
        });

        expect(container.textContent).not.toContain('Alice moved to (2, 1)');
        expect(container.textContent).toContain('Bob moved to (3, 3)');
    });
});
