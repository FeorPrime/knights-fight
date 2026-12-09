import { apiClient } from '@/shared/api/client';
import type { RankedChallenger } from './model';

/**
 * The API owns Elo, ranking, placement eligibility and lifetime points.
 */
export const rankedChallengerApi = {
    getLeaderboard: (limit = 20, sort: 'rating' | 'points' = 'rating', search = '', period?: string, ladder?: string) =>
        apiClient.get('leaderboard', { searchParams: { limit, sort, search, ...(period && { period }), ...(ladder && { ladder }) } }).json<RankedChallenger[]>(),
};
