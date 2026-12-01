import { useQuery } from '@tanstack/react-query';
import { equipmentStatsApi, type EquipmentWinRate } from '@/entities/equipment-stats';

const QUERY_KEY = ['equipment-stats'] as const;

export function EquipmentStatsWidget() {
    const { data, isLoading, isError, isFetching, refetch } = useQuery({
        queryKey: QUERY_KEY,
        queryFn: equipmentStatsApi.getEquipmentStats,
        staleTime: 30_000,
    });
    const hasStats = data && (data.weapons.length > 0 || data.offhandItems.length > 0 || data.bonuses.length > 0);

    return (
        <section className="bg-white rounded-xl border border-slate-200 shadow-sm overflow-hidden">
            <header className="px-6 py-4 border-b border-slate-100">
                <h2 className="text-lg font-semibold text-slate-900">Equipment Win Rates</h2>
                <p className="text-sm text-slate-500">
                    Observed rates across completed matches; draws count as appearances. Sample sizes are shown and rates are not causal proof.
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

function EquipmentTable({ title, items }: { title: string; items: EquipmentWinRate[] }) {
    return (
        <section>
            <h3 className="mb-3 text-base font-semibold text-slate-800">{title}</h3>
            {items.length === 0 ? (
                <p className="text-sm text-slate-500">No observations yet.</p>
            ) : (
                <div className="overflow-x-auto">
                    <table className="w-full text-left text-sm">
                        <thead className="text-xs uppercase text-slate-500">
                            <tr>
                                <th scope="col" className="pb-2 pr-3">Item</th>
                                <th scope="col" className="pb-2 pr-3">Win rate</th>
                                <th scope="col" className="pb-2 pr-3">Wins</th>
                                <th scope="col" className="pb-2 pr-3">Appearances</th>
                                <th scope="col" className="pb-2">Draws</th>
                            </tr>
                        </thead>
                        <tbody className="divide-y divide-slate-100">
                            {items.map((item) => (
                                <tr key={item.itemName}>
                                    <th scope="row" className="py-3 pr-3 font-medium text-slate-900">{item.itemName}</th>
                                    <td className="py-3 pr-3 tabular-nums">{item.winRatePercent.toFixed(2)}%</td>
                                    <td className="py-3 pr-3 tabular-nums">{item.wins}</td>
                                    <td className="py-3 pr-3 tabular-nums">{item.appearances}</td>
                                    <td className="py-3 tabular-nums">{item.draws}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            )}
        </section>
    );
}