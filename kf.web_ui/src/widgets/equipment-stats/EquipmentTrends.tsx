import { useState } from 'react';
import type { EquipmentWinRate } from '@/entities/equipment-stats';

const shortDate = new Intl.DateTimeFormat('en', { month: 'short', day: 'numeric', timeZone: 'UTC' });

export function EquipmentTrends({ items }: { items: EquipmentWinRate[] }) {
    const [selectedName, setSelectedName] = useState('');
    const available = items.filter(item => item.trend?.length);
    const selected = available.find(item => item.itemName === selectedName) ?? available[0];
    if (!selected?.trend) return null;

    const observations = [...selected.trend].sort((first, second) => first.date.localeCompare(second.date));
    const countStep = Math.max(1, Math.ceil(Math.max(...observations.map(point => point.appearances)) / 4));

    return (
        <section aria-label="Equipment trends" className="border-b border-slate-100 px-4 py-5 sm:px-6">
            <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
                <div>
                    <h3 className="font-semibold text-slate-900">Equipment over time</h3>
                    <p className="text-xs text-slate-500">Each point represents a reporting period starting on the date shown (UTC).</p>
                </div>
                <label className="flex items-center gap-2 text-sm text-slate-600">
                    Item
                    <select value={selected.itemName} onChange={event => setSelectedName(event.target.value)}
                        className="max-w-52 rounded-lg border border-slate-200 bg-white px-3 py-2 font-medium text-slate-900">
                        {available.map(item => <option key={item.itemName}>{item.itemName}</option>)}
                    </select>
                </label>
            </div>
            <div className="grid gap-3 md:grid-cols-2">
                <TrendChart label="Appearances" points={observations.map(point => ({ date: point.date, value: point.appearances }))}
                    maximum={countStep * 4} suffix="" color="text-blue-600" />
                <TrendChart label="Win rate" points={observations.map(point => ({ date: point.date, value: point.winRatePercent }))}
                    maximum={100} suffix="%" color="text-indigo-600" />
            </div>
            <details className="mt-3 text-sm text-slate-600">
                <summary className="w-fit cursor-pointer rounded py-1 text-indigo-700">View values by date</summary>
                <div className="mt-2 max-h-56 overflow-auto rounded-lg border border-slate-100">
                    <table className="w-full text-left tabular-nums">
                        <thead className="sticky top-0 bg-slate-50">
                            <tr>
                                <th scope="col" className="p-2">Period start (UTC)</th>
                                <th scope="col" className="p-2 text-right">Appearances</th>
                                <th scope="col" className="p-2 text-right">Win rate</th>
                            </tr>
                        </thead>
                        <tbody>
                            {observations.map(point => (
                                <tr key={point.date} className="border-t border-slate-100">
                                    <th scope="row" className="p-2 font-normal">{point.date.slice(0, 10)}</th>
                                    <td className="p-2 text-right">{point.appearances}</td>
                                    <td className="p-2 text-right">{point.winRatePercent === null ? '—' : point.winRatePercent + '%'}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </div>
            </details>
        </section>
    );
}

function TrendChart({ label, points, maximum, suffix, color }: {
    label: string;
    points: { date: string; value: number | null }[];
    maximum: number;
    suffix: string;
    color: string;
}) {
    const dates = points.map(point => Date.parse(point.date.slice(0, 10) + 'T00:00:00Z'));
    const start = dates[0];
    const span = dates[dates.length - 1] - start;
    const positions = points.map((point, index) => ({
        ...point,
        x: span ? (dates[index] - start) / span * 100 : 50,
        y: point.value === null ? null : 100 - point.value / maximum * 100,
    }));
    const path = positions.map((point, index) => {
        if (point.y === null) return '';
        const command = index > 0 && positions[index - 1].y !== null ? 'L' : 'M';
        return command + point.x + ' ' + point.y;
    }).join(' ');
    const latest = points[points.length - 1].value;
    const tickCount = Math.min(points.length, 4);
    const dateTicks = Array.from({ length: tickCount }, (_, index) =>
        positions[Math.round(index * (positions.length - 1) / Math.max(1, tickCount - 1))]);

    return (
        <figure className="min-w-0 rounded-xl border border-slate-200 bg-slate-50 p-4">
            <figcaption className="flex items-baseline justify-between gap-2">
                <span className="text-sm font-semibold text-slate-900">{label}</span>
                <span className="text-xs text-slate-500">Latest period <strong className="ml-1 text-base tabular-nums text-slate-900">
                    {latest === null ? '—' : latest + suffix}
                </strong></span>
            </figcaption>
            <div aria-hidden="true" className="relative mt-4 mb-7 ml-10 mr-4 h-36 text-[10px] tabular-nums text-slate-500">
                {[0, 1, 2, 3, 4].map(tick => (
                    <div key={tick} className="absolute inset-x-0 border-t border-slate-200" style={{ top: tick * 25 + '%' }}>
                        <span className="absolute right-full mr-2 -translate-y-1/2">{maximum * (4 - tick) / 4}{suffix}</span>
                    </div>
                ))}
                <div className={'absolute inset-0 ' + color}>
                    <svg viewBox="0 0 100 100" preserveAspectRatio="none" className="absolute h-full w-full overflow-visible">
                        <path d={path} fill="none" stroke="currentColor" strokeWidth="2"
                            strokeLinecap="round" strokeLinejoin="round" vectorEffect="non-scaling-stroke" />
                    </svg>
                    {positions.map(point => point.y !== null && (
                        <span key={point.date} className="absolute size-1.5 -translate-1/2 rounded-full bg-current"
                            style={{ left: point.x + '%', top: point.y + '%' }} />
                    ))}
                </div>
                {dateTicks.map(point => (
                    <time key={point.date} dateTime={point.date.slice(0, 10)}
                        className="absolute top-full mt-2 -translate-x-1/2 whitespace-nowrap"
                        style={{ left: point.x + '%' }}>{shortDate.format(new Date(point.date.slice(0, 10) + 'T00:00:00Z'))}</time>
                ))}
            </div>
        </figure>
    );
}
