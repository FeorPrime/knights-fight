import { WatchLink } from '@/shared/ui/WatchLink';
import { setLanguage, useTranslation, viewLabels } from '@/shared/lib/i18n';
import { ApiStatus } from '@/widgets/api-status';
import { ThemeSelect } from '@/shared/ui/ThemeSelect';
import { Link, NavLink } from 'react-router-dom';

const primary = [
    { to: '/', label: viewLabels.watch },
    { to: '/leaderboard', label: viewLabels.leaderboard },
    { to: '/lobby', label: viewLabels.lobby },
];

const secondary = [
    { to: '/equipment', label: viewLabels.stats },
    { to: '/build-a-bot', label: viewLabels.docs },
    { to: '/news', label: viewLabels.news },
];

export function AppHeader() {
    const { language, t } = useTranslation();
    return (
        <header className="border-b border-slate-200 bg-white">
            <div className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-x-6 gap-y-2 px-3 py-3 sm:px-6">
                <Link to="/" className="flex items-center gap-2 font-bold">
                    <span aria-hidden="true" className="grid h-9 w-9 place-items-center rounded-lg bg-amber-700 text-white">⚔</span>
                    KnightFight
                </Link>
                <div className="flex items-center gap-2 xl:order-last">
                    <select
                        aria-label={t('Language', 'Язык')}
                        className="rounded-md border border-slate-300 bg-white px-2 py-1 text-sm text-slate-700"
                        value={language}
                        onChange={(event) => setLanguage(event.currentTarget.value === 'ru' ? 'ru' : 'en')}
                    >
                        <option value="en" lang="en">English</option>
                        <option value="ru" lang="ru">Русский</option>
                    </select>
                    <ThemeSelect />
                    <ApiStatus />
                </div>
                <nav aria-label={t('Main navigation', 'Основная навигация')} className="flex flex-wrap items-center gap-1">
                    {primary.map(({ to, label }) => (
                        <NavLink key={to} to={to} end className="rounded-md px-3 py-2 text-sm font-semibold hover:bg-slate-100 aria-[current=page]:bg-indigo-100 aria-[current=page]:text-indigo-800">
                            {t(label[0], label[1])}
                        </NavLink>
                    ))}
                    <WatchLink to="/watch/random" className="rounded-md px-3 py-2 text-sm font-semibold hover:bg-slate-100">
                        {t('Watch random', 'Случайный матч')}
                    </WatchLink>
                </nav>
                <nav aria-label={t('Resources', 'Ресурсы')} className="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-slate-600">
                    {secondary.map(({ to, label }) => (
                        <NavLink key={to} to={to} className="py-1 hover:underline aria-[current=page]:font-semibold aria-[current=page]:underline">
                            {t(label[0], label[1])}
                        </NavLink>
                    ))}
                </nav>
            </div>
        </header>
    );
}
