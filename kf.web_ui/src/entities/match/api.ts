import { apiClient } from '@/shared/api/client';
import type { MatchEventFrame, MatchState, MatchSummary } from './model';

export const matchApi = {
    getAll: () => apiClient.get('match').json<MatchSummary[]>(),
    liveStreamUrl: () => '/api/match/stream',
    getState: (matchId: string) =>
        apiClient.get(`match/${matchId}/state`).json<MatchState>(),

    getHistory: (matchId: string) =>
        apiClient.get(`match/${matchId}/history`).json<MatchEventFrame[]>(),

    streamUrl: (matchId: string) => `/api/match/${matchId}/stream`,
};
