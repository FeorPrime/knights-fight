import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { challengerApi, type DailyRating } from '@/entities/challenger';

export function RatingHistoryWidget({ challengerId, initialLadder = 'ranked' }: { challengerId: string; initialLadder?: string }) {
    const [days, setDays] = useState(30);
    const [ladder, setLadder] = useState(initialLadder);
    const { data, isLoading, isError, refetch } = useQuery({
        queryKey: ['rating-history', challengerId, days, ladder],
        queryFn: ({ signal }) => ladder === 'ranked' ? challengerApi.rating(challengerId, days, signal) : challengerApi.rating(challengerId, days, signal, ladder),
        refetchInterval: 30_000,
    });
    return (
        <section className="rounded-xl border border-slate-200 bg-white p-5 shadow-sm">
            <header className="flex flex-wrap items-center justify-between gap-3">
                <div>
                    <h2 className="text-lg font-semibold">Daily Elo rating</h2>
                    <p className="text-sm text-slate-500">UTC days by match start date. Today is still in progress.</p>
                </div>
                <select aria-label="History ladder" value={ladder} onChange={event => setLadder(event.target.value)}>
                    <option value="ranked">Ranked</option><option value="duels">Duels</option><option value="4ffa">4FFA</option>
                </select>
                <select aria-label="Rating history period" className="rounded border border-slate-300 px-3 py-2 text-sm"
                    value={days} onChange={event => setDays(Number(event.target.value))}>
                    <option value={1}>Last day</option>
                    <option value={7}>7 days</option><option value={30}>30 days</option>
                    <option value={90}>90 days</option><option value={365}>1 year</option>
                </select>
            </header>
            {isLoading && <p role="status" className="mt-4">Loading rating history…</p>}
            {isError && <p role="alert" className="mt-4 text-rose-700">Couldn’t refresh rating history. <button className="underline" onClick={() => refetch()}>Retry</button></p>}
            {data && <>
                <p className="mt-4 text-sm text-slate-600">
                    <strong className="text-2xl text-slate-900">{data.rating}</strong> Elo · {data.change7Days > 0 ? '+' : ''}{data.change7Days} in 7 days
                    {' · '}{data.ratedGames} rated games · {data.uniqueOpponents} opponents
                </p>
                {data.isProvisional && <p className="mt-1 text-sm text-amber-800">
                    {data.ratedGames === 0 ? 'Unranked. ' : 'Provisional rating. '}
                    Placement requires {data.placementMatches} matches against {data.placementOpponents} different opponents.
                </p>}
                {data.ratedGames === 0 ? <p className="mt-4 text-sm text-slate-500">No rated matches yet. Starting rating: {data.initialRating}.</p>
                    : <DailyRatingChart points={data.days} />}
            </>}
        </section>
    );
}

export function DailyRatingChart({ points }: { points: DailyRating[] }) {
    const [selectedDate, setSelectedDate] = useState<string | null>(null);
    if (points.length === 0) return <p className="mt-4 text-sm text-slate-500">No daily rating data.</p>;
    const selected = points.find(point => point.date === selectedDate) ?? points[points.length - 1]!;
    const low = Math.min(...points.map(point => point.rating)) - 20;
    const high = Math.max(...points.map(point => point.rating)) + 20;
    const horizontal = (index: number) => 60 + index * 710 / Math.max(1, points.length - 1);
    const vertical = (rating: number) => 220 - (rating - low) * 190 / (high - low);
    const path = points.map((point, index) => `${index === 0 ? 'M' : 'L'}${horizontal(index)},${vertical(point.rating)}`).join(' ');
    const activeIndex = points.indexOf(selected);
    return (
        <div className="mt-4">
            <svg viewBox="0 0 800 260" role="img" aria-label="Daily Elo rating history in UTC" className="w-full">
                <title>End-of-day Elo rating; unchanged on days without rated matches</title>
                {[low, (low + high) / 2, high].map(value => <g key={value}>
                    <line x1="60" x2="770" y1={vertical(value)} y2={vertical(value)} stroke="#e2e8f0" />
                    <text x="50" y={vertical(value) + 4} textAnchor="end" fontSize="12" fill="#64748b">{Math.round(value)}</text>
                </g>)}
                <path d={path} fill="none" stroke="#4f46e5" strokeWidth="3" />
                <line x1={horizontal(activeIndex)} x2={horizontal(activeIndex)} y1="25" y2="225" stroke="#a5b4fc" strokeDasharray="4 4" />
                <circle cx={horizontal(activeIndex)} cy={vertical(selected.rating)} r="5" fill="#4f46e5" />
                {points.map((point, index) => <rect key={point.date} x={horizontal(index) - 355 / points.length}
                    y="20" width={Math.max(2, 710 / points.length)} height="210" fill="transparent"
                    onMouseEnter={() => setSelectedDate(point.date)} onClick={() => setSelectedDate(point.date)}>
                    <title>{point.date}: {point.rating} Elo, {point.games} games</title>
                </rect>)}
                <text x="60" y="250" fontSize="12" fill="#64748b">{points[0]!.date}</text>
                {points.length > 1 && <text x="770" y="250" textAnchor="end" fontSize="12" fill="#64748b">{points[points.length - 1]!.date}</text>}
            </svg>
            <p aria-live="polite" className="text-sm tabular-nums text-slate-600">
                {selected.date} UTC · <strong>{selected.rating} Elo</strong> · {selected.change > 0 ? '+' : ''}{selected.change} · {selected.games} rated games
            </p>
            {points.length > 1 && <input type="range" min="0" max={points.length - 1} value={activeIndex} aria-label="Select rating date"
                className="mt-3 w-full accent-indigo-600" onChange={event => setSelectedDate(points[Number(event.target.value)]!.date)} />}
        </div>
    );
}
