import { apiClient } from '@/shared/api/client';
import type { MatchState } from './model';

export const matchApi = {
    getState: (matchId: string) =>
        apiClient.get(`match/${matchId}/state`).json<MatchState>(),

    streamUrl: (matchId: string) => `/api/match/${matchId}/stream`,
};
