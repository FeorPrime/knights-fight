import { BrowserRouter, Route, Routes } from 'react-router-dom';
import { Providers } from './providers';
import { AppHeader } from './AppHeader';
import { MainPage } from '@/pages/main/MainPage';
import { ChallengerPage } from '@/pages/challenger/ChallengerPage';
import { MatchPage } from '@/pages/match/MatchPage';
import { NewcomersWidget } from '@/widgets/newcomers';

export default function App() {
    return (
        <Providers>
            <BrowserRouter>
                <div className="min-h-screen bg-slate-50">
                    <Routes>
                        <Route path="/challenger/:challengerId" element={<ChallengerPage />} />
                        <Route path="/match/:matchId" element={<MatchPage />} />
                        <Route
                            path="*"
                            element={
                                <>
                                    <AppHeader />
                                    <MainPage />
                                    <NewcomersWidget />
                                </>
                            }
                        />
                    </Routes>
                </div>
            </BrowserRouter>
        </Providers>
    );
}
