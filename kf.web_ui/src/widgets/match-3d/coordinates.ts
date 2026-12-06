import type { Position } from '@/entities/match';

export const CELL_SIZE = 1;

export function boardToWorld(position: Position): [number, number, number] {
    return [position.x - 9.5, 0, position.y - 9.5];
}

export function facingRotation(direction: string): number {
    switch (direction) {
        case 'North': return Math.PI;
        case 'East': return -Math.PI / 2;
        case 'West': return Math.PI / 2;
        default: return 0;
    }
}

export function isBonusVisible(isCollected: boolean, isDestroyed: boolean): boolean {
    return !isCollected && !isDestroyed;
}
