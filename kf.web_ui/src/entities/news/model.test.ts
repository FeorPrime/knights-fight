import { describe, expect, it } from 'vitest';
import { battleHeadline, type BattleNews } from './model';

function battle(outcome: BattleNews['outcome']): BattleNews {
    return {
        matchId: 'm1',
        fighter1: 'Alice',
        fighter2: 'Bob',
        outcome,
        startedAt: new Date(0).toISOString(),
    };
}

describe('battleHeadline', () => {
    it('names the winner and the loser', () => {
        expect(battleHeadline(battle('fighter1'))).toBe('Alice defeated Bob');
        expect(battleHeadline(battle('fighter2'))).toBe('Bob defeated Alice');
    });

    it('reports a draw between both fighters', () => {
        expect(battleHeadline(battle('draw'))).toBe('Alice and Bob fought to a draw');
    });
});
