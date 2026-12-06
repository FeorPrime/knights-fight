import type { MatchEvent } from '@/entities/match';

export type MatchFeedEntry = {
    // A stable id: the feed prepends, so an index-based key would change on
    // every frame and React would remount the whole list.
    id: string;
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
                <ul className="mt-2 max-h-[21.6rem] space-y-1 overflow-y-auto overscroll-contain lg:max-h-[calc(90vh-16rem)]">
                    {events.map((entry) => (
                        <li key={entry.id} data-entry-id={entry.id} className="text-xs text-slate-600 wrap-anywhere">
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
