import { NewcomersWidget } from '@/widgets/newcomers';
import { cn } from '@/shared/lib/cn';
import { LeaderboardWidget } from '@/widgets/leaderboard';
import { WatchMatchesWidget } from '@/widgets/current-matches';
import { LobbyWidget } from '@/widgets/lobby';
import { OpenDuelsWidget } from '@/widgets/open-duels';
import { NewsWidget } from '@/widgets/news';
import { EquipmentStatsWidget } from '@/widgets/equipment-stats';

import { SdkDocs } from '@/widgets/sdk-docs';

const documentLink = 'text-sm font-medium text-blue-700 hover:underline';

const titles = {
    watch: 'Watch',
    leaderboard: 'Leaderboard',
    lobby: 'Lobby & Duels',
    stats: 'Equipment stats',
    news: 'News',
    docs: 'Build a bot',
};

export function MainPage({ view }: { view: keyof typeof titles }) {
    return (
        <main className="mx-auto max-w-7xl space-y-6 px-3 py-5 sm:px-6 sm:py-8">
            <h1 className="text-3xl font-bold tracking-tight text-slate-900">{titles[view]}</h1>
            {view === 'watch' && <WatchMatchesWidget />}
            {view === 'leaderboard' && <><LeaderboardWidget /><NewcomersWidget inline /></>}
            {view === 'stats' && <EquipmentStatsWidget />}
            {view === 'lobby' && <div className="grid gap-4"><OpenDuelsWidget /><LobbyWidget /></div>}
            {view === 'news' && <NewsWidget />}
            {view === 'docs' && (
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
