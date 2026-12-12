import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { CurrentMatchesWidget } from './CurrentMatchesWidget';
import { ChallengerWatchPage, MatchPage } from '@/pages/match/MatchPage';
import { WatchBackLink } from '@/shared/ui/WatchLink';
import { RandomWatchPage } from '@/pages/match/RandomWatchPage';

vi.mock('@/widgets/match', () => ({
    MatchView: ({ matchId, onMatchEnded, onLiveMatchEnded }: {
        matchId: string;
        onMatchEnded?: (id: string) => void;
        onLiveMatchEnded?: (id: string) => void;
    }) => (
        <button onClick={() => (onMatchEnded ?? onLiveMatchEnded)?.(matchId)}>Viewing {matchId}</button>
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

    it('returns from a replay to the filtered page of recent results', async () => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const client = new QueryClient();
        client.setQueryData(['matches'], matches);
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(<QueryClientProvider client={client}>
            <MemoryRouter initialEntries={['/?queue=ranked&page=1']}>
                <Routes>
                    <Route path="/" element={<CurrentMatchesWidget />} />
                    <Route path="/match/:matchId" element={<WatchBackLink />} />
                </Routes>
            </MemoryRouter>
        </QueryClientProvider>));

        await act(async () => container.querySelector<HTMLAnchorElement>('a[href="/match/10"]')?.click());
        const back = container.querySelector('a')!;
        expect(back.getAttribute('href')).toBe('/?queue=ranked&page=1');
        await act(async () => back.click());
        expect(container.textContent).toContain('Page 2 of 2');
        expect(container.querySelectorAll('select')[1].value).toBe('ranked');

        await act(async () => root.unmount());
        client.clear();
    });

    it('filters random broadcasts by player, queue and live or replay', async () => {
        vi.stubGlobal('EventSource', class { close() {} });
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const client = new QueryClient();
        const roster = ['Alice', 'Bob', 'Carol', 'Drew'].map(name => ({ id: name, name }));
        client.setQueryData(['matches'], [
            liveMatches[0],
            { ...liveMatches[1], id: 'live-ffa', fighters: roster, isUnranked: true },
            { ...matches[0], id: 'replay-ffa', fighters: roster, isUnranked: true },
        ]);
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(<QueryClientProvider client={client}>
            <MemoryRouter initialEntries={['/watch/random?player=Drew&queue=4ffa&kind=replay']}>
                <RandomWatchPage />
            </MemoryRouter>
        </QueryClientProvider>));
        await vi.waitFor(() => expect(container.textContent).toContain('Viewing replay-ffa'));
        await act(async () => {
            const kind = container.querySelector('select')!;
            kind.value = 'live';
            kind.dispatchEvent(new Event('change', { bubbles: true }));
        });
        await vi.waitFor(() => expect(container.textContent).toContain('Viewing live-ffa'));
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
        client.setQueryData(['matches'], [liveMatches[0]]);
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(
            <QueryClientProvider client={client}>
                <MemoryRouter initialEntries={['/watch/random']}>
                    <RandomWatchPage />
                </MemoryRouter>
            </QueryClientProvider>,
        ));
        await act(async () => vi.advanceTimersByTime(1));
        expect(container.textContent).toContain('Viewing 0');
        await act(async () => deliver?.(liveMatches));
        await act(async () => Array.from(container.querySelectorAll('button')).find(button => button.textContent?.startsWith('Viewing'))?.click());
        await act(async () => vi.advanceTimersByTime(4_999));
        expect(container.textContent).toContain('Viewing 0');
        await act(async () => vi.advanceTimersByTime(1));
        await act(async () => vi.advanceTimersByTime(1));
        expect(container.textContent).toContain('Viewing 1');
        await act(async () => deliver?.([liveMatches[1]]));
        await act(async () => Array.from(container.querySelectorAll('button')).find(button => button.textContent?.startsWith('Viewing'))?.click());
        await act(async () => vi.advanceTimersByTime(5_000));
        expect(container.textContent).toContain('Viewing 1');
        await act(async () => deliver?.(liveMatches));
        await act(async () => vi.advanceTimersByTime(1));
        expect(container.textContent).toContain('Viewing 0');
        await act(async () => root.unmount());
        client.clear();
    });

    it('advances a directly opened live match after five seconds and keeps the return location', async () => {
        vi.useFakeTimers();
        vi.stubGlobal('EventSource', class { close() {} });
        const client = new QueryClient();
        client.setQueryData(['matches'], liveMatches);
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(<QueryClientProvider client={client}>
            <MemoryRouter initialEntries={['/lobby', { pathname: '/match/0', state: { watchFrom: '/lobby' } }]}>
                <Routes>
                    <Route path="/lobby" element={<p>Lobby screen</p>} />
                    <Route path="/match/:matchId" element={<><WatchBackLink /><MatchPage /></>} />
                </Routes>
            </MemoryRouter>
        </QueryClientProvider>));
        await act(async () => container.querySelector('button')?.click());
        await act(async () => vi.advanceTimersByTime(4_999));
        expect(container.textContent).toContain('Viewing 0');
        await act(async () => vi.advanceTimersByTime(1));
        expect(container.textContent).toContain('Viewing 1');
        await act(async () => container.querySelector('a')?.click());
        expect(container.textContent).toContain('Lobby screen');
        await act(async () => root.unmount());
        client.clear();
    });

    it('waits five seconds before following the challenger into their next match', async () => {
        vi.useFakeTimers();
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
        await act(async () => Array.from(container.querySelectorAll('button')).find(button => button.textContent?.startsWith('Viewing'))?.click());
        expect(container.textContent).toContain('Waiting for their next live match');
        await act(async () => deliver?.([liveMatches[1], {
            ...liveMatches[0], id: '4ffa', challenger1: 'Other', fighters: [{ name: 'Fighter 0' }],
        }]));
        await act(async () => vi.advanceTimersByTime(4_999));
        expect(container.textContent).toContain('Viewing 0');
        await act(async () => vi.advanceTimersByTime(1));
        expect(container.textContent).toContain('Viewing 4ffa');
        await act(async () => root.unmount());
        client.clear();
    });
});
