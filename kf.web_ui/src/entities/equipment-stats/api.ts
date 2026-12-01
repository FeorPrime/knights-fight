import { apiClient } from '@/shared/api/client';
import type { EquipmentStats } from './model';

export const equipmentStatsApi = {
    getEquipmentStats: () => apiClient.get('stats/equipment').json<EquipmentStats>(),
};