import { apiClient } from '@/shared/api/client';

export type OpenDuel = { id: string; challenger: string; openedAt: string };

export const duelApi = {
    list: () => apiClient.get('duel').json<OpenDuel[]>(),
};
