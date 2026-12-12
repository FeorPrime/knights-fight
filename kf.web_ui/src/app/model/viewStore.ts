import { create } from 'zustand';

export type ViewKey = 'leaderboard' | 'stats' | 'matches' | 'live' | 'random' | 'lobby' | 'docs' | 'news';

type ViewStore = {
    activeView: ViewKey;
    setActiveView: (view: ViewKey) => void;
    newcomersOpen: boolean;
    setNewcomersOpen: (open: boolean) => void;
};

export const useViewStore = create<ViewStore>((set) => ({
    activeView: 'leaderboard',
    setActiveView: (view) => set({ activeView: view }),
    newcomersOpen: false,
    setNewcomersOpen: (open) => set({ newcomersOpen: open }),
}));

export const VIEW_LABELS: Record<ViewKey, string> = {
    leaderboard: 'Leaderboard',
    stats: 'Stats',
    matches: 'Match History',
    live: 'Live Matches',
    random: 'Random Live Match',
    lobby: 'Lobby',
    docs: 'API Documentation',
    news: 'News',
};