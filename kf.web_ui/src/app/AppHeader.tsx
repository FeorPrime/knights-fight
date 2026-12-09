import { ApiStatus } from '@/widgets/api-status';
import { ThemeSelect } from '@/shared/ui/ThemeSelect';
import { Link, NavLink } from 'react-router-dom';

const primary = [
    { to: '/', label: 'Watch' },
    { to: '/leaderboard', label: 'Leaderboard' },
    { to: '/lobby', label: 'Lobby & Duels' },
];

const secondary = [
    { to: '/equipment', label: 'Equipment stats' },
    { to: '/build-a-bot', label: 'Build a bot' },
    { to: '/news', label: 'News' },
];

export function AppHeader() {
    return (
        <header className="border-b border-slate-200 bg-white">
            <div className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-x-6 gap-y-2 px-3 py-3 sm:px-6">
                <Link to="/" className="flex items-center gap-2 font-bold">
                    <span aria-hidden="true" className="grid h-9 w-9 place-items-center rounded-lg bg-amber-700 text-white">⚔</span>
                    KnightFight
                </Link>
                <div className="flex items-center gap-2 xl:order-last">
                    <ThemeSelect />
                    <ApiStatus />
                </div>
                <nav aria-label="Main navigation" className="flex flex-wrap items-center gap-1">
                    {primary.map(({ to, label }) => (
                        <NavLink key={to} to={to} end className="rounded-md px-3 py-2 text-sm font-semibold hover:bg-slate-100 aria-[current=page]:bg-indigo-100 aria-[current=page]:text-indigo-800">
                            {label}
                        </NavLink>
                    ))}
                </nav>
                <nav aria-label="Resources" className="flex flex-wrap items-center gap-x-3 gap-y-1 text-sm text-slate-600">
                    {secondary.map(({ to, label }) => (
                        <NavLink key={to} to={to} className="py-1 hover:underline aria-[current=page]:font-semibold aria-[current=page]:underline">
                            {label}
                        </NavLink>
                    ))}
                </nav>
            </div>
        </header>
    );
}
