import { apiClient } from '@/shared/api/client';
import type { ChallengerStats, ChallengersPage, RatingHistory } from './model';

export const challengerApi = {
    rating: (id: string, days = 30, signal?: AbortSignal, ladder?: string) =>
        apiClient.get(`challenger/${id}/rating`, { searchParams: { days, ...(ladder && { ladder }) }, signal }).json<RatingHistory>(),
    stats: (id: string, page: number, signal?: AbortSignal, period?: string) =>
        apiClient.get(`challenger/${id}/stats`, { searchParams: period ? { page, period } : { page }, signal }).json<ChallengerStats>(),
    /** Newest challengers first, paged. */
    list: (page = 0, pageSize = 20) =>
        apiClient
            .get('challenger', { searchParams: { page, page_size: pageSize } })
            .json<ChallengersPage>(),
};
