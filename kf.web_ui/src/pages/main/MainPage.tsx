import { LeaderboardWidget } from '@/widgets/leaderboard';
import { WatchMatchesWidget } from '@/widgets/current-matches';
import { LobbyWidget } from '@/widgets/lobby';
import { OpenDuelsWidget } from '@/widgets/open-duels';
import { NewsWidget } from '@/widgets/news';
import { EquipmentStatsWidget } from '@/widgets/equipment-stats';
import { SdkDocs } from '@/widgets/sdk-docs';
import { useTranslation, viewLabels } from '@/shared/lib/i18n';

const documentLink = 'text-sm font-medium text-blue-700 hover:underline';

export function MainPage({ view }: { view: keyof typeof viewLabels }) {
    const { t } = useTranslation();

    return (
        <main className="mx-auto max-w-7xl space-y-6 px-3 py-5 sm:px-6 sm:py-8">
            <h1 className="text-3xl font-bold tracking-tight text-slate-900">{t(viewLabels[view][0], viewLabels[view][1])}</h1>
            {view === 'watch' && <WatchMatchesWidget />}
            {view === 'leaderboard' && <LeaderboardWidget />}
            {view === 'stats' && <EquipmentStatsWidget />}
            {view === 'lobby' && <div className="grid gap-4"><OpenDuelsWidget /><LobbyWidget /></div>}
            {view === 'news' && <NewsWidget />}
            {view === 'docs' && (
                <section className="space-y-6 rounded-xl border border-slate-200 bg-white p-4 shadow-sm sm:p-6">
                    <SdkDocs />
                    <div className="border-t border-slate-200 pt-5">
                        <h2 className="text-lg font-semibold text-slate-900">{t('API Documentation', 'Документация API')}</h2>
                        <div className="mt-2 flex flex-wrap gap-4">
                            <a className={documentLink} href="/api/swagger">Swagger</a>
                            <a className={documentLink} href="/api/scalar">Scalar</a>
                        </div>
                    </div>
                    <div className="border-t border-slate-200 pt-5">
                        <h2 className="text-lg font-semibold text-slate-900">KnightFight SDK</h2>
                        <p className="mt-1 text-sm text-slate-600">
                            {t('The ZIP contains the SDK source code, CMake build files, and documentation.',
                                'В ZIP-архиве находятся исходный код SDK, файлы сборки CMake и документация.')}
                        </p>
                        <a className={`${documentLink} mt-3 inline-block`} href="/sdk/kf-sdk.zip" download>
                            {t('Download SDK source ZIP', 'Скачать исходный код SDK в ZIP')}
                        </a>
                        <h3 className="mt-5 font-semibold text-slate-900">{t('Presentations', 'Презентации')}</h3>
                        <ul className="mt-2 space-y-2">
                            <li><a className={documentLink} href="/sdk/docs/kf-sdk-usage-guide.pptx" download>{t('SDK usage guide (English, PPTX)', 'Руководство по SDK (английский, PPTX)')}</a></li>
                            <li><a className={documentLink} href="/sdk/docs/kf-sdk-usage-guide.ru.pptx" download>{t('SDK usage guide (Russian, PPTX)', 'Руководство по SDK (русский, PPTX)')}</a></li>
                            <li><a className={documentLink} href="/sdk/docs/kf-game-rules.pptx" download>{t('Game rules (English, PPTX)', 'Правила игры (английский, PPTX)')}</a></li>
                            <li><a className={documentLink} href="/sdk/docs/kf-game-rules.ru.pptx" download>{t('Game rules (Russian, PPTX)', 'Правила игры (русский, PPTX)')}</a></li>
                        </ul>
                    </div>
                </section>
            )}
        </main>
    );
}
