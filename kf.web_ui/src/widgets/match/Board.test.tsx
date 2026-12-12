import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type { MatchState } from '@/entities/match';
import { Board } from './Board';
import { movementTraces, type MovementTrace } from './movementTraces';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

const roots: ReturnType<typeof createRoot>[] = [];

async function renderBoard(state: MatchState, traces?: MovementTrace[]) {
    const container = document.createElement('div');
    document.body.appendChild(container);

    const root = createRoot(container);
    roots.push(root);

    await act(async () => {
        root.render(<Board state={state} traces={traces} />);
    });

    return container;
}

function fighter(name: string, x: number, y: number, direction = 'East') {
    return {
        id: name,
        name,
        position: { x, y },
        direction,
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

function state(overrides: Partial<MatchState> = {}): MatchState {
    return {
        matchId: 'match-1',
        status: 'InProgress',
        winner: 'None',
        turnNumber: 1,
        boundsMin: { x: 0, y: 0 },
        boundsMax: { x: 19, y: 19 },
        fighter1: fighter('Alice', 1, 1),
        fighter2: fighter('Bob', 18, 18, 'West'),
        bonuses: [],
        ...overrides,
    };
}

describe('Board', () => {
    beforeEach(() => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
    });

    afterEach(() => {
        for (const root of roots.splice(0)) {
            act(() => {
                root.unmount();
            });
        }
        document.body.innerHTML = '';
    });

    it('draws a cell for every square of the field', async () => {
        const container = await renderBoard(state());

        expect(container.querySelectorAll('[data-cell]')).toHaveLength(400);
    });

    it('places the fighters on their squares', async () => {
        const container = await renderBoard(state());

        const alice = container.querySelector('[data-cell="1,1"]');
        const bob = container.querySelector('[data-cell="18,18"]');

        expect(alice?.textContent).toContain('A');
        expect(bob?.textContent).toContain('B');
    });

    it('retains movement traces through elimination and respects the replay turn', async () => {
        const initial = state({ turnNumber: 0 });
        const defeated = state({ fighter1: { ...fighter('Alice', 3, 1), isAlive: false } });
        const frames = [
            { matchId: 'match-1', kind: 'state' as const, turnNumber: 0, state: initial, events: [] },
            { matchId: 'match-1', kind: 'turn' as const, turnNumber: 1, state: defeated, events: [
                { eventType: 'Moved', description: 'Alice moved', subjectId: 'Alice', position: { x: 3, y: 1 }, value: 2 },
            ] },
        ];
        expect(movementTraces(frames, 0)).toEqual([]);
        const container = await renderBoard(defeated, movementTraces(frames, 1));
        expect(container.querySelector('[data-token="Alice"]')).toBeNull();
        expect(container.querySelector('[data-token="Bob"]')).not.toBeNull();
        expect(container.querySelector('[data-cell="2,1"] [data-trace="Alice"]')).not.toBeNull();
        expect(container.querySelector('[data-cell="3,1"] [data-trace="Alice"]')).not.toBeNull();
    });

    it('dims the squares outside the current bounds', async () => {
        const container = await renderBoard(
            state({ boundsMin: { x: 2, y: 2 }, boundsMax: { x: 17, y: 17 } }),
        );

        expect(container.querySelector('[data-cell="0,0"]')?.getAttribute('data-outside')).toBe('true');
        expect(container.querySelector('[data-cell="2,2"]')?.getAttribute('data-outside')).toBe('false');
    });

    it('draws the facing arrow of every fighter', async () => {
        const container = await renderBoard(
            state({
                fighter1: { ...fighter('Alice', 1, 1), direction: 'North' },
                fighter2: { ...fighter('Bob', 18, 18), direction: 'West' },
            }),
        );

        expect(container.querySelector('[data-cell="1,1"]')?.textContent).toContain('↑');
        expect(container.querySelector('[data-cell="18,18"]')?.textContent).toContain('←');
    });

    it('keeps a collected bonus visible but dimmed', async () => {
        const container = await renderBoard(
            state({
                bonuses: [
                    {
                        id: 'bonus-1',
                        type: 'Heart',
                        position: { x: 5, y: 5 },
                        hitPoints: 1,
                        isCollected: true,
                        isDestroyed: false,
                    },
                    {
                        id: 'bonus-2',
                        type: 'Bolt',
                        position: { x: 6, y: 6 },
                        hitPoints: 1,
                        isCollected: false,
                        isDestroyed: false,
                    },
                ],
            }),
        );

        const collected = container.querySelector('[data-cell="5,5"] [data-bonus="Heart"]');
        const live = container.querySelector('[data-cell="6,6"] [data-bonus="Bolt"]');

        // The glyph stays - only the cell is muted.
        expect(collected?.textContent).toContain('♥');
        expect(collected?.getAttribute('data-dimmed')).toBe('true');

        expect(live?.textContent).toContain('⚡');
        expect(live?.getAttribute('data-dimmed')).toBe('false');
    });

    it('keeps a bonus visible under a fighter', async () => {
        const container = await renderBoard(
            state({
                bonuses: [
                    {
                        id: 'bonus-1',
                        type: 'Heart',
                        // The bonus lies under Alice.
                        position: { x: 1, y: 1 },
                        hitPoints: 1,
                        isCollected: true,
                        isDestroyed: false,
                    },
                ],
            }),
        );

        const cell = container.querySelector('[data-cell="1,1"]');

        // The fighter is drawn...
        expect(cell?.querySelector('[data-token="Alice"]')).not.toBeNull();

        // ...and the bonus it stands on does not vanish.
        const bonus = cell?.querySelector('[data-bonus="Heart"]');
        expect(bonus?.textContent).toContain('♥');
        expect(bonus?.getAttribute('data-dimmed')).toBe('true');
    });

    it('draws the bonus of a square over the fighter that stands on it', async () => {
        const container = await renderBoard(
            state({
                bonuses: [
                    {
                        id: 'bonus-1',
                        type: 'Heart',
                        // The bonus lies under Alice.
                        position: { x: 1, y: 1 },
                        hitPoints: 1,
                        isCollected: false,
                        isDestroyed: false,
                    },
                ],
            }),
        );

        const cell = container.querySelector('[data-cell="1,1"]');
        const token = cell?.querySelector('[data-token="Alice"]');
        const bonus = cell?.querySelector('[data-bonus="Heart"]');

        expect(bonus).not.toBeNull();

        // The glyph has to paint over the token. A glyph behind an opaque token
        // is in the DOM but never seen, so it comes after the token and carries
        // a stacking order of its own.
        const position = token!.compareDocumentPosition(bonus!);
        expect(position & Node.DOCUMENT_POSITION_FOLLOWING).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
        expect(bonus?.className).toContain('z-10');

        // The tooltip still tells what the bonus is.
        expect(bonus?.getAttribute('title')).toBe('Heart');
    });

    it('describes the board as an image instead of an invalid grid', async () => {
        const container = await renderBoard(state());

        const board = container.querySelector('[role="img"]');

        expect(board).not.toBeNull();
        expect(board?.getAttribute('aria-label')).toContain('20 by 20 squares');

        // A grid role would need rows and cells - the board has neither, and 400
        // direct children of a grid role is not a valid grid.
        expect(container.querySelector('[role="grid"]')).toBeNull();
        expect(container.querySelectorAll('[data-cell]')).toHaveLength(400);
    });
});
