import { parsePeriod, type Period } from '@/shared/lib/statsPeriod';

export function StatsPeriod({ value, onChange }: { value: Period; onChange: (period: Period) => void }) {
    return <label className="inline-flex flex-wrap items-center gap-2 text-sm">
        Match start date (UTC)
        <select className="rounded border border-slate-300 bg-white px-2 py-1" value={value}
            onChange={(event) => onChange(parsePeriod(event.target.value))}>
            <option value="all">All time</option>
            <option value="7d">Last 7 days</option>
            <option value="30d">Last 30 days</option>
            <option value="90d">Last 90 days</option>
        </select>
    </label>;
}
