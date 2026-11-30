import { apiClient } from '@/shared/api/client';
import type { BattleNews } from './model';

export const newsApi = {
    /** The most recent finished fights, newest first. */
    getFeed: (limit = 20) =>
        apiClient.get('news', { searchParams: { limit } }).json<BattleNews[]>(),
};
