import type { EquipmentStats } from '@/entities/equipment-stats';

export type DailyRating = { date: string; rating: number; change: number; games: number };
export type RatingHistory = {
    id: number;
    name: string;
    rating: number;
    change7Days: number;
    ratedGames: number;
    uniqueOpponents: number;
    isProvisional: boolean;
    initialRating: number;
    placementMatches: number;
    placementOpponents: number;
    timezone: string;
    dateBasis: string;
    days: DailyRating[];
};

export type Challenger = {
    id: number;
    name: string;
    registeredAt: string; // ISO
    avatarUrl?: string | null;
};

export type ChallengersPage = {
    items: Challenger[];
    totalCount: number;
    page: number;
    pageSize: number;
};

export type ChallengerRecord = {
    wins: number;
    losses: number;
    draws: number;
};

export type ChallengerOpponent = ChallengerRecord & {
    id: number | null;
    name: string;
    avatarUrl?: string | null;
};

export type ChallengerStats = ChallengerRecord & {
    unrankedWins?: number;
    unrankedLosses?: number;
    unrankedDraws?: number;
    id: number;
    name: string;
    avatarUrl: string;
    bestOpponent: ChallengerOpponent | null;
    toughestOpponent: ChallengerOpponent | null;
    equipment: EquipmentStats;
    trend?: (ChallengerRecord & { date: string })[] | null;
    matches: {
        id: string;
        startedAt: string;
        opponentId: number | null;
        opponentName: string;
        opponentAvatarUrl?: string | null;
        result: 'Win' | 'Loss' | 'Draw' | 'In progress' | 'Interrupted';
        isUnranked?: boolean;
    }[];
    totalMatches: number;
    page: number;
    pageSize: number;
};
