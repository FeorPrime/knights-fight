import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { equipmentStatsApi } from '@/entities/equipment-stats';
import type { Period } from '@/shared/lib/statsPeriod';
import { StatsPeriod } from '@/shared/ui/StatsPeriod';

import { EquipmentTable } from './EquipmentTable';

const QUERY_KEY = ['equipment-stats'] as const;

export function EquipmentStatsWidget() {
    const [period, setPeriod] = useState<Period>('all');
    const { data, isLoading, isError, isFetching, refetch } = useQuery({
        queryKey: [...QUERY_KEY, period],
        queryFn: () => equipmentStatsApi.getEquipmentStats(period),
        staleTime: 30_000,
    });
    const hasStats = data && (data.weapons.length > 0 || data.offhandItems.length > 0 || data.bonuses.length > 0);

    return (
        <section className="bg-white rounded-xl border border-slate-200 shadow-sm overflow-hidden">
            <header className="px-6 py-4 border-b border-slate-100">
                <h2 className="text-lg font-semibold text-slate-900">Equipment Win Rates</h2>
                <StatsPeriod value={period} onChange={setPeriod} />
                <p className="text-sm text-slate-500">
                    Observed rates across completed matches; draws count as appearances. Older pickups may not be recorded.
                </p>
            </header>

            {isLoading && (
                <div role="status" className="p-8 text-center text-sm text-slate-500">
                    Loading equipment statistics…
                </div>
            )}

            {isError && (
                <div role="alert" className="p-8 text-center">
                    <p className="text-sm text-rose-600">Couldn’t load equipment statistics.</p>
                    <button
                        onClick={() => refetch()}
                        disabled={isFetching}
                        className="mt-3 text-sm font-medium text-slate-700 hover:text-slate-900 underline disabled:opacity-50"
                    >
                        {isFetching ? 'Retrying…' : 'Try again'}
                    </button>
                </div>
            )}

            {data && !hasStats && (
                <p className="p-8 text-center text-sm text-slate-500">No completed match equipment statistics yet.</p>
            )}

            {data && hasStats && (
                <div className="grid gap-6 p-6 xl:grid-cols-3">
                    <EquipmentTable title="Main Weapons" items={data.weapons} />
                    <EquipmentTable title="Off-hand Items" items={data.offhandItems} />
                    <EquipmentTable title="Collected Bonuses" items={data.bonuses} />
                </div>
            )}
        </section>
    );
}
