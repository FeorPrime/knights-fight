import { BrowserRouter, Link, Route, Routes } from 'react-router-dom';
import { Providers } from './providers';
import { AppHeader } from './AppHeader';
import { MainPage } from '@/pages/main/MainPage';
import { ChallengerPage } from '@/pages/challenger/ChallengerPage';
import { MatchPage } from '@/pages/match/MatchPage';

export function AppRoutes() {
    return (
        <Routes>
            <Route path="/" element={<MainPage view="watch" />} />
            <Route path="/leaderboard" element={<MainPage view="leaderboard" />} />
            <Route path="/lobby" element={<MainPage view="lobby" />} />
            <Route path="/equipment" element={<MainPage view="stats" />} />
            <Route path="/build-a-bot" element={<MainPage view="docs" />} />
            <Route path="/news" element={<MainPage view="news" />} />
            <Route path="/challenger/:challengerId" element={<ChallengerPage />} />
            <Route path="/match/:matchId" element={<MatchPage />} />
            <Route path="*" element={<main className="mx-auto max-w-7xl p-6">
                <h1 className="text-2xl font-bold">Page not found</h1>
                <Link className="underline" to="/">Back to Watch</Link>
            </main>} />
        </Routes>
    );
}

export default function App() {
    return (
        <Providers>
            <BrowserRouter>
                <div className="min-h-screen bg-slate-50 text-slate-900">
                    <AppHeader />
                    <AppRoutes />
                </div>
            </BrowserRouter>
        </Providers>
    );
}
