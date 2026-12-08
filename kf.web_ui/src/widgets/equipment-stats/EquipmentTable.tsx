import { useState } from 'react';
import type { EquipmentWinRate } from '@/entities/equipment-stats';
import { MiniTrend } from '@/shared/ui/MiniTrend';

const SORT_COLUMNS = [
    { key: 'appearances', label: 'Appearances' },
    { key: 'winRatePercent', label: 'Win rate' },
] as const;

export function EquipmentTable({ title, items }: { title: string; items: EquipmentWinRate[] }) {
    const [sort, setSort] = useState<(typeof SORT_COLUMNS)[number]['key']>('appearances');
    const sortedItems = [...items].sort((a, b) =>
        b[sort] - a[sort] || b.appearances - a.appearances || a.itemName.localeCompare(b.itemName));

    if (items.length === 0) {
        return <p className="p-8 text-center text-sm text-slate-500">No observations for {title.toLowerCase()} in this period.</p>;
    }

    return (
        <div className="overflow-x-auto">
            <table aria-label={title} className="w-full text-left text-sm">
                <thead className="border-b border-slate-100 bg-slate-50 text-xs text-slate-600">
                    <tr>
                        <th scope="col" className="px-3 sm:px-6">Item</th>
                        {SORT_COLUMNS.map(({ key, label }) => (
                            <th key={key} scope="col" aria-sort={sort === key ? 'descending' : undefined}
                                className="px-1 text-right sm:px-4">
                                <button type="button" onClick={() => setSort(key)}
                                    className="cursor-pointer rounded py-3 hover:underline focus-visible:outline-2">
                                    {label}{sort === key && <span aria-hidden="true"> ↓</span>}
                                </button>
                            </th>
                        ))}
                        <th scope="col" className="px-1 text-right sm:px-4">Wins</th>
                        <th scope="col" className="pr-3 pl-1 text-right sm:pr-6 sm:pl-4">Draws</th>
                    </tr>
                </thead>
                {sortedItems.map(item => (
                    <tbody key={item.itemName} className="border-b border-slate-100 last:border-b-0">
                        <tr className="tabular-nums text-slate-700">
                            <th scope="row" className="px-3 py-3 font-medium text-slate-900 sm:px-6">{item.itemName}</th>
                            <td className="px-1 text-right sm:px-4">{item.appearances}</td>
                            <td className="px-1 text-right font-semibold text-slate-900 sm:px-4">{item.winRatePercent.toFixed(2)}%</td>
                            <td className="px-1 text-right sm:px-4">{item.wins}</td>
                            <td className="pr-3 pl-1 text-right sm:pr-6 sm:pl-4">{item.draws}</td>
                        </tr>
                        {!!item.trend?.length && (
                            <tr>
                                <td colSpan={5} className="px-3 pb-3 sm:px-6">
                                    <details className="text-xs text-slate-600">
                                        <summary aria-label={item.itemName + ' trends'}
                                            className="w-fit cursor-pointer text-indigo-700 hover:underline">
                                            Trends
                                        </summary>
                                        <div className="mt-2 flex flex-wrap gap-x-8 gap-y-3 rounded-md bg-slate-50 p-3">
                                            <MiniTrend label="Appearances by period" points={item.trend.map(point =>
                                                ({ date: point.date, value: point.appearances }))} />
                                            <MiniTrend label="Win rate (%) by period" maximum={100} points={item.trend.map(point =>
                                                ({ date: point.date, value: point.winRatePercent }))} />
                                        </div>
                                    </details>
                                </td>
                            </tr>
                        )}
                    </tbody>
                ))}
            </table>
        </div>
    );
}
