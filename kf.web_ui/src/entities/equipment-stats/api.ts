import { apiClient } from '@/shared/api/client';
import type { EquipmentStats } from './model';

export const equipmentStatsApi = {
    getEquipmentStats: (period?: string) => apiClient.get('stats/equipment', period
        ? { searchParams: { period } } : undefined).json<EquipmentStats>(),
};
