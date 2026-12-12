import { useState } from 'react';
import type { ChallengerRecord } from '@/entities/challenger';

type ResultPoint = ChallengerRecord & { date: string };
const series = [
    { key: 'wins', label: 'Wins', color: '#059669', dash: undefined },
    { key: 'losses', label: 'Losses', color: '#e11d48', dash: '9 5' },
    { key: 'draws', label: 'Draws', color: '#4f46e5', dash: '2 5' },
] as const;

const dateLabel = (date: string) => date.slice(0, 10);

export function ResultHistoryChart({ points }: { points: readonly ResultPoint[] }) {
    const [date, setDate] = useState<string>();
    if (points.length === 0) return <p className="mt-4 text-sm text-slate-500">No ranked results in this period.</p>;

    const selected = points.find(point => point.date === date) ?? points[points.length - 1];
    const activeIndex = points.indexOf(selected);
    const maximum = points.reduce((max, point) => Math.max(max, point.wins, point.losses, point.draws), 1);
    const step = Math.ceil(maximum / 4);
    const ticks = Array.from({ length: Math.ceil(maximum / step) + 1 }, (_, index) => index * step);
    const horizontal = (index: number) => points.length === 1 ? 415 : 60 + index * 710 / (points.length - 1);
    const vertical = (value: number) => 220 - value * 190 / ticks[ticks.length - 1];

    return <div className="mt-4">
        <svg viewBox="0 0 800 260" role="img" aria-label="Ranked wins, losses and draws over time in UTC" className="w-full">
            {ticks.map(value => <g key={value}>
                <line x1="60" x2="770" y1={vertical(value)} y2={vertical(value)} stroke="#cbd5e1" />
                <text x="50" y={vertical(value) + 4} textAnchor="end" fontSize="13" fill="currentColor">{value}</text>
            </g>)}
            <line x1={horizontal(activeIndex)} x2={horizontal(activeIndex)} y1="25" y2="225" stroke="#94a3b8" strokeDasharray="4 4" />
            {series.map(({ key, color, dash }) => <g key={key}>
                <polyline points={points.map((point, index) => `${horizontal(index)},${vertical(point[key])}`).join(' ')}
                    fill="none" stroke={color} strokeWidth="3" strokeDasharray={dash} />
                <circle cx={horizontal(activeIndex)} cy={vertical(selected[key])} r="5" fill={color} />
            </g>)}
            {points.map((point, index) => {
                const width = 710 / Math.max(1, points.length - 1);
                return <rect key={point.date} x={horizontal(index) - width / 2} y="20" width={width} height="210"
                    fill="transparent" onMouseEnter={() => setDate(point.date)} onClick={() => setDate(point.date)}>
                    <title>{dateLabel(point.date)} · {point.wins} wins · {point.losses} losses · {point.draws} draws</title>
                </rect>;
            })}
            <text x="60" y="250" fontSize="13" fill="currentColor">{dateLabel(points[0].date)}</text>
            {points.length > 1 && <text x="770" y="250" textAnchor="end" fontSize="13" fill="currentColor">
                {dateLabel(points[points.length - 1].date)}
            </text>}
        </svg>
        <div aria-live="polite" className="flex flex-wrap items-center gap-x-4 gap-y-1 text-sm tabular-nums">
            <span>{dateLabel(selected.date)} UTC</span>
            {series.map(({ key, label, color, dash }) => <span className="inline-flex items-center gap-1.5" key={key}>
                <svg aria-hidden="true" width="20" height="8"><line x1="0" x2="20" y1="4" y2="4"
                    stroke={color} strokeWidth="3" strokeDasharray={dash} /></svg>
                {label} <strong>{selected[key]}</strong>
            </span>)}
        </div>
        {points.length > 1 && <input type="range" min="0" max={points.length - 1} value={activeIndex} aria-label="Select result date"
            aria-valuetext={dateLabel(selected.date)} className="mt-3 w-full accent-indigo-600"
            onChange={event => setDate(points[Number(event.currentTarget.value)].date)} />}
    </div>;
}
