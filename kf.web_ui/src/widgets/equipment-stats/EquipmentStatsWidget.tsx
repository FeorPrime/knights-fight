import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { equipmentStatsApi } from '@/entities/equipment-stats';
import { cn } from '@/shared/lib/cn';
import type { Period } from '@/shared/lib/statsPeriod';
import { StatsPeriod } from '@/shared/ui/StatsPeriod';

import { EquipmentTable } from './EquipmentTable';
import { EquipmentTrends } from './EquipmentTrends';

const QUERY_KEY = ['equipment-stats'] as const;
const CATEGORIES = [
    { key: 'weapons', label: 'Main Weapons' },
    { key: 'offhandItems', label: 'Off-hand Items' },
    { key: 'bonuses', label: 'Collected Bonuses' },
] as const;

export function EquipmentStatsWidget() {
    const [period, setPeriod] = useState<Period>('all');
    const [category, setCategory] = useState<(typeof CATEGORIES)[number]>(CATEGORIES[0]);
    const { data, isLoading, isError, isFetching, refetch } = useQuery({
        queryKey: [...QUERY_KEY, period],
        queryFn: () => equipmentStatsApi.getEquipmentStats(period),
        staleTime: 30_000,
    });
    const hasStats = data && (data.weapons.length > 0 || data.offhandItems.length > 0 || data.bonuses.length > 0);

    return (
        <section className="bg-white rounded-xl border border-slate-200 shadow-sm overflow-hidden">
            <header className="border-b border-slate-100 px-4 py-4 sm:px-6">
                <div className="flex flex-wrap items-center justify-between gap-3">
                    <h2 className="text-lg font-semibold text-slate-900">Equipment Win Rates</h2>
                    <StatsPeriod value={period} onChange={setPeriod} />
                </div>
                <p className="mt-2 text-sm text-slate-500">
                    Draws count as appearances in completed matches. Older pickups may not be recorded.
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
                <>
                    <div role="group" aria-label="Equipment category"
                        className="flex flex-wrap gap-1 border-b border-slate-100 px-3 py-2 sm:px-5">
                        {CATEGORIES.map(option => (
                            <button type="button" key={option.key} aria-pressed={category === option}
                                onClick={() => setCategory(option)}
                                className={cn('cursor-pointer rounded-md px-2 py-2 text-sm font-medium sm:px-3',
                                    category === option ? 'bg-slate-100 text-indigo-700' : 'text-slate-600 hover:bg-slate-50')}>
                                {option.label}
                            </button>
                        ))}
                    </div>
                    <EquipmentTrends key={category.key} items={data[category.key]} />
                    <EquipmentTable title={category.label} items={data[category.key]} />
                </>
            )}
        </section>
    );
}
