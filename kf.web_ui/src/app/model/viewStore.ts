import { create } from 'zustand';

export type ViewKey = 'leaderboard' | 'matches' | 'live' | 'random' | 'lobby' | 'docs' | 'news';

type ViewStore = {
    activeView: ViewKey;
    setActiveView: (view: ViewKey) => void;
};

export const useViewStore = create<ViewStore>((set) => ({
    activeView: 'leaderboard',
    setActiveView: (view) => set({ activeView: view }),
}));

export const VIEW_LABELS: Record<ViewKey, string> = {
    leaderboard: 'Leaderboard',
    matches: 'Match History',
    live: 'Live Matches',
    random: 'Random Live Match',
    lobby: 'Lobby',
    docs: 'API Documentation',
    news: 'News',
};