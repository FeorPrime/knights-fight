import { matchFighters, type MatchEvent, type MatchState, type Position } from '@/entities/match';

export type BonusEffect = { kind: 'storm' | 'bolt' | 'ring' | 'horse' | 'reverse' | 'heart'; position: Position };

export function getBonusEffects(state: MatchState, events: readonly MatchEvent[], previous?: MatchState): BonusEffect[] {
    const fighters = matchFighters(state);
    const before = previous ? matchFighters(previous) : [];
    const livingAtStart = new Set(events.filter(event => event.eventType === 'ActionPopped').map(event => event.subjectId));
    const positions = new Map(before.map(fighter => [fighter.id, fighter.position]));
    const effects: BonusEffect[] = [];
    const pickedUpLater = new Set<string>();

    // Movement resolves before pickups. A bonus gained on this turn cannot power that move.
    for (const event of events) {
        if (event.eventType === 'BonusReverseApplied') pickedUpLater.add(event.subjectId ?? '');
    }

    for (const event of events) {
        const fighter = fighters.find(item => item.id === event.subjectId);
        const position = event.position ?? (fighter && (positions.get(fighter.id) ?? fighter.position));

        switch (event.eventType) {
            case 'BonusStormApplied':
                for (const target of fighters) {
                    if (target.isAlive || livingAtStart.has(target.id) || before.some(item => item.id === target.id && item.isAlive)) {
                        effects.push({ kind: 'storm', position: positions.get(target.id) ?? target.position });
                    }
                }
                break;
            case 'BonusBoltApplied':
                if (position) effects.push({ kind: 'bolt', position });
                break;
            case 'BonusHeartApplied':
                if (position) effects.push({ kind: 'heart', position });
                break;
            case 'BonusRingApplied':
            case 'RingPushedFighter':
            case 'RingPushedBonus':
                if (fighter) effects.push({ kind: 'ring', position: positions.get(fighter.id) ?? fighter.position });
                if (event.position) effects.push({ kind: 'ring', position: event.position });
                break;
            case 'Moved': {
                if (!fighter || !position) break;
                positions.set(fighter.id, position);
                if (event.value === 2) effects.push({ kind: 'horse', position });
                if (fighter.activeBonuses.includes('Reverse') &&
                    (!pickedUpLater.has(fighter.id) || before.some(item => item.id === fighter.id && item.activeBonuses.includes('Reverse')))) {
                    effects.push({ kind: 'reverse', position });
                }
                break;
            }
        }
    }

    return effects.filter((effect, index) => effects.findIndex(other => other.kind === effect.kind &&
        other.position.x === effect.position.x && other.position.y === effect.position.y) === index);
}
