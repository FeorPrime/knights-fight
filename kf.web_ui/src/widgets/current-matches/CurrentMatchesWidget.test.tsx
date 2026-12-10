import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { CurrentMatchesWidget, WatchMatchesWidget } from './CurrentMatchesWidget';
import { ChallengerWatchPage, MatchPage } from '@/pages/match/MatchPage';

vi.mock('@/widgets/match', () => ({
    MatchView: ({ matchId, onMatchEnded }: { matchId: string; onMatchEnded?: (id: string) => void }) => (
        <button onClick={() => onMatchEnded?.(matchId)}>Viewing {matchId}</button>
    ),
}));

const matches = Array.from({ length: 11 }, (_, i) => ({
    id: String(i), challenger1: `Fighter ${i}`, challenger2: 'Opponent', status: 'Finished', startedAt: '',
}));
const liveMatches = matches.slice(0, 2).map((match) => ({ ...match, status: 'InProgress' }));

describe('match views', () => {
    afterEach(() => { vi.useRealTimers(); vi.unstubAllGlobals(); document.body.innerHTML = ''; });

    it('paginates completed matches only', async () => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const client = new QueryClient();
        client.setQueryData(['matches'], [...matches, { ...matches[0], id: 'live', challenger1: 'Live fighter', status: 'InProgress' }]);
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(<QueryClientProvider client={client}><MemoryRouter><CurrentMatchesWidget /></MemoryRouter></QueryClientProvider>));
        expect(container.querySelectorAll('a')).toHaveLength(10);
        await act(async () => container.querySelectorAll<HTMLButtonElement>('nav button')[1].click());
        expect(container.querySelectorAll('a')).toHaveLength(1);
        expect(container.textContent).toContain('Fighter 10');
        expect(container.textContent).not.toContain('Live fighter');
        await act(async () => root.unmount());
        client.clear();
    });

    it.each([false, true])('opens a live match after selecting Watch random (wait first: %s)', async (waitFirst) => {
        let deliver: ((matches: unknown) => void) | undefined;
        const close = vi.fn();
        vi.stubGlobal('EventSource', class {
            onmessage: ((event: { data: string }) => void) | null = null;
            close = close;
            constructor() {
                deliver = (snapshot) => this.onmessage?.({ data: JSON.stringify(snapshot) });
            }
        });
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const client = new QueryClient();
        client.setQueryData(['matches'], matches);
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(
            <QueryClientProvider client={client}>
                <MemoryRouter>
                    <Routes>
                        <Route path="/" element={<WatchMatchesWidget />} />
                        <Route path="/match/:matchId" element={<MatchPage />} />
                    </Routes>
                </MemoryRouter>
            </QueryClientProvider>,
        ));
        await act(async () => deliver?.([]));
        expect(container.querySelector('h2')?.textContent).toBe('Recent results');
        expect(container.querySelector('a[href="/match/0"]')?.textContent).toContain('Watch replay');
        const random = Array.from(container.querySelectorAll('button')).find(button => button.textContent === 'Watch random');
        expect(random).toBeDefined();
        if (waitFirst) {
            await act(async () => random?.click());
            expect(container.textContent).toContain('Waiting for a live match');
            await act(async () => random?.click());
            expect(container.textContent).not.toContain('Waiting for a live match');
            await act(async () => random?.click());
            await act(async () => deliver?.(liveMatches));
        } else {
            await act(async () => deliver?.(liveMatches));
            expect(container.querySelector('h2')?.textContent).toBe('Live matches');
            expect(container.querySelector('a[href="/match/0"]')?.textContent).toContain('Watch match');
            await act(async () => random?.click());
        }
        expect(container.textContent).toMatch(/Viewing [01]/);
        expect(close).toHaveBeenCalled();
        await act(async () => root.unmount());
        client.clear();
    });

    it('rotates five seconds after a match ends and waits when there is no alternative', async () => {
        vi.useFakeTimers();
        let deliver: ((matches: unknown) => void) | undefined;
        vi.stubGlobal('EventSource', class {
            onmessage: ((event: { data: string }) => void) | null = null;
            close() {}
            constructor() {
                deliver = (snapshot) => this.onmessage?.({ data: JSON.stringify(snapshot) });
            }
        });
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const client = new QueryClient();
        client.setQueryData(['matches'], liveMatches);
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(
            <QueryClientProvider client={client}>
                <MemoryRouter initialEntries={[{ pathname: '/match/0', state: { watchRandom: true } }]}>
                    <Routes><Route path="/match/:matchId" element={<MatchPage />} /></Routes>
                </MemoryRouter>
            </QueryClientProvider>,
        ));
        await act(async () => vi.advanceTimersByTime(10_000));
        expect(container.textContent).toContain('Viewing 0');
        await act(async () => container.querySelector('button')?.click());
        await act(async () => vi.advanceTimersByTime(4_999));
        expect(container.textContent).toContain('Viewing 0');
        const viewer = container.querySelector('button');
        await act(async () => vi.advanceTimersByTime(1));
        expect(container.textContent).toContain('Viewing 1');
        expect(container.querySelector('button')).toBe(viewer);
        await act(async () => deliver?.([liveMatches[1]]));
        await act(async () => container.querySelector('button')?.click());
        await act(async () => vi.advanceTimersByTime(5_000));
        expect(container.textContent).toContain('Viewing 1');
        await act(async () => deliver?.(liveMatches));
        expect(container.textContent).toContain('Viewing 0');
        await act(async () => root.unmount());
        client.clear();
    });

    it('waits for the chosen challenger and follows their next match', async () => {
        let deliver: ((matches: unknown) => void) | undefined;
        vi.stubGlobal('EventSource', class {
            onmessage: ((event: { data: string }) => void) | null = null;
            close() {}
            constructor() {
                deliver = snapshot => this.onmessage?.({ data: JSON.stringify(snapshot) });
            }
        });
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const client = new QueryClient();
        client.setQueryData(['matches'], [liveMatches[1]]);
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(
            <QueryClientProvider client={client}>
                <MemoryRouter initialEntries={['/watch/challenger?name=Fighter+0']}>
                    <ChallengerWatchPage />
                </MemoryRouter>
            </QueryClientProvider>,
        ));
        expect(container.textContent).toContain('Waiting for their next live match');
        await act(async () => deliver?.(liveMatches));
        expect(container.textContent).toContain('Viewing 0');
        await act(async () => container.querySelector('button')?.click());
        expect(container.textContent).toContain('Waiting for their next live match');
        await act(async () => deliver?.([liveMatches[1], {
            ...liveMatches[0], id: '4ffa', challenger1: 'Other', fighters: [{ name: 'Fighter 0' }],
        }]));
        expect(container.textContent).toContain('Viewing 4ffa');
        await act(async () => root.unmount());
        client.clear();
    });
});
