import { apiClient } from '@/shared/api/client';
import type { ChallengerStats, ChallengersPage } from './model';

export const challengerApi = {
    stats: (id: string, page: number, signal?: AbortSignal) =>
        apiClient.get(`challenger/${id}/stats`, { searchParams: { page }, signal }).json<ChallengerStats>(),
    /** Newest challengers first, paged. */
    list: (page = 0, pageSize = 20) =>
        apiClient
            .get('challenger', { searchParams: { page, page_size: pageSize } })
            .json<ChallengersPage>(),
};
