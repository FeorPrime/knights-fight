import type { MatchEvent } from '@/entities/match';

/**
 * One line of the feed: the event itself plus the turn it happened in. The
 * turn number is on the frame, not on the event, so the feed carries it.
 */
export type MatchFeedEntry = {
    turnNumber: number;
    event: MatchEvent;
};

type EventFeedProps = {
    events: MatchFeedEntry[];
};

export function EventFeed({ events }: EventFeedProps) {
    return (
        <section className="rounded-xl border border-slate-200 bg-white p-4 shadow-sm">
            <h2 className="text-sm font-semibold text-slate-900">Events</h2>

            {events.length === 0 ? (
                <p className="mt-2 text-xs text-slate-500">No events yet.</p>
            ) : (
                <ul className="mt-2 space-y-1">
                    {events.map((entry, index) => (
                        <li key={`${entry.turnNumber}-${entry.event.eventType}-${index}`} className="text-xs text-slate-600">
                            <span className="font-medium text-slate-800">Turn {entry.turnNumber}</span>
                            {' — '}
                            <span className="font-medium text-slate-800">{entry.event.eventType}</span>
                            {' — '}
                            {entry.event.description}
                        </li>
                    ))}
                </ul>
            )}
        </section>
    );
}
