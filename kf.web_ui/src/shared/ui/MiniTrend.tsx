export function MiniTrend({ label, points, maximum }: {
    label: string;
    points: { date: string; value: number | null }[];
    maximum?: number;
}) {
    if (!points.some((point) => point.value !== null)) {
        return <span className="text-xs text-slate-500">{label}: unavailable</span>;
    }

    const ceiling = maximum ?? Math.max(1, ...points.map((point) => point.value ?? 0));
    const width = 120 / points.length;
    return <details className="min-w-24 text-xs text-slate-600">
        <summary className="cursor-pointer">{label}
            <svg aria-hidden="true" viewBox="0 0 120 24" className="block h-6 w-24 text-indigo-600">
                {points.map((point, index) => point.value === null ? null : (
                    <rect key={point.date} x={index * width} y={24 - Math.max(1, point.value / ceiling * 24)}
                        width={width * 0.8} height={Math.max(1, point.value / ceiling * 24)} fill="currentColor" />
                ))}
            </svg>
        </summary>
        <ul className="max-h-32 overflow-auto">
            {points.map((point) => <li key={point.date}>{point.date.slice(0, 10)} UTC: {point.value ?? 'Unavailable'}</li>)}
        </ul>
    </details>;
}
