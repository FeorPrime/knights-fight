import { apiClient } from '@/shared/api/client';
import type { MatchEventFrame, MatchState, MatchSummary } from './model';

export const matchApi = {
    getAll: () => apiClient.get('match?roster=1').json<MatchSummary[]>(),
    liveStreamUrl: () => '/api/match/stream?roster=1',
    getState: (matchId: string) =>
        apiClient.get(`match/${matchId}/state?roster=1`).json<MatchState>(),

    getHistory: (matchId: string) =>
        apiClient.get(`match/${matchId}/history?roster=1`).json<MatchEventFrame[]>(),

    streamUrl: (matchId: string) => `/api/match/${matchId}/stream?roster=1`,
};
