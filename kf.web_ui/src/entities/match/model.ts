/**
 * The board is 20x20 and shrinks from every side - the renderer always draws the
 * full field and dims what is out of bounds.
 */
export const BOARD_SIZE = 20;

export type MatchSummary = {
    fighters?: { id: string; name: string; avatarUrl?: string | null }[] | null;
    isUnranked?: boolean;
    id: string;
    challenger1: string;
    challenger2: string;
    status: string;
    startedAt: string;
    winner?: string;
    challenger1AvatarUrl?: string | null;
    challenger2AvatarUrl?: string | null;
};

export type AttackedSquare = Position & { attackerId?: string | null };

export type Position = {
    x: number;
    y: number;
};

export type FighterState = {
    id: string;
    name: string;
    position: Position;
    direction: string;
    hitPoints: number;
    maxHitPoints: number;
    isAlive: boolean;
    isShieldActive: boolean;
    mainWeapon: string;
    offhandItem: string;
    activeBonuses: string[];
    bufferedMovesCount: number;
};

export type BonusState = {
    id: string;
    type: string;
    position: Position;
    hitPoints: number;
    isCollected: boolean;
    isDestroyed: boolean;
};

export type MatchState = {
    fighters?: FighterState[];
    winnerId?: string;
    placements?: { fighterId: string; place: number; eliminatedOnTurn: number | null }[];
    matchId: string;
    status: string;
    winner: string;
    turnNumber: number;
    boundsMin: Position;
    boundsMax: Position;
    fighter1: FighterState;
    fighter2: FighterState;
    bonuses: BonusState[];
    fighter1AvatarUrl?: string | null;
    fighter2AvatarUrl?: string | null;
};

export type MatchEvent = {
    eventType: string;
    description: string;
    subjectId?: string | null;
    position?: Position | null;
    value?: number | null;
};

export const matchFighters = (state: MatchState) => state.fighters ?? [state.fighter1, state.fighter2];

export const matchWinner = (state: MatchState) => matchFighters(state).find(fighter => fighter.id === state.winnerId)
    ?? matchFighters(state)[Number(state.winner.replace('Fighter', '')) - 1];

export type MatchEventFrame = {
    matchId: string;
    kind: 'state' | 'turn';
    turnNumber: number;
    events: MatchEvent[];
    state: MatchState;
};

export function matchQueue(match: MatchSummary) {
    if ((match.fighters?.length ?? 0) === 4) return '4ffa';
    return match.isUnranked ? 'duels' : 'ranked';
}
