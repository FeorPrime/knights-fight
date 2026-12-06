import { describe, expect, it } from 'vitest';
import { boardToWorld, facingRotation, isBonusVisible } from './coordinates';

describe('3D board coordinates', () => {
    it('centers the board around the world origin', () => {
        expect(boardToWorld({ x: 0, y: 0 })).toEqual([-9.5, 0, -9.5]);
        expect(boardToWorld({ x: 19, y: 19 })).toEqual([9.5, 0, 9.5]);
    });

    it('maps all fighter directions to their world orientation', () => {
        expect(facingRotation('North')).toBe(Math.PI);
        expect(facingRotation('East')).toBe(-Math.PI / 2);
        expect(facingRotation('South')).toBe(0);
        expect(facingRotation('West')).toBe(Math.PI / 2);
    });

    it('hides consumed bonuses', () => {
        expect(isBonusVisible(false, false)).toBe(true);
        expect(isBonusVisible(true, false)).toBe(false);
        expect(isBonusVisible(false, true)).toBe(false);
    });

    it('maps every point on the 20 square board to a distinct centered cell', () => {
        const worldCells = new Set<string>();
        for (let y = 0; y < 20; y++) {
            for (let x = 0; x < 20; x++) {
                worldCells.add(boardToWorld({ x, y }).join(','));
            }
        }
        expect(worldCells).toHaveLength(400);
    });
});
