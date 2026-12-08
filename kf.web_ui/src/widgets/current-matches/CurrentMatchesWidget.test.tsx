import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { CurrentMatchesWidget, LiveMatchesWidget } from './CurrentMatchesWidget';

const matches = Array.from({ length: 11 }, (_, i) => ({
    id: String(i), challenger1: `Fighter ${i}`, challenger2: 'Opponent', status: 'Finished', startedAt: '',
}));
const liveMatches = matches.slice(0, 2).map((match) => ({ ...match, status: 'InProgress' }));

function state(id: string, turnNumber = 1) {
    const fighter = (name: string, x: number) => ({
        id: name, name, position: { x, y: 0 }, direction: 'East', hitPoints: 3, maxHitPoints: 3,
        isAlive: true, isShieldActive: false, mainWeapon: 'Sword', offhandItem: 'Shield',
        activeBonuses: [], bufferedMovesCount: 0,
    });
    return { matchId: id, status: 'InProgress', winner: '', turnNumber, boundsMin: { x: 0, y: 0 },
        boundsMax: { x: 19, y: 19 }, fighter1: fighter(`Fighter ${id}`, 0), fighter2: fighter('Opponent', 1), bonuses: [] };
}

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

    it('replaces live snapshots and closes the stream', async () => {
        let source: FakeEventSource;
        class FakeEventSource {
            url: string;
            onmessage: ((event: { data: string }) => void) | null = null;
            onerror: (() => void) | null = null;
            close = vi.fn();
            constructor(url: string) { this.url = url; source = this; }
        }
        vi.stubGlobal('EventSource', FakeEventSource);
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(<MemoryRouter><LiveMatchesWidget /></MemoryRouter>));
        expect(source!.url).toContain('/api/match/stream');
        await act(async () => source.onmessage?.({ data: JSON.stringify(liveMatches) }));
        expect(container.querySelectorAll('a')).toHaveLength(2);
        await act(async () => source.onmessage?.({ data: '[]' }));
        expect(container.textContent).toContain('No live matches.');
        await act(async () => root.unmount());
        expect(source!.close).toHaveBeenCalled();
    });

    it('shows the finished result for four seconds before switching random live matches', async () => {
        vi.useFakeTimers();
        vi.stubGlobal('fetch', vi.fn(async () => new Response('[]', { status: 200 })));
        const sources: Record<string, FakeEventSource> = {};
        class FakeEventSource {
            onmessage: ((event: { data: string }) => void) | null = null;
            onerror: (() => void) | null = null;
            close = vi.fn();
            constructor(url: string) { sources[url] = this; }
            deliver(data: unknown) { this.onmessage?.({ data: JSON.stringify(data) }); }
        }
        vi.stubGlobal('EventSource', FakeEventSource);
        const random = vi.spyOn(Math, 'random').mockReturnValue(0);
        const client = new QueryClient();
        client.setQueryData(['match', '0'], state('0'));
        client.setQueryData(['match', '1'], state('1'));
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(<QueryClientProvider client={client}><MemoryRouter><LiveMatchesWidget random /></MemoryRouter></QueryClientProvider>));
        const listStream = sources['http://localhost:5000/api/match/stream'] ?? sources['/api/match/stream'];
        await act(async () => listStream.deliver(liveMatches));
        expect(container.textContent).toContain('Fighter 0');
        expect(container.querySelector('[data-testid="match-3d-scene"]')).toBeNull();
        const firstStream = Object.values(sources).find((s) => s !== listStream)!;
        await act(async () => firstStream.deliver({ matchId: '0', kind: 'turn', turnNumber: 2, events: [], state: state('0', 2) }));
        expect(container.textContent).toContain('Turn 2');

        const finishedState = {
            ...state('0', 3),
            status: 'Finished',
            winner: 'Fighter1',
            fighter2: { ...state('0').fighter2, hitPoints: 0, isAlive: false },
        };
        await act(async () => {
            listStream.deliver(liveMatches.slice(1));
            firstStream.deliver({ matchId: '0', kind: 'turn', turnNumber: 3, events: [], state: finishedState });
        });
        expect(container.textContent).toContain('Fighter 0 wins!');
        expect(container.textContent).toContain('Loser');
        expect(container.textContent).toContain('Opponent');
        expect(firstStream.close).not.toHaveBeenCalled();

        await act(async () => { await vi.advanceTimersByTimeAsync(3_999); });
        expect(container.textContent).toContain('Fighter 0 wins!');
        expect(container.textContent).not.toContain('Fighter 1');

        await act(async () => { await vi.advanceTimersByTimeAsync(1); });
        expect(container.textContent).toContain('Fighter 1');
        expect(container.querySelector('[aria-label^="Battlefield:"]')).not.toBeNull();
        expect(container.querySelector('[data-testid="match-result-splash"]')).toBeNull();
        expect(firstStream.close).toHaveBeenCalled();
        await act(async () => listStream.deliver([]));
        expect(container.textContent).toContain('Fighter 1');
        await act(async () => { await vi.advanceTimersByTimeAsync(4_000); });
        expect(container.textContent).toContain('No live matches.');
        expect(container.querySelector('[aria-label^="Battlefield:"]')).toBeNull();
        await act(async () => root.unmount());
        client.clear();
        random.mockRestore();
    });
});
