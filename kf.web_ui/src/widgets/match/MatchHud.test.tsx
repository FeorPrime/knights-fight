import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type { MatchState } from '@/entities/match';
import { MatchHud } from './MatchHud';

declare global {
    // eslint-disable-next-line no-var
    var IS_REACT_ACT_ENVIRONMENT: boolean | undefined;
}

const roots: ReturnType<typeof createRoot>[] = [];

async function renderHud(state: MatchState) {
    const container = document.createElement('div');
    document.body.appendChild(container);

    const root = createRoot(container);
    roots.push(root);

    await act(async () => {
        root.render(<MatchHud state={state} />);
    });

    return container;
}

const state: MatchState = {
    matchId: 'match-1',
    status: 'InProgress',
    winner: 'None',
    turnNumber: 12,
    boundsMin: { x: 0, y: 0 },
    boundsMax: { x: 19, y: 19 },
    fighter1: {
        id: 'Alice',
        name: 'Alice',
        position: { x: 1, y: 1 },
        direction: 'East',
        hitPoints: 2,
        maxHitPoints: 3,
        isAlive: true,
        isShieldActive: false,
        mainWeapon: 'Sword',
        offhandItem: 'Shield',
        activeBonuses: ['Heart'],
        bufferedMovesCount: 1,
    },
    fighter2: {
        id: 'Bob',
        name: 'Bob',
        position: { x: 18, y: 18 },
        direction: 'West',
        hitPoints: 3,
        maxHitPoints: 3,
        isAlive: true,
        isShieldActive: true,
        mainWeapon: 'Spear',
        offhandItem: 'Hammer',
        activeBonuses: [],
        bufferedMovesCount: 0,
    },
    bonuses: [],
};

describe('MatchHud', () => {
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

    it('shows both fighters with their hit points', async () => {
        const container = await renderHud(state);

        expect(container.textContent).toContain('Alice');
        expect(container.textContent).toContain('Bob');
        expect(container.textContent).toContain('2/3');
        expect(container.textContent).toContain('3/3');
    });

    it('shows the weapon and the active bonuses', async () => {
        const container = await renderHud(state);

        expect(container.textContent).toContain('Sword');
        expect(container.textContent).toContain('Spear');
        expect(container.textContent).toContain('Heart');
    });

    it('marks a defeated fighter', async () => {
        const defeated: MatchState = {
            ...state,
            fighter1: { ...state.fighter1, isAlive: false, hitPoints: 0 },
        };

        const container = await renderHud(defeated);

        expect(container.textContent).toContain('Defeated');
        expect(container.querySelector('[data-fighter="Alice"]')?.getAttribute('data-defeated')).toBe('true');
        expect(container.querySelector('[data-fighter="Bob"]')?.getAttribute('data-defeated')).toBe('false');
    });

    it('tells a defeated fighter by the border, the opacity and the label', async () => {
        const defeated: MatchState = {
            ...state,
            fighter1: { ...state.fighter1, isAlive: false, hitPoints: 0 },
        };

        const container = await renderHud(defeated);
        const className = container.querySelector('[data-fighter="Alice"]')?.getAttribute('class') ?? '';

        // The card keeps its white background, so a background colour of its own
        // would never show - the defeated state must not rely on one.
        expect(className).not.toContain('bg-slate-50');
        expect(className).toContain('opacity-70');
        expect(className).toContain('border-slate-300');
    });
});
