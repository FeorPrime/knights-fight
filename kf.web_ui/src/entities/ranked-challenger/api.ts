import { apiClient } from '@/shared/api/client';
import type { RankedChallenger } from './model';

/**
 * The API owns Elo, ranking, placement eligibility and lifetime points.
 */
export const rankedChallengerApi = {
    getLeaderboard: (limit = 20, sort: 'rating' | 'points' = 'rating', search = '', period?: string) =>
        apiClient.get('leaderboard', { searchParams: period ? { limit, sort, search, period } : { limit, sort, search } }).json<RankedChallenger[]>(),
};
