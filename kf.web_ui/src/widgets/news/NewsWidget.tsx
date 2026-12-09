import { announcements } from './announcements';

export function NewsWidget() {
    return (
        <section className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
            <h2 className="text-lg font-semibold text-slate-900">Recent Changes</h2>
            <div className="mt-4 grid gap-4">
                {announcements.map((item) => (
                    <article
                        key={`${item.date}-${item.title}`}
                        className="rounded-lg border border-slate-100 p-4"
                    >
                        <div className="flex flex-wrap items-baseline gap-3">
                            <time dateTime={item.date} className="rounded bg-amber-50 px-2 py-1 text-xs font-medium text-amber-700">
                                {item.date}
                            </time>
                            <h3 className="text-sm font-semibold text-slate-800">{item.title}</h3>
                        </div>
                        {item.body && (
                            <p className="mt-2 text-sm whitespace-pre-line text-slate-600">{item.body}</p>
                        )}
                    </article>
                ))}
            </div>
        </section>
    );
}
