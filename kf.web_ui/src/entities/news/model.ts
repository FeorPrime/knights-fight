export type BattleOutcome = 'fighter1' | 'fighter2' | 'draw';

/**
 * One finished fight as reported by the news feed: the two participants and
 * which side won ("fighter1" / "fighter2"), or "draw".
 */
export type BattleNews = {
    matchId: string;
    fighter1: string;
    fighter2: string;
    outcome: BattleOutcome;
    startedAt: string;
};

/** "Alice defeated Bob", or "Alice and Bob fought to a draw". */
export function battleHeadline(battle: BattleNews): string {
    if (battle.outcome === 'draw') {
        return `${battle.fighter1} and ${battle.fighter2} fought to a draw`;
    }
    const [winner, loser] =
        battle.outcome === 'fighter1'
            ? [battle.fighter1, battle.fighter2]
            : [battle.fighter2, battle.fighter1];
    return `${winner} defeated ${loser}`;
}
