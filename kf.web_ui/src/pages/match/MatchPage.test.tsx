import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Link, MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { MatchState } from '@/entities/match';

const { getState, getHistory, createSSE } = vi.hoisted(() => ({
    getState: vi.fn(),
    getHistory: vi.fn(),
    createSSE: vi.fn(),
}));

vi.mock('@/entities/match', () => ({
    // The page renders the real Board, and the Board needs the board size at runtime.
    // Without it the mocked module hands back `undefined` and the grid renders empty.
    BOARD_SIZE: 20,
    matchApi: { getState, getHistory, streamUrl: (id: string) => `/api/match/${id}/stream` },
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

/**
 * Unmounts a page and takes it out of the list, so the cleanup in `afterEach`
 * does not unmount it a second time.
 */
async function unmountPage(root: ReturnType<typeof createRoot>) {
    await act(async () => {
        root.unmount();
    });

    const index = mountedRoots.indexOf(root);
    if (index >= 0) mountedRoots.splice(index, 1);
}

function fighter(name: string, x: number, y: number) {
    return {
        id: name,
        name,
        position: { x, y },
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
        // The two fighters stand on different squares, so the board is really drawn.
        fighter1: fighter('Alice', 1, 1),
        fighter2: fighter('Bob', 18, 18),
        bonuses: [],
    };
}

/**
 * The state of a match, with the fighters of the match id. Two matches have
 * different fighters, so a test can tell them apart on the board.
 */
function stateOf(matchId: string): MatchState {
    if (matchId === 'match-2') {
        return {
            ...baseState(),
            matchId,
            turnNumber: 11,
            fighter1: fighter('Carol', 2, 2),
            fighter2: fighter('Dave', 17, 17),
        };
    }

    return { ...baseState(), matchId };
}

type TestEvent = {
    eventType: string;
    description: string;
};

/**
 * A frame of the stream: the events of one turn plus the snapshot after it.
 */
function frameOf(
    matchId: string,
    turnNumber: number,
    events: TestEvent[] = [],
    state: MatchState = stateOf(matchId),
) {
    return {
        matchId,
        kind: 'turn' as const,
        turnNumber,
        events: events.map((event) => ({ ...event, subjectId: null, position: null, value: null })),
        state: { ...state, turnNumber },
    };
}

/**
 * Hands out the delivery callback of every stream the page opens.
 */
function trackStreams() {
    const deliveries = new Map<string, (data: unknown) => void>();
    const unsubscribes: Array<ReturnType<typeof vi.fn>> = [];

    createSSE.mockImplementation((url: string, onMessage: (data: unknown) => void) => {
        const matchId = /\/api\/match\/([^/]+)\/stream/.exec(url)?.[1];
        if (matchId) deliveries.set(matchId, onMessage);

        const unsubscribe = vi.fn();
        unsubscribes.push(unsubscribe);
        return unsubscribe;
    });

    return { deliveries, unsubscribes };
}

describe('MatchPage', () => {
    beforeEach(() => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        getState.mockReset();
        getHistory.mockReset();
        getHistory.mockResolvedValue([]);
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

        // Both fighters are on the board, each on its own square.
        expect(container.querySelector('[data-cell="1,1"] [data-token="Alice"]')).not.toBeNull();
        expect(container.querySelector('[data-cell="18,18"] [data-token="Bob"]')).not.toBeNull();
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

    it('shows the winner and loser when a match finishes while open', async () => {
        const initial = baseState();
        getState.mockResolvedValue(initial);
        const { deliveries } = trackStreams();

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            await vi.waitFor(() => expect(container.textContent).toContain('Alice'));
        });

        await act(async () => {
            deliveries.get('match-1')?.(frameOf('match-1', 8, [], {
                ...initial,
                status: 'Finished',
                winner: 'Fighter1',
                fighter2: { ...initial.fighter2, hitPoints: 0, isAlive: false },
            }));
        });

        await act(async () => {
            await vi.waitFor(() => expect(container.querySelector('[data-testid="match-result-splash"]')).not.toBeNull());
        });

        expect(container.textContent).toContain('Alice wins!');
        expect(container.textContent).toContain('Winner');
        expect(container.textContent).toContain('Loser');
        expect(container.textContent).toContain('Bob');
    });

    it('does not show the result splash when opening a finished match from history', async () => {
        getState.mockResolvedValue({ ...baseState(), status: 'Finished' });
        getHistory.mockResolvedValue([
            frameOf('match-1', 7, [{ eventType: 'Moved', description: 'final history event' }]),
        ]);

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            await vi.waitFor(() => expect(container.textContent).toContain('final history event'));
        });

        expect(container.querySelector('[data-testid="match-result-splash"]')).toBeNull();
        expect(container.textContent).toContain('Events');
        expect(container.querySelector('[role="img"]')).not.toBeNull();
    });

    it('replays recorded positions, health, and events and stops on the final turn', async () => {
        const first = { ...baseState(), fighter1: { ...fighter('Alice', 2, 2), hitPoints: 2 } };
        const last = { ...baseState(), status: 'Finished', turnNumber: 8 };
        getState.mockResolvedValue(last);
        getHistory.mockResolvedValue([
            frameOf('match-1', 7, [{ eventType: 'Moved', description: 'first replay event' }], first),
            frameOf('match-1', 8, [{ eventType: 'Moved', description: 'last replay event' }], last),
        ]);
        const { container } = await renderPage('/match/match-1');
        await act(async () => {
            await vi.waitFor(() => expect(container.textContent).toContain('last replay event'));
        });
        const hud = container.querySelector('[data-fighter="Alice"]')!;
        const board = container.querySelector('[aria-label^="Battlefield:"]')!;
        expect(hud.compareDocumentPosition(board) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
        const replay = container.querySelector('[aria-label="Replay controls"]')!;
        expect(board.compareDocumentPosition(replay) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
        const play = () => Array.from(container.querySelectorAll('button')).find(button => button.textContent === 'Play');
        vi.useFakeTimers();
        try {
            await act(async () => { play()!.click(); });
            expect(hud.textContent).toContain('2/3');
            expect(board.querySelector('[data-cell="2,2"] [data-token]')).not.toBeNull();
            expect(container.textContent).not.toContain('last replay event');
            await act(async () => { await vi.advanceTimersByTimeAsync(500); });
            expect(hud.textContent).toContain('3/3');
            expect(container.textContent).toContain('last replay event');
            expect(play()).toBeDefined();
        } finally {
            vi.useRealTimers();
        }
    });

    it('limits the result splash to the playing field', async () => {
        getState.mockResolvedValue(baseState());
        const { deliveries } = trackStreams();

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            await vi.waitFor(() => expect(container.textContent).toContain('Alice'));
        });

        await act(async () => {
            deliveries.get('match-1')?.(frameOf('match-1', 8, [], { ...baseState(), status: 'Finished' }));
        });

        await act(async () => {
            await vi.waitFor(() => expect(container.querySelector('[data-testid="match-result-splash"]')).not.toBeNull());
        });

        const splash = container.querySelector('[data-testid="match-result-splash"]');
        const field = splash?.parentElement;

        expect(splash?.className).toContain('absolute');
        expect(splash?.className).not.toContain('fixed');
        expect(field?.querySelector('[role="img"]')).not.toBeNull();
        expect(field?.textContent).not.toContain('Events');
    });

    it('loads the complete history for a finished match, newest events first', async () => {
        getState.mockResolvedValue({ ...baseState(), status: 'Finished' });
        getHistory.mockResolvedValue([
            frameOf('match-1', 1, [{ eventType: 'Moved', description: 'old event' }]),
            frameOf('match-1', 2, Array.from({ length: 101 }, (_, index) => ({
                eventType: 'Moved', description: `history event ${index}`,
            }))),
        ]);

        const { container } = await renderPage('/match/match-1');
        await act(async () => {
            await vi.waitFor(() => expect(container.textContent).toContain('old event'));
        });
        expect(getHistory).toHaveBeenCalledWith('match-1');
        const items = container.querySelectorAll('li');
        expect(items).toHaveLength(102);
        expect(items[0].textContent).toContain('history event 100');
        expect(items[101].textContent).toContain('old event');
    });

    it('loads history when a live match finishes and handles errors with retry', async () => {
        getState.mockResolvedValue(baseState());
        getHistory.mockRejectedValueOnce(new Error('unavailable')).mockResolvedValueOnce([]);
        const { deliveries } = trackStreams();
        const { container } = await renderPage('/match/match-1');
        expect(getHistory).not.toHaveBeenCalled();

        await act(async () => {
            deliveries.get('match-1')?.(frameOf('match-1', 8, [], { ...baseState(), status: 'Finished' }));
        });
        await act(async () => {
            await vi.waitFor(() => expect(container.textContent).toContain('Match history could not be loaded.'));
        });
        await act(async () => {
            container.querySelector<HTMLButtonElement>('button[aria-label="Retry"]')?.click();
            await vi.waitFor(() => expect(getHistory).toHaveBeenCalledTimes(2));
        });
        await act(async () => {
            await vi.waitFor(() => expect(container.textContent).not.toContain('Match history could not be loaded.'));
        });
        expect(container.textContent).toContain('No events yet.');
    });

    it('renders the frame the stream delivers', async () => {
        getState.mockResolvedValue(baseState());

        const frame = frameOf('match-1', 42, [
            { eventType: 'Moved', description: 'Alice moved to (2, 1)' },
        ]);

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

    it('renders the stream snapshot while the stream is ahead of the poll', async () => {
        // The poll is behind: it reports turn 7.
        getState.mockResolvedValue(baseState());

        const { deliveries } = trackStreams();

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            deliveries.get('match-1')?.(frameOf('match-1', 42));
        });

        expect(container.textContent).toContain('Turn 42');
    });

    it('falls back to the polled snapshot when the stream stops delivering', async () => {
        // The poll is ahead of the last frame the stream delivered.
        getState.mockResolvedValue({ ...baseState(), turnNumber: 20 });

        const { deliveries } = trackStreams();

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            deliveries.get('match-1')?.(frameOf('match-1', 5));
        });

        // The stream froze on turn 5, the poll is further along: the board follows
        // the poll instead of staying frozen.
        expect(container.textContent).toContain('Turn 20');
    });

    it('keeps the events of every turn, newest first', async () => {
        getState.mockResolvedValue(baseState());

        const { deliveries } = trackStreams();

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            deliveries.get('match-1')?.(
                frameOf('match-1', 41, [{ eventType: 'Moved', description: 'Alice moved to (2, 1)' }]),
            );
        });

        await act(async () => {
            deliveries.get('match-1')?.(
                frameOf('match-1', 42, [{ eventType: 'Moved', description: 'Bob moved to (3, 3)' }]),
            );
        });

        // Both turns are still in the feed...
        expect(container.textContent).toContain('Alice moved to (2, 1)');
        expect(container.textContent).toContain('Bob moved to (3, 3)');

        // ...and the newer one comes first.
        const newer = container.textContent?.indexOf('Bob moved to (3, 3)') ?? -1;
        const older = container.textContent?.indexOf('Alice moved to (2, 1)') ?? -1;

        expect(newer).toBeGreaterThanOrEqual(0);
        expect(older).toBeGreaterThan(newer);
    });

    it('lists the events of one turn newest first', async () => {
        getState.mockResolvedValue(baseState());

        const { deliveries } = trackStreams();

        const { container } = await renderPage('/match/match-1');

        // The engine reports the events of a turn in chronological order.
        await act(async () => {
            deliveries.get('match-1')?.(
                frameOf('match-1', 42, [
                    { eventType: 'Moved', description: 'Alice moved to (2, 1)' },
                    { eventType: 'FighterDamaged', description: 'Bob took 1 damage' },
                ]),
            );
        });

        const newer = container.textContent?.indexOf('Bob took 1 damage') ?? -1;
        const older = container.textContent?.indexOf('Alice moved to (2, 1)') ?? -1;

        expect(newer).toBeGreaterThanOrEqual(0);
        expect(older).toBeGreaterThan(newer);
    });

    it('caps the feed at the limit', async () => {
        getState.mockResolvedValue(baseState());

        const { deliveries } = trackStreams();

        const { container } = await renderPage('/match/match-1');

        // More events than the feed keeps.
        const events = Array.from({ length: 150 }, (_, index) => ({
            eventType: 'Moved',
            description: `event ${index}`,
        }));

        await act(async () => {
            deliveries.get('match-1')?.(frameOf('match-1', 42, events));
        });

        const items = container.querySelectorAll('li');

        expect(items).toHaveLength(100);

        // The newest events are the ones that are kept.
        expect(items[0].textContent).toContain('event 149');
        expect(items[99].textContent).toContain('event 50');
    });

    it('drops the story of the previous match when the route changes', async () => {
        getState.mockImplementation((id: string) => Promise.resolve(stateOf(id)));

        const { deliveries } = trackStreams();

        const { container } = await renderPage('/match/match-1');

        await act(async () => {
            deliveries.get('match-1')?.(
                frameOf('match-1', 42, [{ eventType: 'Moved', description: 'the first match moved' }]),
            );
        });

        expect(container.textContent).toContain('the first match moved');
        expect(container.textContent).toContain('Alice');

        // React Router keeps the component alive when only the parameter changes.
        await act(async () => {
            container.querySelector<HTMLAnchorElement>(OTHER_MATCH_LINK)?.click();
        });

        // The board follows the route immediately: the previous match's fighters
        // are gone before the new match's first frame arrives.
        await act(async () => {
            await vi.waitFor(() => {
                expect(container.textContent).toContain('Carol');
            });
        });

        expect(container.textContent).not.toContain('Alice');
        expect(container.textContent).not.toContain('the first match moved');

        await act(async () => {
            deliveries.get('match-2')?.(
                frameOf('match-2', 50, [{ eventType: 'Moved', description: 'the second match moved' }]),
            );
        });

        // The events of the previous match are gone...
        expect(container.textContent).not.toContain('the first match moved');
        expect(container.textContent).toContain('the second match moved');

        // ...and so is everything the previous match put on the board.
        expect(container.textContent).not.toContain('Alice');
        expect(container.textContent).not.toContain('Turn 42');
        expect(container.textContent).toContain('Carol');
        expect(container.textContent).toContain('Turn 50');
    });

    it('closes the stream when the match changes and when the page unmounts', async () => {
        getState.mockImplementation((id: string) => Promise.resolve(stateOf(id)));

        const { unsubscribes } = trackStreams();

        const { container, root } = await renderPage('/match/match-1');

        expect(unsubscribes).toHaveLength(1);

        // A different match closes the stream of the old one and opens a new one.
        await act(async () => {
            container.querySelector<HTMLAnchorElement>(OTHER_MATCH_LINK)?.click();
        });

        expect(unsubscribes).toHaveLength(2);
        expect(unsubscribes[0]).toHaveBeenCalledTimes(1);
        expect(unsubscribes[1]).not.toHaveBeenCalled();

        // Unmounting the page closes the stream that is still open.
        await unmountPage(root);

        expect(unsubscribes[1]).toHaveBeenCalledTimes(1);
    });
});
