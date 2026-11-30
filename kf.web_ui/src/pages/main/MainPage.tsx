import { useViewStore } from '@/app/model/viewStore';
import { cn } from '@/shared/lib/cn';
import { LeaderboardWidget } from '@/widgets/leaderboard';
import { CurrentMatchesWidget, LiveMatchesWidget } from '@/widgets/current-matches';
import { LobbyWidget } from '@/widgets/lobby';

import { NewsWidget } from '@/widgets/news';

export function MainPage() {
    const { activeView, newcomersOpen } = useViewStore();

    // The gutter keeps the page clear of the newcomers drawer on desktop, but
    // only while the drawer is open — hiding the widget reclaims the space.
    return (
        <main className={cn('max-w-7xl mx-auto px-6 py-8', newcomersOpen && 'lg:pr-[22rem]')}>
            {activeView === 'leaderboard' && <LeaderboardWidget />}
            {activeView === 'matches' && <CurrentMatchesWidget />}
            {activeView === 'live' && <LiveMatchesWidget />}
            {activeView === 'random' && <LiveMatchesWidget random />}
            {activeView === 'lobby' && <LobbyWidget />}
            {activeView === 'news' && <NewsWidget />}
            {activeView === 'docs' && (
                <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-6">
                    <h2 className="text-lg font-semibold text-slate-900">API Documentation</h2>
                    <p className="text-sm text-slate-500 mt-1">Choose a documentation interface.</p>
                    <div className="flex flex-wrap gap-4 mt-4">
                        <a className="text-sm font-medium text-blue-700 hover:underline" href="/api/swagger">Swagger</a>
                        <a className="text-sm font-medium text-blue-700 hover:underline" href="/api/scalar">Scalar</a>
                    </div>
                </section>
            )}
        </main>
    );
}