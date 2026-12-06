import type { EquipmentWinRate } from '@/entities/equipment-stats';

export function EquipmentTable({ title, items }: { title: string; items: EquipmentWinRate[] }) {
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
