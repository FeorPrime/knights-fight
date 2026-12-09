import { useViewStore } from '@/app/model/viewStore';
import { cn } from '@/shared/lib/cn';
import { LeaderboardWidget } from '@/widgets/leaderboard';
import { CurrentMatchesWidget, LiveMatchesWidget } from '@/widgets/current-matches';
import { LobbyWidget } from '@/widgets/lobby';
import { OpenDuelsWidget } from '@/widgets/open-duels';
import { NewsWidget } from '@/widgets/news';
import { EquipmentStatsWidget } from '@/widgets/equipment-stats';

import { SdkDocs } from '@/widgets/sdk-docs';

const documentLink = 'text-sm font-medium text-blue-700 hover:underline';

export function MainPage() {
    const { activeView, newcomersOpen } = useViewStore();

    // The gutter keeps the page clear of the newcomers drawer on desktop, but
    // only while the drawer is open — hiding the widget reclaims the space.
    return (
        <main className={cn('max-w-7xl mx-auto px-3 py-4 sm:px-6 sm:py-8', newcomersOpen && 'lg:pr-[22rem]')}>
            {activeView === 'leaderboard' && <LeaderboardWidget />}
            {activeView === 'stats' && <EquipmentStatsWidget />}
            {activeView === 'matches' && <CurrentMatchesWidget />}
            {activeView === 'live' && <LiveMatchesWidget />}
            {activeView === 'random' && <LiveMatchesWidget random />}
            {activeView === 'lobby' && <div className="grid gap-4"><OpenDuelsWidget /><LobbyWidget /></div>}
            {activeView === 'news' && <NewsWidget />}
            {activeView === 'docs' && (
                <section className="bg-white rounded-xl border border-slate-200 shadow-sm p-6">
                    <h2 className="text-lg font-semibold text-slate-900">API Documentation</h2>
                    <div className="flex flex-wrap gap-4 mt-4">
                        <a className="text-sm font-medium text-blue-700 hover:underline" href="/api/swagger">Swagger</a>
                        <a className="text-sm font-medium text-blue-700 hover:underline" href="/api/scalar">Scalar</a>
                    </div>
                    <div className="mt-6 border-t border-slate-200 pt-5">
                        <h3 className="font-semibold text-slate-900">KnightFight SDK</h3>
                        <p className="mt-1 text-sm text-slate-600">
                            The ZIP contains compiled C++ and C ABI libraries, headers, CMake package files, and source code.
                            The archive folder and INSTALL.txt identify the build platform.
                        </p>
                        <a className={cn(documentLink, 'mt-3 inline-block')} href="/sdk/kf-sdk.zip" download>
                            Download SDK ZIP (binaries and source)
                        </a>
                        <h4 className="mt-5 font-semibold text-slate-900">Presentations</h4>
                        <ul className="mt-2 space-y-2">
                            <li><a className={documentLink} href="/sdk/docs/kf-sdk-usage-guide.pptx" download>SDK usage guide (English, PPTX)</a></li>
                            <li><a className={documentLink} href="/sdk/docs/kf-sdk-usage-guide.ru.pptx" download>SDK usage guide (Russian, PPTX)</a></li>
                        </ul>
                        <SdkDocs />
                    </div>
                </section>
            )}
        </main>
    );
}
