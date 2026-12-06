import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, describe, expect, it, vi } from 'vitest';
import type { MatchState } from '@/entities/match';
import { MatchScene } from './MatchScene';

function state(turnNumber: number): MatchState {
    const fighter = (id: string, x: number) => ({
        id,
        name: id,
        position: { x, y: 4 },
        direction: 'East',
        hitPoints: 3,
        maxHitPoints: 3,
        isAlive: true,
        isShieldActive: false,
        mainWeapon: 'Sword',
        offhandItem: 'Shield',
        activeBonuses: [],
        bufferedMovesCount: 0,
    });
    return {
        matchId: 'match',
        status: 'InProgress',
        winner: '',
        turnNumber,
        boundsMin: { x: turnNumber > 2 ? 1 : 0, y: 0 },
        boundsMax: { x: 19, y: 19 },
        fighter1: fighter('fighter-1', turnNumber),
        fighter2: fighter('fighter-2', 18),
        bonuses: [{ id: 'bonus', type: 'Heart', position: { x: 5, y: 5 }, hitPoints: 1, isCollected: false, isDestroyed: false }],
    };
}

describe('MatchScene', () => {
    afterEach(() => { document.body.innerHTML = ''; });

    it('exposes the current turn and fighter coordinates to assistive technology', async () => {
        globalThis.IS_REACT_ACT_ENVIRONMENT = true;
        const container = document.createElement('div');
        const root = createRoot(container);
        await act(async () => root.render(
            <MatchScene state={state(3)} previousState={state(2)} events={[]} attackedSquares={[]} reducedMotion
                fullscreen={false} onToggleFullscreen={vi.fn()} onRendererError={vi.fn()} />,
        ));
        expect(container.querySelector('canvas')?.getAttribute('aria-label')).toContain('turn 3');
        expect(container.textContent).toContain('fighter-1 at 3, 4');
        expect(container.textContent).toContain('fighter-2 at 18, 4');
        await act(async () => root.unmount());
    });
});
